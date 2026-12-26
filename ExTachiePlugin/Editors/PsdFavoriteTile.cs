using System.Windows;
using System.Windows.Media.Imaging;
using ExTachie.Rendering.Psd;

namespace ExTachie.Editors;

internal enum PsdFavoriteTileKind
{
    /// <summary>部位のタブに並ぶ、レイヤーかフォルダ1つ。</summary>
    Item,
    /// <summary>同じフォルダのレイヤーの組。</summary>
    Set,
    /// <summary>以前のバージョンで登録したフォルダ。中のレイヤーの状態は記録していない。</summary>
    Folder,
    /// <summary>フォルダの中のレイヤーの状態。</summary>
    State,
}

/// <summary>お気に入りタブの1マス。</summary>
/// <param name="nodes">お気に入りのレイヤー。Folder と State ではそのフォルダ。PSD に1つでも見つからなければ空。</param>
/// <param name="states">State で、変えるレイヤーとフォルダ。</param>
internal sealed class PsdFavoriteTile(
    PsdFavoriteTileKind kind, string key, string name, IReadOnlyList<PsdNode> nodes, IReadOnlyDictionary<PsdNode, bool>? states,
    Func<HashSet<string>, Task<BitmapSource?>?> loadThumbnail) : PsdThumbnailItem(loadThumbnail), IFavoriteTile
{
    public PsdFavoriteTileKind Kind { get; } = kind;

    /// <summary>設定を読み直しても変わらない、登録を見分けるための文字列。</summary>
    public string Key { get; } = key;

    public string Name { get; } = name;

    public IReadOnlyList<PsdNode> Nodes { get; } = nodes;

    public IReadOnlyDictionary<PsdNode, bool> States { get; } = states ?? new Dictionary<PsdNode, bool>();

    public object? SelectionKey => Key;
    public bool IsSelected { get; set => Set(ref field, value); }
    public bool IsRenaming { get; set => Set(ref field, value); }
    public bool IsAdd => false;
    public string? Label => Name;
    public Visibility IconVisibility => ToVisibility(Kind == PsdFavoriteTileKind.State || Folder != null);
    public Visibility TileVisibility => Visibility.Visible;

    public int Count => Nodes.Count;
    public Visibility CountVisibility => ToVisibility(Nodes.Count > 1);

    /// <summary>レイヤーの名前が変わったり、PSD から消えたりして見つからないか。</summary>
    public bool IsMissing => Nodes.Count == 0;

    /// <summary>1つのフォルダを表すマスなら、そのフォルダ。</summary>
    public PsdNode? Folder => Nodes is [{ IsFolder: true } node] ? node : null;

    /// <summary>サムネイルの代わりに出す文字。</summary>
    public string? Caption { get; } = nodes.Count == 0 ? "見つかりません" : null;

    /// <summary>表示中か。</summary>
    public bool IsActive { get; private set => Set(ref field, value); }

    public void Update(bool isActive, HashSet<string> thumbnailLayers)
    {
        IsActive = isActive;
        SetThumbnailLayers(thumbnailLayers);
    }
}

/// <summary>「フォルダ」のタブの、いまの状態を登録するためのマス。登録済みの状態では隠す。</summary>
internal sealed class PsdAddTile(Func<HashSet<string>, Task<BitmapSource?>?> loadThumbnail) : PsdThumbnailItem(loadThumbnail), IFavoriteTile
{
    /// <summary>登録するフォルダ。</summary>
    public PsdNode? Folder { get; private set; }

    public object? SelectionKey => null;
    public bool IsSelected { get => false; set { } }
    public bool IsRenaming { get => false; set { } }
    public bool IsAdd => true;
    public string? Label => "＋ 登録";
    public Visibility IconVisibility => Visibility.Collapsed;
    public Visibility TileVisibility { get; private set => Set(ref field, value); } = Visibility.Collapsed;

    public int Count => 1;
    public Visibility CountVisibility => Visibility.Collapsed;
    public string? Caption => null;
    public bool IsActive => false;

    public void Update(PsdNode? folder, HashSet<string> thumbnailLayers)
    {
        Folder = folder;
        TileVisibility = ToVisibility(folder != null);
        SetThumbnailLayers(thumbnailLayers);
    }
}

/// <summary>お気に入りタブの、部位ごとのまとまり。</summary>
/// <param name="folder">部位のレイヤーがあるフォルダの場所。「フォルダ」のまとまりでは null。</param>
/// <param name="lists">中身を並べるように登録したフォルダの場所（<see cref="PsdSettings.FavoriteFolders"/>）。</param>
internal sealed class PsdFavoriteGroup(string? folder, string title, string toolTip, IReadOnlyList<string> lists, string? note, IReadOnlyList<IFavoriteTile> tiles) : ObservableItem, IFavoriteGroup
{
    public const string StatesKey = "states";

    // PsdNode.Path の区切り文字。「区切り・名前・区切り・番号」がフォルダの深さの分だけ並ぶ
    const char LayerSeparator = '\u001c';
    const char OrdinalSeparator = '\u001d';

    public string Key { get; } = folder == null ? StatesKey : GetKey(folder);

    public string? Folder { get; } = folder;

    public string Title { get; } = title;

    public string ToolTip { get; } = toolTip;

    public IReadOnlyList<string> Lists { get; } = lists;

    public string? Note { get; } = note;

    public IReadOnlyList<IFavoriteTile> Items { get; } = tiles;

    public IReadOnlyList<PsdFavoriteTile> Tiles { get; } = [.. tiles.OfType<PsdFavoriteTile>()];

    public PsdAddTile? AddTile { get; } = tiles.OfType<PsdAddTile>().FirstOrDefault();

    /// <summary>呼び出したフォルダの中の、ON/OFF できるレイヤー。</summary>
    public IReadOnlyList<FavoriteToggle> Toggles { get; set => Set(ref field, value); } = [];

    /// <summary>登録した組。選んだときに一緒に入れ替わる。</summary>
    public List<IReadOnlyList<PsdNode>> Sets { get; } = [.. tiles.OfType<PsdFavoriteTile>().Where(x => x is { Kind: PsdFavoriteTileKind.Set, IsMissing: false }).Select(x => x.Nodes)];

    public static string GetKey(string folder) => "folder:" + folder;

    public static string GetFolder(string path) => path[..Math.Max(0, path.LastIndexOf(LayerSeparator))];

    public static string GetName(string path)
        => PsdLayerNotation.Parse(path[(path.LastIndexOf(LayerSeparator) + 1)..].Split(OrdinalSeparator)[0]).DisplayName;

    public static string GetTitle(string folder) => string.Join(" / ", GetNames(folder));

    /// <summary>上の階層から順に並べた、フォルダの名前。</summary>
    public static List<string> GetNames(string folder)
    {
        var names = new List<string>();
        for (; folder.Length > 0; folder = GetFolder(folder))
            names.Insert(0, GetName(folder));
        return names;
    }
}
