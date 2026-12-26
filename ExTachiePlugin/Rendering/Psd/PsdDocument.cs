using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace ExTachie.Rendering.Psd;

/// <summary>PSD のレイヤーかフォルダ。</summary>
internal sealed class PsdNode
{
    /// <summary>YMM4 と同じ ID（レイヤー ID があれば「i番号」、なければ「n位置」）。</summary>
    public required string Id { get; init; }

    public required string Name { get; init; }

    /// <summary>同じフォルダに同じ名前のものがあるとき、手前から数えた番号（0 から）。</summary>
    public int Ordinal { get; set; }

    /// <summary>最上位からの場所。YMM4 のファイル設定の LayerPaths と同じ書式。</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>名前に含まれる PSDTool の記法。</summary>
    public PsdLayerNotation Notation => notation ??= PsdLayerNotation.Parse(Name);
    PsdLayerNotation? notation;

    public bool IsFolder { get; init; }

    /// <summary>PSD に保存されている表示状態。</summary>
    public bool IsVisibleByDefault { get; init; }

    /// <summary>フォルダの中身。手前にあるものから順に並ぶ。</summary>
    public List<PsdNode> Children { get; } = [];

    public PsdNode? Parent { get; set; }

    public IEnumerable<PsdNode> Descendants() => Children.SelectMany(x => x.Descendants().Prepend(x));

    public int Left { get; init; }
    public int Top { get; init; }
    public int Right { get; init; }
    public int Bottom { get; init; }
    public int Width => Right - Left;
    public int Height => Bottom - Top;

    public byte Opacity { get; init; } = 255;

    /// <summary>合成モード（PSD の4文字のキー）。</summary>
    public string Blend { get; init; } = PsdBlend.Normal;

    /// <summary>下のレイヤーにクリッピングされているか。</summary>
    public bool IsClipping { get; init; }

    public PsdMask? Mask { get; init; }

    public PsdChannel[] Channels { get; init; } = [];
}

/// <summary>レイヤーマスクの範囲。IsBlackOutside は、範囲の外を隠すか（既定の色が黒か）。</summary>
internal sealed record PsdMask(int Left, int Top, int Right, int Bottom, bool IsBlackOutside)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
}

/// <summary>チャンネルの画像データがファイルのどこにあるか。</summary>
internal readonly record struct PsdChannel(short Id, long Position, int Length);

internal static class PsdBlend
{
    public const string Normal = "norm";
    public const string PassThrough = "pass";
}

/// <summary>
/// PSD のレイヤー構成。画像データは読まずに位置だけを記録し、表示するレイヤーの画像だけを <see cref="PsdLayerReader"/> で読む。
/// 8bit・RGB の PSD だけに対応する。それ以外は <see cref="NotSupportedException"/> になる。
/// </summary>
internal sealed class PsdDocument
{
    const int MaxBitmapSize = 16384;
    const int MaxCacheCount = 8;

    public string FilePath { get; }

    public int Width { get; private set; }

    public int Height { get; private set; }

    /// <summary>最上位のフォルダ。</summary>
    public PsdNode Root { get; } = new() { Id = "i-1", Name = "root", IsFolder = true, IsVisibleByDefault = true, Blend = PsdBlend.Normal };

    readonly DateTime lastWriteTime;
    readonly long length;
    readonly Dictionary<string, PsdNode> nodesByPath = [];

    /// <summary>最上位を除くすべてのレイヤーとフォルダ。</summary>
    public IReadOnlyList<PsdNode> AllNodes { get; }

    /// <summary>プリセットも変更もないときに表示にするレイヤーとフォルダ。</summary>
    public IReadOnlySet<PsdNode> InitialState => initialState.Value;
    readonly Lazy<HashSet<PsdNode>> initialState;

    /// <summary>通常のレイヤーと反転用のレイヤーの組。内側のフォルダにあるものから順に並ぶ。</summary>
    public IReadOnlyList<(PsdNode Normal, PsdNode Flipped)> FlipPairs { get; }

    static PsdDocument()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    static readonly Lock cacheLock = new();
    static readonly LinkedList<PsdDocument> cache = [];

    /// <summary>PSD の構成を読み込む。描画とエディターで共有し、ファイルが書き換えられていれば読み直す。</summary>
    public static PsdDocument Load(string filePath)
    {
        lock (cacheLock)
        {
            var cached = cache.FirstOrDefault(x => string.Equals(x.FilePath, filePath, StringComparison.Ordinal));
            if (cached != null)
                cache.Remove(cached);
            if (cached == null || !cached.IsUpToDate())
                cached = new PsdDocument(filePath);
            cache.AddFirst(cached);
            while (cache.Count > MaxCacheCount)
                cache.RemoveLast();
            return cached;
        }
    }

    public PsdDocument(string filePath)
    {
        FilePath = filePath;
        using var stream = Open(filePath);
        lastWriteTime = File.GetLastWriteTimeUtc(filePath);
        length = stream.Length;
        Parse(new BigEndianReader(stream));
        IndexPaths(Root);
        AllNodes = [.. Root.Descendants()];
        FlipPairs = [.. FindFlipPairs(Root)];
        initialState = new Lazy<HashSet<PsdNode>>(() => PsdLayerState.GetInitial(this));
    }

    /// <summary>PSD を開く。描画中もほかのアプリで上書き保存できるように、共有を許可して開き、読み終わったら閉じる。</summary>
    public static FileStream Open(string filePath)
        => new(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);

    /// <summary>読み込んだあとにファイルが書き換えられていないか。書き換えられると画像データの位置がずれる。</summary>
    public bool IsUpToDate()
    {
        var info = new FileInfo(FilePath);
        return info.Exists && info.LastWriteTimeUtc == lastWriteTime && info.Length == length;
    }

    /// <summary>ファイル設定にあるレイヤーの参照を ID にする。YMM4 と同じく、パスで見つかればパスを優先する。</summary>
    public string ResolveId(string id, string? path)
        => !string.IsNullOrEmpty(path) && nodesByPath.TryGetValue(path, out var found) ? found.Id : id;

    public PsdNode? FindByPath(string path) => nodesByPath.GetValueOrDefault(path);

    static IEnumerable<(PsdNode Normal, PsdNode Flipped)> FindFlipPairs(PsdNode folder)
    {
        foreach (var node in folder.Children)
        {
            foreach (var pair in FindFlipPairs(node))
                yield return pair;
            // 対応する通常のレイヤーがなければ、反転用ではなく普通のレイヤーとして扱う
            if (node.Notation.Flip != PsdFlipTargets.None && folder.Children.Find(x => x.Name.TrimEnd('\0') == node.Notation.BaseName) is { } normal)
                yield return (normal, node);
        }
    }

    void IndexPaths(PsdNode folder)
    {
        var counts = new Dictionary<string, int>();
        foreach (var node in folder.Children)
        {
            node.Ordinal = counts.GetValueOrDefault(node.Name);
            counts[node.Name] = node.Ordinal + 1;
            // 区切り文字は YMM4 の LayerPaths の書式に合わせる
            node.Path = $"{folder.Path}\u001c{node.Name}\u001d{node.Ordinal}";
            nodesByPath.TryAdd(node.Path, node);
            if (node.IsFolder)
                IndexPaths(node);
        }
    }

    // ---------------- 解析 ----------------

    sealed class Record
    {
        public int Top, Left, Bottom, Right;
        public (short Id, uint Length)[] Channels = [];
        public string Blend = PsdBlend.Normal;
        public byte Opacity;
        public bool IsClipping;
        public bool IsHidden;
        public string Name = string.Empty;
        public string? UnicodeName;
        public int? LayerId;
        /// <summary>1・2: フォルダ、3: フォルダの終わり、それ以外: レイヤー</summary>
        public int? SectionType;
        public string? SectionBlend;
        public PsdMask? Mask;
        public PsdChannel[] ChannelData = [];
    }

    void Parse(BigEndianReader r)
    {
        if (r.Ascii(4) != "8BPS")
            throw new InvalidDataException("PSD ではありません。");
        int version = r.Int16();
        r.Skip(6 + 2);
        Height = r.Int32();
        Width = r.Int32();
        int depth = r.Int16();
        int colorMode = r.Int16();
        if (version != 1 || depth != 8 || colorMode != 3 || Width is <= 0 or > MaxBitmapSize || Height is <= 0 or > MaxBitmapSize)
            throw new NotSupportedException("8bit・RGB の PSD 以外には対応していません。");

        r.Skip(r.UInt32()); // カラーモードデータ
        r.Skip(r.UInt32()); // イメージリソース
        if (r.UInt32() == 0 || r.UInt32() == 0)
            throw new NotSupportedException("レイヤーのない PSD には対応していません。");

        var records = new Record[Math.Abs((int)r.Int16())];
        for (int i = 0; i < records.Length; i++)
            records[i] = ReadRecord(r);

        // 画像データは、すべてのレイヤーの情報のあとにレイヤー順・チャンネル順で並ぶ
        long position = r.Position;
        foreach (var record in records)
        {
            record.ChannelData = new PsdChannel[record.Channels.Length];
            for (int i = 0; i < record.Channels.Length; i++)
            {
                var (id, dataLength) = record.Channels[i];
                record.ChannelData[i] = new PsdChannel(id, position, checked((int)dataLength));
                position += dataLength;
            }
        }
        if (position > length)
            throw new InvalidDataException("PSD の画像データが途中で切れています。");

        BuildTree(records);
    }

    void BuildTree(Record[] records)
    {
        var folders = new Stack<PsdNode>();
        folders.Push(Root);
        for (int i = records.Length - 1; i >= 0; i--)
        {
            var record = records[i];
            if (record.SectionType == 3)
            {
                if (folders.Count > 1)
                    folders.Pop();
                continue;
            }
            bool isFolder = record.SectionType is 1 or 2;
            var node = new PsdNode
            {
                Id = record.LayerId is { } layerId ? $"i{layerId}" : $"n{i}",
                Name = record.UnicodeName ?? record.Name,
                IsFolder = isFolder,
                IsVisibleByDefault = !record.IsHidden,
                Parent = folders.Peek(),
                Left = record.Left,
                Top = record.Top,
                Right = record.Right,
                Bottom = record.Bottom,
                Opacity = record.Opacity,
                Blend = isFolder ? record.SectionBlend ?? record.Blend : record.Blend,
                IsClipping = record.IsClipping,
                Mask = record.ChannelData.Any(x => x.Id == PsdLayerReader.MaskChannel) ? record.Mask : null,
                Channels = record.ChannelData,
            };
            folders.Peek().Children.Add(node);
            if (isFolder)
                folders.Push(node);
        }
    }

    static Record ReadRecord(BigEndianReader r)
    {
        var record = new Record { Top = r.Int32(), Left = r.Int32(), Bottom = r.Int32(), Right = r.Int32() };
        record.Channels = new (short, uint)[r.Int16()];
        for (int i = 0; i < record.Channels.Length; i++)
            record.Channels[i] = (r.Int16(), r.UInt32());
        if (r.Ascii(4) != "8BIM")
            throw new InvalidDataException("レイヤーの情報を読み取れません。");
        record.Blend = r.Ascii(4);
        record.Opacity = r.Byte();
        record.IsClipping = r.Byte() == 1;
        record.IsHidden = (r.Byte() & 2) != 0;
        r.Skip(1);

        long extraLength = r.UInt32();
        long end = r.Position + extraLength;

        long maskLength = r.UInt32();
        long maskEnd = r.Position + maskLength;
        if (maskLength >= 17)
        {
            int top = r.Int32(), left = r.Int32(), bottom = r.Int32(), right = r.Int32();
            bool isBlack = r.Byte() == 0;
            record.Mask = right > left && bottom > top ? new PsdMask(left, top, right, bottom, isBlack) : null;
        }
        r.Position = maskEnd;

        long blendingRangesLength = r.UInt32();
        r.Skip(blendingRangesLength);

        int nameLength = r.Byte();
        record.Name = r.ShiftJis(nameLength).TrimEnd('\0');
        r.Skip((4 - (nameLength + 1) % 4) % 4);

        while (r.Position + 12 <= end)
        {
            r.Skip(4);
            var key = r.Ascii(4);
            long dataLength = r.UInt32();
            long next = r.Position + dataLength;
            switch (key)
            {
                case "luni" when record.UnicodeName == null:
                    record.UnicodeName = r.Utf16(checked(r.Int32() * 2));
                    break;
                case "lyid" when record.LayerId == null:
                    record.LayerId = r.Int32();
                    break;
                case "lsct" or "lsdk" when record.SectionType == null:
                    record.SectionType = r.Int32();
                    if (dataLength >= 12)
                    {
                        r.Skip(4);
                        record.SectionBlend = r.Ascii(4);
                    }
                    break;
            }
            r.Position = next;
            // 長さに含まれない 0 埋めが入っていることがある
            while (r.Position < end)
            {
                if (r.Byte() != 0)
                {
                    r.Skip(-1);
                    break;
                }
            }
        }
        r.Position = end;
        return record;
    }

    /// <summary>ビッグエンディアンの値を読む。Position の変更はバッファの範囲内ならシークしない。</summary>
    sealed class BigEndianReader(FileStream stream)
    {
        readonly byte[] buffer = new byte[8];

        public long Position { get => stream.Position; set => stream.Position = value; }

        // stream.Position += … の右辺で読み取りをすると、読み取りで進んだぶんが失われる。長さは必ず引数で受け取る
        public void Skip(long count) => stream.Seek(count, SeekOrigin.Current);

        ReadOnlySpan<byte> Read(int count)
        {
            stream.ReadExactly(buffer, 0, count);
            return buffer.AsSpan(0, count);
        }

        byte[] ReadBytes(int count)
        {
            if (count < 0 || count > stream.Length - stream.Position)
                throw new InvalidDataException("PSD のデータの長さが正しくありません。");
            var bytes = new byte[count];
            stream.ReadExactly(bytes);
            return bytes;
        }

        public byte Byte() => Read(1)[0];
        public short Int16() => BinaryPrimitives.ReadInt16BigEndian(Read(2));
        public int Int32() => BinaryPrimitives.ReadInt32BigEndian(Read(4));
        public uint UInt32() => BinaryPrimitives.ReadUInt32BigEndian(Read(4));
        public string Ascii(int count) => Encoding.ASCII.GetString(Read(count));
        public string ShiftJis(int count) => Encoding.GetEncoding("shift_jis").GetString(ReadBytes(count));
        public string Utf16(int count) => Encoding.BigEndianUnicode.GetString(ReadBytes(count));
    }
}
