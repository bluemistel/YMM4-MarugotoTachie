using System.IO;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DXGI;
using Vortice.Mathematics;
using YukkuriMovieMaker.Commons;

namespace ExTachie.Rendering.Psd;

/// <summary>GPU に置いたレイヤーの画像。Bitmap が null なら、キャンバスに表示される部分がない。</summary>
internal sealed record PsdTexture(ID2D1Bitmap? Bitmap, int X, int Y, long Size);

/// <summary>
/// レイヤーの画像を GPU に置いたまま使い続ける。
/// 合計が上限を超えたら、いまの描画に使わないものを、最後に使ったのが古い順に破棄する。
/// </summary>
/// <param name="maxTotalSize">GPU に置く画像の合計の上限（バイト）。</param>
internal sealed class PsdTextureCache(IGraphicsDevicesAndContext devices, PsdDocument document, long maxTotalSize) : IDisposable
{
    static readonly BitmapProperties1 properties = new(new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96);

    sealed class Entry(PsdTexture texture)
    {
        public PsdTexture Texture { get; } = texture;
        public long LastUsed { get; set; }
    }

    readonly Dictionary<(PsdNode Layer, bool IsMasked), Entry> entries = [];
    long totalSize;
    long generation;

    /// <summary>描画に使う画像をそろえる。まだ GPU にないものは、まとめて読み込み・展開する。</summary>
    public void Prepare(IReadOnlyCollection<(PsdNode Layer, bool IsMasked)> keys)
    {
        generation++;
        var missing = new List<(PsdNode Layer, bool IsMasked)>();
        foreach (var key in keys)
        {
            if (entries.TryGetValue(key, out var entry))
                entry.LastUsed = generation;
            else
                missing.Add(key);
        }

        if (missing.Count > 0)
        {
            if (!document.IsUpToDate())
                throw new IOException("読み込んだあとに PSD が書き換えられました。");
            var pixels = new PsdPixels[missing.Count];
            using (var stream = PsdDocument.Open(document.FilePath))
            {
                var file = stream.SafeFileHandle;
                if (missing.Count == 1)
                    Read(0);
                else
                    Parallel.For(0, missing.Count, Read);

                void Read(int i)
                {
                    var (node, isMasked) = missing[i];
                    pixels[i] = node.IsFolder
                        ? PsdLayerReader.ReadFolderMask(file, node, document.Width, document.Height)
                        : PsdLayerReader.Read(file, node, document.Width, document.Height, isMasked);
                }
            }
            for (int i = 0; i < pixels.Length; i++)
            {
                var texture = Upload(pixels[i]);
                entries.Add(missing[i], new Entry(texture) { LastUsed = generation });
                totalSize += texture.Size;
            }
        }
        Trim();
    }

    /// <summary>レイヤーの画像。フォルダのときは、フォルダのマスク。</summary>
    public PsdTexture Get(PsdNode layer, bool isMasked) => entries[(layer, isMasked)].Texture;

    unsafe PsdTexture Upload(PsdPixels pixels)
    {
        if (pixels.IsEmpty)
            return new PsdTexture(null, 0, 0, 0);
        fixed (byte* data = pixels.Data)
        {
            var bitmap = devices.DeviceContext.CreateBitmap(new SizeI(pixels.Width, pixels.Height), (nint)data, pixels.Width * 4, properties);
            return new PsdTexture(bitmap, pixels.X, pixels.Y, pixels.Data.Length);
        }
    }

    void Trim()
    {
        if (totalSize <= maxTotalSize)
            return;
        foreach (var (key, entry) in entries.Where(x => x.Value.LastUsed != generation).OrderBy(x => x.Value.LastUsed).ToList())
        {
            if (totalSize <= maxTotalSize)
                break;
            entry.Texture.Bitmap?.Dispose();
            totalSize -= entry.Texture.Size;
            entries.Remove(key);
        }
    }

    public void Dispose()
    {
        foreach (var entry in entries.Values)
            entry.Texture.Bitmap?.Dispose();
        entries.Clear();
        totalSize = 0;
    }
}
