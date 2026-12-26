using System.Buffers;
using System.Buffers.Binary;
using System.IO;
using Microsoft.Win32.SafeHandles;

namespace ExTachie.Rendering.Psd;

/// <summary>展開したレイヤーの画像（BGRA、アルファ乗算済み）。X・Y はキャンバス上の位置。</summary>
internal sealed record PsdPixels(byte[] Data, int X, int Y, int Width, int Height)
{
    public static readonly PsdPixels Empty = new([], 0, 0, 0, 0);

    public bool IsEmpty => Width == 0 || Height == 0;
}

/// <summary>1つのレイヤーの画像データだけをファイルから読んで展開する。キャンバスの外にはみ出した部分は展開しない。</summary>
internal static class PsdLayerReader
{
    public const short MaskChannel = -2;
    const short AlphaChannel = -1;

    /// <param name="applyMask">レイヤーマスクをアルファに掛けるか。</param>
    public static PsdPixels Read(SafeFileHandle file, PsdNode layer, int canvasWidth, int canvasHeight, bool applyMask)
    {
        int left = Math.Max(layer.Left, 0), right = Math.Min(layer.Right, canvasWidth);
        int top = Math.Max(layer.Top, 0), bottom = Math.Min(layer.Bottom, canvasHeight);
        if (left >= right || top >= bottom)
            return PsdPixels.Empty;

        int width = right - left, height = bottom - top;
        int offsetX = left - layer.Left, offsetY = top - layer.Top;

        using var red = Plane.Create(file, layer, 0);
        using var green = Plane.Create(file, layer, 1);
        using var blue = Plane.Create(file, layer, 2);
        using var alpha = Plane.Create(file, layer, AlphaChannel);
        using var mask = applyMask && layer.Mask != null ? Plane.Create(file, layer, MaskChannel) : null;

        var pixels = GC.AllocateUninitializedArray<byte>(checked(width * height * 4));
        var maskRow = new byte[mask == null ? 0 : width];
        for (int y = 0; y < height; y++)
        {
            var row = pixels.AsSpan(y * width * 4, width * 4);
            var a = alpha == null ? default : alpha.Row(y + offsetY).Slice(offsetX, width);
            if (alpha != null && a.IndexOfAnyExcept((byte)0) < 0)
            {
                row.Clear();
                continue;
            }
            Interleave(row, Slice(red), Slice(green), Slice(blue), a);

            if (mask != null)
            {
                ReadMaskRow(mask, layer.Mask!, left, top + y, maskRow);
                ApplyMask(row, maskRow);
            }

            ReadOnlySpan<byte> Slice(Plane? plane) => plane == null ? default : plane.Row(y + offsetY).Slice(offsetX, width);
        }
        return new PsdPixels(pixels, left, top, width, height);
    }

    /// <summary>
    /// フォルダのマスクをアルファだけの画像にする。
    /// 範囲の外を隠すマスクは残す量、範囲の外を残すマスクは消す量（反転した値）をアルファに入れる。
    /// </summary>
    public static PsdPixels ReadFolderMask(SafeFileHandle file, PsdNode folder, int canvasWidth, int canvasHeight)
    {
        var mask = folder.Mask!;
        int left = Math.Max(mask.Left, 0), right = Math.Min(mask.Right, canvasWidth);
        int top = Math.Max(mask.Top, 0), bottom = Math.Min(mask.Bottom, canvasHeight);
        using var plane = left < right && top < bottom ? Plane.Create(file, folder, MaskChannel) : null;
        if (plane == null)
            return PsdPixels.Empty;

        int width = right - left, height = bottom - top;
        var pixels = new byte[checked(width * height * 4)];
        for (int y = 0; y < height; y++)
        {
            var source = plane.Row(top + y - mask.Top).Slice(left - mask.Left, width);
            var row = pixels.AsSpan(y * width * 4, width * 4);
            for (int x = 0; x < width; x++)
                row[x * 4 + 3] = mask.IsBlackOutside ? source[x] : (byte)(255 - source[x]);
        }
        return new PsdPixels(pixels, left, top, width, height);
    }

    static void Interleave(Span<byte> row, ReadOnlySpan<byte> r, ReadOnlySpan<byte> g, ReadOnlySpan<byte> b, ReadOnlySpan<byte> a)
    {
        for (int x = 0, i = 0; i < row.Length; x++, i += 4)
        {
            int alpha = a.IsEmpty ? 255 : a[x];
            // 色のチャンネルがなければ 0（黒）にする
            row[i] = b.IsEmpty ? (byte)0 : (byte)(b[x] * alpha / 255);
            row[i + 1] = g.IsEmpty ? (byte)0 : (byte)(g[x] * alpha / 255);
            row[i + 2] = r.IsEmpty ? (byte)0 : (byte)(r[x] * alpha / 255);
            row[i + 3] = (byte)alpha;
        }
    }

    static void ReadMaskRow(Plane plane, PsdMask mask, int left, int canvasY, Span<byte> output)
    {
        output.Fill(mask.IsBlackOutside ? (byte)0 : (byte)255);
        if (canvasY < mask.Top || canvasY >= mask.Bottom)
            return;
        int start = Math.Max(left, mask.Left), end = Math.Min(left + output.Length, mask.Right);
        if (start < end)
            plane.Row(canvasY - mask.Top)[(start - mask.Left)..(end - mask.Left)].CopyTo(output[(start - left)..]);
    }

    static void ApplyMask(Span<byte> row, ReadOnlySpan<byte> mask)
    {
        for (int x = 0; x < mask.Length; x++)
        {
            int m = mask[x];
            if (m == 255)
                continue;
            for (int i = x * 4; i < x * 4 + 4; i++)
                row[i] = (byte)((row[i] * m + 127) / 255);
        }
    }

    /// <summary>1チャンネルぶんの圧縮データと、行ごとの展開。行は上から順に読む。</summary>
    sealed class Plane : IDisposable
    {
        readonly byte[] data;
        readonly int length;
        readonly byte[] row;
        readonly int width;
        readonly bool isRle;
        int nextRow;
        int position;

        Plane(byte[] data, int length, int width, int height)
        {
            this.data = data;
            this.length = length;
            this.width = width;
            row = new byte[width];
            int compression = BinaryPrimitives.ReadInt16BigEndian(data);
            isRle = compression switch
            {
                0 => false,
                1 => true,
                _ => throw new NotSupportedException($"対応していない圧縮形式です: {compression}"),
            };
            position = isRle ? 2 + height * 2 : 2;
            if (position > length)
                throw new InvalidDataException("レイヤーの画像データが途中で切れています。");
        }

        public static Plane? Create(SafeFileHandle file, PsdNode layer, short channelId)
        {
            foreach (var channel in layer.Channels)
            {
                if (channel.Id != channelId)
                    continue;
                if (channel.Length < 2)
                    return null;
                var data = ArrayPool<byte>.Shared.Rent(channel.Length);
                try
                {
                    for (int read = 0; read < channel.Length;)
                    {
                        int count = RandomAccess.Read(file, data.AsSpan(read, channel.Length - read), channel.Position + read);
                        if (count == 0)
                            throw new EndOfStreamException();
                        read += count;
                    }
                    var (width, height) = channelId == MaskChannel ? (layer.Mask!.Width, layer.Mask.Height) : (layer.Width, layer.Height);
                    return new Plane(data, channel.Length, width, height);
                }
                catch
                {
                    ArrayPool<byte>.Shared.Return(data);
                    throw;
                }
            }
            return null;
        }

        public ReadOnlySpan<byte> Row(int y)
        {
            if (!isRle)
                return data.AsSpan(0, length).Slice(2 + y * width, width);
            if (y == nextRow - 1)
                return row;
            for (; nextRow < y; nextRow++)
                position += RowLength(nextRow);
            Unpack(data.AsSpan(0, length).Slice(position, RowLength(y)), row);
            position += RowLength(y);
            nextRow = y + 1;
            return row;
        }

        int RowLength(int y) => BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(2 + y * 2));

        static void Unpack(ReadOnlySpan<byte> source, Span<byte> output)
        {
            while (!output.IsEmpty)
            {
                int header = (sbyte)source[0];
                if (header >= 0)
                {
                    source.Slice(1, header + 1).CopyTo(output);
                    source = source[(header + 2)..];
                    output = output[(header + 1)..];
                }
                else if (header == -128)
                {
                    source = source[1..];
                }
                else
                {
                    output[..(1 - header)].Fill(source[1]);
                    source = source[2..];
                    output = output[(1 - header)..];
                }
            }
        }

        public void Dispose() => ArrayPool<byte>.Shared.Return(data);
    }
}
