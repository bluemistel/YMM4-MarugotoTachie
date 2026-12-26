using System.Collections.Immutable;
using System.Windows;
using System.Windows.Media.Imaging;
using ExTachie.Rendering.Psd;

namespace ExTachie.Editors;

internal enum PsdFrameSlotKind
{
    Open,
    Middle,
    Closed,
    VowelA,
    VowelI,
    VowelU,
    VowelE,
    VowelO,
}

/// <summary>目パチ・口パクの枠に入れたコマ。</summary>
/// <param name="node">PSD に見つからなければ null。</param>
internal sealed class PsdFrameTile(PsdFrameSlotKind slot, string path, PsdNode? node, Func<HashSet<string>, Task<BitmapSource?>?> loadThumbnail) : PsdThumbnailItem(loadThumbnail)
{
    public PsdFrameSlotKind Slot { get; } = slot;

    public string Path { get; } = path;

    public PsdNode? Node { get; } = node;

    public string Name { get; } = PsdFavoriteGroup.GetName(path);

    public Visibility MissingVisibility => ToVisibility(Node == null);

    public void Update(HashSet<string> thumbnailLayers) => SetThumbnailLayers(thumbnailLayers);
}

/// <summary>目パチ・口パクの枠。</summary>
internal sealed class PsdFrameSlot(PsdFrameSlotKind kind, IReadOnlyList<PsdFrameTile> tiles)
{
    public PsdFrameSlotKind Kind { get; } = kind;

    public IReadOnlyList<PsdFrameTile> Tiles { get; } = tiles;

    public string Title => GetTitle(Kind);

    /// <summary>母音の枠は横に並べ、ほかは1行ずつ使う。</summary>
    public double Width => Kind >= PsdFrameSlotKind.VowelA ? 76 : 392;

    public string Hint => Tiles.Count > 0 ? string.Empty : Kind >= PsdFrameSlotKind.VowelA ? "ここに\nドロップ" : "レイヤーかフォルダをここにドロップ";

    public static string GetTitle(PsdFrameSlotKind kind) => kind switch
    {
        PsdFrameSlotKind.Open => "開き",
        PsdFrameSlotKind.Middle => "中間",
        PsdFrameSlotKind.Closed => "閉じ",
        PsdFrameSlotKind.VowelA => "あ",
        PsdFrameSlotKind.VowelI => "い",
        PsdFrameSlotKind.VowelU => "う",
        PsdFrameSlotKind.VowelE => "え",
        _ => "お",
    };

    static bool IsMultiple(PsdFrameSlotKind kind) => kind is PsdFrameSlotKind.Open or PsdFrameSlotKind.Middle;

    static bool IsVowel(PsdFrameSlotKind kind) => kind >= PsdFrameSlotKind.VowelA;

    public static ImmutableList<string> GetPaths(PsdAnimationSet set, PsdFrameSlotKind kind)
    {
        return kind switch
        {
            PsdFrameSlotKind.Open => set.Opens,
            PsdFrameSlotKind.Middle => set.Middles,
            PsdFrameSlotKind.Closed => One(set.Closed),
            PsdFrameSlotKind.VowelA => One(set.Vowels.A),
            PsdFrameSlotKind.VowelI => One(set.Vowels.I),
            PsdFrameSlotKind.VowelU => One(set.Vowels.U),
            PsdFrameSlotKind.VowelE => One(set.Vowels.E),
            _ => One(set.Vowels.O),
        };

        static ImmutableList<string> One(string? path) => string.IsNullOrEmpty(path) ? [] : [path];
    }

    static PsdAnimationSet SetPaths(PsdAnimationSet set, PsdFrameSlotKind kind, ImmutableList<string> paths)
    {
        var path = paths.FirstOrDefault();
        return kind switch
        {
            PsdFrameSlotKind.Open => set with { Opens = paths },
            PsdFrameSlotKind.Middle => set with { Middles = paths },
            PsdFrameSlotKind.Closed => set with { Closed = path },
            PsdFrameSlotKind.VowelA => set with { Vowels = set.Vowels with { A = path } },
            PsdFrameSlotKind.VowelI => set with { Vowels = set.Vowels with { I = path } },
            PsdFrameSlotKind.VowelU => set with { Vowels = set.Vowels with { U = path } },
            PsdFrameSlotKind.VowelE => set with { Vowels = set.Vowels with { E = path } },
            _ => set with { Vowels = set.Vowels with { O = path } },
        };
    }

    /// <summary>枠にコマを入れる。1つしか入らない枠では置き換える。</summary>
    /// <param name="before">このコマの手前に入れる。null なら最後に入れる。</param>
    /// <param name="from">ほかの枠から動かすときの、元の枠。</param>
    public static PsdAnimationSet Add(PsdAnimationSet set, PsdFrameSlotKind kind, string path, string? before = null, PsdFrameSlotKind? from = null)
    {
        if (path == before && from == kind)
            return set;
        if (from is { } source)
            set = Remove(set, source, path);
        if (!IsVowel(kind))
        {
            // 「開き」「中間」「閉じ」の2つ以上に同じものを入れても動かないので、前の枠からは外す。「あ」には「開き」と同じものを入れることがある
            foreach (var other in new[] { PsdFrameSlotKind.Open, PsdFrameSlotKind.Middle, PsdFrameSlotKind.Closed })
                set = Remove(set, other, path);
        }
        if (!IsMultiple(kind))
            return SetPaths(set, kind, [path]);
        var paths = GetPaths(set, kind);
        int index = before == null ? -1 : paths.IndexOf(before);
        return SetPaths(set, kind, index < 0 ? paths.Add(path) : paths.Insert(index, path));
    }

    public static PsdAnimationSet Remove(PsdAnimationSet set, PsdFrameSlotKind kind, string path)
    {
        var paths = GetPaths(set, kind);
        return paths.Contains(path) ? SetPaths(set, kind, paths.Remove(path)) : set;
    }
}
