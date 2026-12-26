using System.Collections.Immutable;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ExTachie.Rendering.Psd;

namespace ExTachie.Editors;

/// <summary>お気に入りの登録とお気に入りタブ。</summary>
internal sealed partial class PsdLayerTreeView
{
    // 最後に開いたタブを、YMM4 の起動中だけ記憶する
    static bool lastTabIsFavorite;

    bool IsFavoriteTab => favoriteTab.IsChecked == true;

    // 最後に開いた部位のタブを、PSD ごとに YMM4 の起動中だけ記憶する
    static readonly Dictionary<string, string> lastTabs = [];

    /// <summary>お気に入り。設定ファイルを読み取れなければ null。その間は、上書きして消さないように登録もできなくする。</summary>
    PsdSettings? favoriteSettings = new();
    IReadOnlyList<PsdFavoriteGroup> favoriteGroups = [];
    /// <summary>☆を付けるレイヤーとフォルダ。</summary>
    HashSet<PsdNode> registeredNodes = [];
    /// <summary>「フォルダ」のタブにあるフォルダ。</summary>
    HashSet<PsdNode> folderTabNodes = [];
    /// <summary>中のレイヤーを ON/OFF するフォルダ。最後に呼び出したもの。</summary>
    PsdNode? currentFolder;
    /// <summary>実際に ON/OFF を並べているフォルダ。currentFolder が非表示なら、表示中の別のフォルダになる。</summary>
    PsdNode? toggleFolder;

    /// <summary>組にして登録するために、ツリーで選んでいるレイヤー。</summary>
    readonly List<PsdNode> selection = [];

    static PsdSettings? LoadFavorites(string psdPath)
    {
        try
        {
            return PsdSettings.Load(psdPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            ErrorGuard.Log($"お気に入りのファイルを読み取れませんでした: {PsdSettings.GetFilePath(psdPath)}", ex);
            return null;
        }
    }

    void OnSettingsSaved(string psdPath, PsdSettings settings) => ErrorGuard.RunQuiet("保存した設定をレイヤーの一覧に反映できませんでした。", () =>
    {
        if (document?.FilePath != psdPath)
            return;
        SetFavorites(settings);
        UpdateRows();
    });

    void SetFavorites(PsdSettings? settings)
    {
        bool isSame = favoriteSettings is { } old && settings != null
            && old.Favorites.Count == settings.Favorites.Count && old.Favorites.Zip(settings.Favorites).All(x => x.First.Layers.SequenceEqual(x.Second.Layers))
            && old.FavoriteFolders.SequenceEqual(settings.FavoriteFolders)
            && old.FavoriteExclusions.SequenceEqual(settings.FavoriteExclusions)
            && old.FavoriteStates.Count == settings.FavoriteStates.Count && old.FavoriteStates.Zip(settings.FavoriteStates).All(x => x.First.HasSameContent(x.Second));
        favoriteSettings = settings;
        if (!isSame)
            BuildFavoriteGroups();
    }

    // ---------------- タブとマス ----------------

    /// <summary>お気に入りにできる、フォルダの直下の項目。「!」は常に表示なので選べない。反転用のレイヤーは自動的に使われる。</summary>
    IEnumerable<PsdNode> GetContents(PsdNode folder) => folder.Children.Where(x => !x.Notation.IsForced && !flippedNodes.Contains(x));

    /// <summary>中身を並べるフォルダ。「目」の中が「目」だけのように、フォルダが1つだけ入っているときは、その中を使う。</summary>
    PsdNode GetListFolder(PsdNode folder)
    {
        while (GetContents(folder).Take(2).ToArray() is [{ IsFolder: true } child])
            folder = child;
        return folder;
    }

    /// <summary>中身を並べるように登録したフォルダ（<see cref="PsdSettings.FavoriteFolders"/>）の中で、実際に並べるフォルダの場所。</summary>
    string GetListPath(string folder) => document!.FindByPath(folder) is { } node ? GetListFolder(node).Path : folder;

    /// <summary>
    /// 「フォルダ」と部位ごとに分け、部位はツリーと同じ順番に並べる。見つからないものは最後に置く。
    /// </summary>
    void BuildFavoriteGroups()
    {
        hoveredTile = null;
        registeredNodes = [];
        folderTabNodes = [];
        favoriteGroups = document == null || favoriteSettings == null ? [] : CreateFavoriteGroups(favoriteSettings);
        favoriteView.SetGroups(favoriteGroups, document == null ? null : lastTabs.GetValueOrDefault(document.FilePath));
    }

    IReadOnlyList<PsdFavoriteGroup> CreateFavoriteGroups(PsdSettings settings)
    {
        var order = document!.AllNodes.Select((x, i) => (Node: x, i)).ToDictionary(x => x.Node, x => x.i);
        var folderTiles = new List<IFavoriteTile>();
        var parts = new Dictionary<string, List<PsdFavoriteTile>>();
        var lists = settings.FavoriteFolders.ToLookup(GetListPath);

        foreach (var state in settings.FavoriteStates)
        {
            var folder = document.FindByPath(state.Folder);
            var states = new Dictionary<PsdNode, bool>();
            foreach (var (paths, isVisible) in new[] { (state.Hidden, false), (state.Shown, true) })
            {
                foreach (var path in paths)
                {
                    if (document.FindByPath(state.Folder + path) is { } node)
                        states[node] = isVisible;
                }
            }
            folderTiles.Add(new PsdFavoriteTile(PsdFavoriteTileKind.State, GetKey(state), state.Name, folder == null ? [] : [folder], states, LoadThumbnail));
            AddFolder(folder);
        }
        foreach (var favorite in settings.Favorites)
        {
            var nodes = FindNodes(favorite);
            var name = string.Join(" + ", favorite.Layers.Select(PsdFavoriteGroup.GetName));
            if (nodes is [{ IsFolder: true } folder])
            {
                folderTiles.Add(new PsdFavoriteTile(PsdFavoriteTileKind.Folder, GetKey(favorite), name, nodes, null, LoadThumbnail));
                AddFolder(folder);
                continue;
            }
            bool isItem = favorite.Layers.Count == 1;
            GetPart(PsdFavoriteGroup.GetFolder(favorite.Layers[0]))
                .Add(new PsdFavoriteTile(isItem ? PsdFavoriteTileKind.Item : PsdFavoriteTileKind.Set, isItem ? GetItemKey(favorite.Layers[0]) : GetKey(favorite), name, nodes, null, LoadThumbnail));
            if (isItem)
                registeredNodes.UnionWith(nodes);
        }
        var exclusions = settings.FavoriteExclusions.ToHashSet();
        foreach (var list in lists)
        {
            var part = GetPart(list.Key);
            // 個別に登録したものと重ねて出さない
            var keys = part.Select(x => x.Key).ToHashSet();
            foreach (var path in list)
            {
                // 途中のフォルダが1つだけのときは、どの階層にも☆を付ける
                for (var node = document.FindByPath(path); node != null; node = node.Path == list.Key ? null : GetContents(node).First())
                    registeredNodes.Add(node);
            }
            foreach (var node in document.FindByPath(list.Key) is { } folder ? GetContents(folder) : [])
            {
                if (exclusions.Contains(node.Path))
                    continue;
                registeredNodes.Add(node);
                if (keys.Add(GetItemKey(node.Path)))
                    part.Add(new PsdFavoriteTile(PsdFavoriteTileKind.Item, GetItemKey(node.Path), node.Notation.DisplayName, [node], null, LoadThumbnail));
            }
        }

        var titles = GetTitles(parts.Keys.ToDictionary(x => x, x => lists[x].FirstOrDefault() ?? x));
        var result = parts
            .Select(x =>
            {
                var folder = x.Key.Length == 0 ? document.Root : document.FindByPath(x.Key);
                var path = x.Key.Length == 0 ? "フォルダに入っていないレイヤー" : PsdFavoriteGroup.GetTitle(x.Key);
                return (Order: folder == null ? int.MaxValue : order.GetValueOrDefault(folder, -1), Group: new PsdFavoriteGroup(x.Key, titles[x.Key], path, [.. lists[x.Key]],
                    folder != null ? null : "フォルダが見つかりません", [.. x.Value.OrderBy(GetOrder).ThenBy(tile => tile.Count)]));
            })
            .OrderBy(x => x.Order)
            .Select(x => x.Group);
        return folderTiles.Count == 0
            ? [.. result]
            : [new PsdFavoriteGroup(null, "フォルダ", "フォルダの中のレイヤーの状態を呼び出す", [], null, [.. folderTiles, new PsdAddTile(LoadThumbnail)]), .. result];

        int GetOrder(PsdFavoriteTile tile) => tile.IsMissing ? int.MaxValue : tile.Nodes.Min(x => order[x]);

        List<PsdFavoriteTile> GetPart(string folder)
        {
            if (!parts.TryGetValue(folder, out var tiles))
                parts[folder] = tiles = [];
            return tiles;
        }

        void AddFolder(PsdNode? folder)
        {
            if (folder == null)
                return;
            registeredNodes.Add(folder);
            folderTabNodes.Add(folder);
        }
    }

    /// <summary>部位の名前。同じ名前のフォルダは、見分けられるまで上の階層の名前を付ける。</summary>
    /// <param name="folders">部位と、名前に使うフォルダの場所。</param>
    static Dictionary<string, string> GetTitles(Dictionary<string, string> folders)
    {
        var names = folders.ToDictionary(x => x.Key, x => x.Value.Length == 0 ? ["フォルダなし"] : PsdFavoriteGroup.GetNames(x.Value));
        var lengths = folders.ToDictionary(x => x.Key, _ => 1);
        while (true)
        {
            var titles = names.ToDictionary(x => x.Key, x => string.Join(" / ", x.Value.TakeLast(lengths[x.Key])));
            var extended = titles.GroupBy(x => x.Value).Where(x => x.Count() > 1).SelectMany(x => x).Select(x => x.Key).Where(x => lengths[x] < names[x].Count).ToList();
            if (extended.Count == 0)
                return titles;
            foreach (var key in extended)
                lengths[key]++;
        }
    }

    static string GetItemKey(string path) => "item:" + path;
    static string GetKey(PsdFolderState state) => "state:" + state.Id;
    // レイヤーの順番が違っても、同じ組とみなす
    static string GetKey(PsdFavorite favorite) => "favorite:" + string.Join('\0', favorite.Layers.Distinct().Order(StringComparer.Ordinal));

    IReadOnlyList<PsdNode> FindNodes(PsdFavorite favorite)
    {
        var nodes = favorite.Layers.Select(document!.FindByPath).OfType<PsdNode>().Distinct().ToList();
        // 手で編集したファイルに別々のフォルダのレイヤーが入っていれば、見つからないものとして扱う
        return nodes.Count == favorite.Layers.Count && nodes.All(x => x.Parent == nodes[0].Parent) ? nodes : [];
    }

    void UpdateFavorites()
    {
        foreach (var group in favoriteGroups)
        {
            foreach (var tile in group.Tiles)
            {
                if (!tile.IsMissing)
                    tile.Update(IsActive(group, tile), [.. tile.Nodes.SelectMany(x => GetThumbnailLayers(x, tile))]);
            }
            UpdateCurrentFolder(group);
        }
        favoriteView.Message = favoriteSettings == null ? $"お気に入りのファイルを読み取れません。\n{PsdSettings.GetFilePath(document!.FilePath)}"
            : favoriteGroups.Count == 0 ? "お気に入りはまだありません。「レイヤー」タブの☆を押して登録してください"
            : string.Empty;
    }

    bool IsActive(PsdFavoriteGroup group, PsdFavoriteTile tile) => PsdLayerState.IsVisible(tile.Nodes[0].Parent!, enabled) && tile.Kind switch
    {
        PsdFavoriteTileKind.Set => PsdFavoriteState.IsActive(tile.Nodes, group.Sets, enabled),
        PsdFavoriteTileKind.State => enabled.Contains(tile.Nodes[0]) && HasCurrentState(tile),
        _ => enabled.Contains(tile.Nodes[0]),
    };

    bool HasCurrentState(PsdFavoriteTile tile) => tile.States.All(x => enabled.Contains(x.Key) == x.Value);

    HashSet<string> GetThumbnailLayers(PsdNode node, PsdFavoriteTile tile)
    {
        if (tile.Kind != PsdFavoriteTileKind.State)
            return GetThumbnailLayers(node);
        var layers = new HashSet<string>();
        PsdLayerState.AddVisibleLayers(node, x => tile.States.TryGetValue(x, out bool isVisible) ? isVisible : enabled.Contains(x), layers);
        return layers;
    }

    /// <summary>「フォルダ」のタブで、表示中のフォルダのレイヤーの ON/OFF と、いまの状態を登録するマスを更新する。</summary>
    void UpdateCurrentFolder(PsdFavoriteGroup group)
    {
        if (group.AddTile is not { } add)
            return;
        var folders = group.Tiles.Where(x => !x.IsMissing).Select(x => x.Nodes[0]).Distinct().Where(x => PsdLayerState.IsVisible(x, enabled)).ToList();
        var folder = currentFolder != null && folders.Contains(currentFolder) ? currentFolder : folders.FirstOrDefault();
        bool isRegistered = folder == null || group.Tiles.Any(x => x.Kind == PsdFavoriteTileKind.State && x.Folder == folder && (x.States.Count > 0 || folder.Children.Count == 0) && HasCurrentState(x));
        toggleFolder = folder;
        add.Update(isRegistered ? null : folder, isRegistered ? [] : GetThumbnailLayers(folder!));

        var nodes = folder == null ? [] : GetToggleNodes(folder).ToList();
        if (!group.Toggles.Select(x => x.Source).SequenceEqual(nodes))
            group.Toggles = CreateToggles(folder!, nodes);
        foreach (var toggle in group.Toggles)
            toggle.IsChecked = enabled.Contains((PsdNode)toggle.Source);
    }

    /// <summary>同じ名前のものがあれば、中のフォルダの名前も付けて見分ける。</summary>
    static IReadOnlyList<FavoriteToggle> CreateToggles(PsdNode folder, IReadOnlyList<PsdNode> nodes)
    {
        var duplicates = nodes.GroupBy(x => x.Notation.DisplayName).Where(x => x.Count() > 1).Select(x => x.Key).ToHashSet();
        var counts = new Dictionary<string, int>();
        var result = new List<FavoriteToggle>();
        foreach (var node in nodes)
        {
            var name = node.Notation.DisplayName;
            if (duplicates.Contains(name))
            {
                name = PsdFavoriteGroup.GetTitle(node.Path[folder.Path.Length..]);
                int count = counts[name] = counts.GetValueOrDefault(name) + 1;
                if (count > 1)
                    name = $"{name} ({count})";
            }
            result.Add(new FavoriteToggle(name, PsdFavoriteGroup.GetTitle(node.Path), node));
        }
        return result;
    }

    /// <summary>ON/OFF できるレイヤー。非表示のフォルダの中は、切り替えても絵が変わらないので出さない。</summary>
    IEnumerable<PsdNode> GetToggleNodes(PsdNode folder) => folder.Children.Where(x => !flippedNodes.Contains(x)).SelectMany(x =>
        x.IsFolder ? enabled.Contains(x) || x.Notation.IsForced ? GetToggleNodes(x) : []
        : x.Notation.IsRadio || x.Notation.IsForced ? [] : [x]);

    // ---------------- 呼び出し ----------------

    /// <param name="isPreview">マウスを重ねたときのプレビューか。表示中の項目も、表示したときの絵を出す。</param>
    List<(PsdNode Node, bool IsVisible)> GetFavoriteChanges(PsdFavoriteTile tile, bool isPreview = false)
    {
        var node = tile.Nodes[0];
        // 「*」の付いていないレイヤーは同時に使うものがあるので、1つずつ切り替える
        if (!isPreview && tile.Kind == PsdFavoriteTileKind.Item && !node.IsFolder && !node.Notation.IsRadio && PsdLayerState.IsVisible(node, enabled))
            return [(node, false)];

        // 上の階層のフォルダが非表示だと、選んでも絵が変わらないので、一緒に表示する
        var changes = new List<(PsdNode, bool)>();
        for (var parent = node.Parent; parent?.Parent != null; parent = parent.Parent)
        {
            if (!enabled.Contains(parent))
                changes.Insert(0, (parent, true));
        }
        switch (tile.Kind)
        {
            case PsdFavoriteTileKind.Set:
                changes.AddRange(PsdFavoriteState.GetChanges(tile.Nodes, favoriteGroups.FirstOrDefault(x => x.Tiles.Any(y => y.Key == tile.Key))?.Sets ?? [], enabled));
                break;
            case PsdFavoriteTileKind.State:
                changes.Add((node, true));
                // 変更の多い PSD で遅くならないよう、変わるものだけにする。土台が分からないときは、すべて記録する
                bool isKnown = GetBase().IsKnown;
                changes.AddRange(tile.States.Where(x => !isKnown || enabled.Contains(x.Key) != x.Value).OrderBy(x => x.Value).Select(x => (x.Key, x.Value)));
                break;
            default:
                changes.Add((node, true));
                break;
        }
        return changes;
    }

    void ApplyFavorite(PsdFavoriteTile tile, bool isPreview = false)
    {
        if (tile.IsMissing)
            return;
        if (tile.Kind is PsdFavoriteTileKind.State or PsdFavoriteTileKind.Folder)
            currentFolder = tile.Folder;
        var changes = GetFavoriteChanges(tile, isPreview);
        Edit(changes);
        // 表示が変わらなくても、ON/OFF を並べるフォルダは変わる
        UpdateFavorites();
    }

    // ---------------- 登録 ----------------

    void ToggleSelected(PsdNode node)
    {
        if (node.Notation.IsForced)
            return;
        if (!selection.Remove(node))
        {
            // 組にできないもの（別のフォルダ、ほかの「*」）は選択から外す
            selection.RemoveAll(x => !PsdFavoriteState.CanCombine(x, node));
            selection.Add(node);
        }
        UpdateRows();
    }

    void ClearSelection()
    {
        if (selection.Count == 0)
            return;
        selection.Clear();
        UpdateRows();
    }

    /// <summary>同じフォルダのレイヤーを組にして登録する。</summary>
    void AddSet(IReadOnlyCollection<PsdNode> nodes)
    {
        ImmutableList<string> layers = [.. nodes.OrderBy(x => x.Parent!.Children.IndexOf(x)).Select(x => x.Path)];
        ClearSelection();
        SaveFavorites($"選択した{layers.Count}つを組にして登録しました", false, PsdFavoriteGroup.GetKey(PsdFavoriteGroup.GetFolder(layers[0])),
            x => x.Favorites.Any(favorite => favorite.HasSameLayers(layers)) ? x : x with { Favorites = x.Favorites.Add(new PsdFavorite { Layers = layers }) });
    }

    /// <summary>☆の登録と解除。</summary>
    void ToggleFavorite(PsdNode node)
    {
        if (node.Notation.IsForced || favoriteSettings == null)
            return;
        if (registeredNodes.Contains(node))
            Unregister(node);
        else
            Register(node);
    }

    /// <summary>
    /// レイヤーは、そのフォルダの部位のタブに入れる。
    /// フォルダは、1つを選ぶものなら中身を部位のタブに並べ、複数のレイヤーでできたポーズなどなら状態ごと「フォルダ」のタブに入れる。
    /// </summary>
    void Register(PsdNode node)
    {
        ClearSelection();
        if (node.IsFolder)
        {
            if (IsPose(node))
                AddState(node);
            else
                AddList(node, null);
            return;
        }
        var parent = node.Parent!.Path;
        SaveFavorites($"「{node.Notation.DisplayName}」を登録しました", false, PsdFavoriteGroup.GetKey(parent), x => x.FavoriteFolders.Any(folder => GetListPath(folder) == parent)
            ? x with { FavoriteExclusions = x.FavoriteExclusions.Remove(node.Path) }
            : x.Favorites.Any(favorite => favorite.HasSameLayers([node.Path])) ? x : x with { Favorites = x.Favorites.Add(new PsdFavorite { Layers = [node.Path] }) });
    }

    bool IsPose(PsdNode folder)
    {
        var contents = GetContents(GetListFolder(folder)).ToList();
        return contents.Count == 0 || contents.Count(x => x.Notation.IsRadio) < 2 && contents.Count(enabled.Contains) > 1;
    }

    /// <summary>フォルダの中のいまの状態を「フォルダ」のタブに登録する。</summary>
    /// <param name="replaced">代わりに外す、中身を並べる登録の部位。</param>
    void AddState(PsdNode folder, PsdFavoriteGroup? replaced = null)
    {
        currentFolder = folder;
        var state = GetCurrentState(folder);
        SaveFavorites($"「{GetNewName(favoriteSettings!)}」を登録しました", replaced != null, PsdFavoriteGroup.StatesKey, x =>
        {
            x = replaced == null ? x : CleanUp(x with { FavoriteFolders = x.FavoriteFolders.RemoveAll(replaced.Lists.Contains) });
            return x with { FavoriteStates = x.FavoriteStates.Add(state with { Name = GetNewName(x) }) };
        });

        string GetNewName(PsdSettings settings)
        {
            var names = settings.FavoriteStates.Select(x => x.Name).ToHashSet();
            var name = state.Name;
            for (int i = 2; names.Contains(name); i++)
                name = $"{state.Name} ({i})";
            return name;
        }
    }

    PsdFolderState GetCurrentState(PsdNode folder)
    {
        var nodes = folder.Descendants().Where(x => !x.Notation.IsForced && !IsFlipped(x)).ToLookup(enabled.Contains, x => x.Path[folder.Path.Length..]);
        return new PsdFolderState { Id = Guid.NewGuid().ToString("N"), Folder = folder.Path, Name = folder.Notation.DisplayName, Shown = [.. nodes[true]], Hidden = [.. nodes[false]] };
    }

    /// <summary>フォルダの中身を部位のタブに並べる。</summary>
    /// <param name="replaced">代わりに外す、「フォルダ」のタブのマス。</param>
    void AddList(PsdNode folder, PsdFavoriteTile? replaced)
    {
        var list = GetListFolder(folder);
        SaveFavorites($"「{folder.Notation.DisplayName}」を登録しました", replaced != null, PsdFavoriteGroup.GetKey(list.Path), x =>
        {
            x = replaced == null ? x : RemoveTiles(x, [replaced]);
            return x with
            {
                FavoriteFolders = x.FavoriteFolders.RemoveAll(path => GetListPath(path) == list.Path).Add(folder.Path),
                FavoriteExclusions = x.FavoriteExclusions.RemoveAll(path => PsdFavoriteGroup.GetFolder(path) == list.Path),
            };
        });
    }

    void Unregister(PsdNode node)
    {
        ClearSelection();
        var list = node.IsFolder ? GetListFolder(node).Path : null;
        SaveFavorites($"「{node.Notation.DisplayName}」を外しました", true, null, x => CleanUp(Exclude(x, node) with
        {
            Favorites = x.Favorites.RemoveAll(favorite => favorite.HasSameLayers([node.Path])),
            FavoriteStates = x.FavoriteStates.RemoveAll(state => state.Folder == node.Path),
            // 中のフォルダだけを登録したときは、上のフォルダを外しても残す
            FavoriteFolders = x.FavoriteFolders.RemoveAll(path => list != null && GetListPath(path) == list && node.Path.StartsWith(path, StringComparison.Ordinal)),
        }));
    }

    void RemoveFavorites(IReadOnlyCollection<PsdFavoriteTile> tiles)
        => SaveFavorites(tiles.Count == 1 ? $"「{tiles.First().Name}」を外しました" : $"{tiles.Count}件を外しました", true, null, x => RemoveTiles(x, tiles));

    PsdSettings RemoveTiles(PsdSettings settings, IReadOnlyCollection<PsdFavoriteTile> tiles)
    {
        var keys = tiles.Select(x => x.Key).ToHashSet();
        settings = settings with
        {
            FavoriteStates = settings.FavoriteStates.RemoveAll(x => keys.Contains(GetKey(x))),
            Favorites = settings.Favorites.RemoveAll(x => keys.Contains(GetKey(x)) || x.Layers.Count == 1 && FindNodes(x) is not [{ IsFolder: true }] && keys.Contains(GetItemKey(x.Layers[0]))),
        };
        foreach (var tile in tiles.Where(x => x is { Kind: PsdFavoriteTileKind.Item, IsMissing: false }))
            settings = Exclude(settings, tile.Nodes[0]);
        return CleanUp(settings);
    }

    /// <summary>中身を並べる登録に含まれるなら、除くものに加える。</summary>
    PsdSettings Exclude(PsdSettings settings, PsdNode node)
        => settings.FavoriteFolders.Any(x => GetListPath(x) == node.Parent!.Path) && !settings.FavoriteExclusions.Contains(node.Path)
            ? settings with { FavoriteExclusions = settings.FavoriteExclusions.Add(node.Path) }
            : settings;

    /// <summary>中身をすべて除いた登録と、登録を外したフォルダの除くものを消す。</summary>
    PsdSettings CleanUp(PsdSettings settings)
    {
        var folders = settings.FavoriteFolders.RemoveAll(x => document!.FindByPath(x) is { } node
            && GetContents(GetListFolder(node)).ToList() is { Count: > 0 } contents && contents.All(y => settings.FavoriteExclusions.Contains(y.Path)));
        var lists = folders.Select(GetListPath).ToHashSet();
        return settings with { FavoriteFolders = folders, FavoriteExclusions = settings.FavoriteExclusions.RemoveAll(x => !lists.Contains(PsdFavoriteGroup.GetFolder(x))) };
    }

    // ---------------- 保存 ----------------

    /// <summary>お気に入りを変えて保存し、案内を出す。</summary>
    /// <param name="canUndo">案内に「取り消す」を付けるか。</param>
    /// <param name="tab">開く部位のタブ。null なら変えない。</param>
    void SaveFavorites(string text, bool canUndo, string? tab, Func<PsdSettings, PsdSettings> update)
    {
        if (document == null)
            return;
        PsdSettings before = new(), after = new();
        bool isSaved = SaveSettings(x =>
        {
            before = x;
            return after = update(x);
        });
        if (!isSaved)
            return;
        if (tab != null)
        {
            lastTabs[document.FilePath] = tab;
            favoriteView.SelectTab(tab);
        }
        notice.Show(text, !canUndo ? null : () => SaveSettings(x => x with
        {
            Favorites = Revert(x.Favorites, before.Favorites, after.Favorites, GetKey),
            FavoriteFolders = Revert(x.FavoriteFolders, before.FavoriteFolders, after.FavoriteFolders, path => path),
            FavoriteExclusions = Revert(x.FavoriteExclusions, before.FavoriteExclusions, after.FavoriteExclusions, path => path),
            FavoriteStates = [.. Revert(x.FavoriteStates, before.FavoriteStates, after.FavoriteStates, GetContentKey).DistinctBy(state => state.Id)],
        }));

        static string GetContentKey(PsdFolderState state) => string.Join('\0', [state.Id, state.Name, .. state.Shown, string.Empty, .. state.Hidden]);

        // そのあとに別の場所で登録したものや外したものは変えない
        static ImmutableList<T> Revert<T>(ImmutableList<T> current, ImmutableList<T> before, ImmutableList<T> after, Func<T, string> getKey)
        {
            var beforeKeys = before.Select(getKey).ToHashSet();
            var afterKeys = after.Select(getKey).ToHashSet();
            var result = current.Where(x => beforeKeys.Contains(getKey(x)) || !afterKeys.Contains(getKey(x))).ToList();
            FavoriteRestorer.Restore(result, before, before.Where(x => !afterKeys.Contains(getKey(x))), getKey);
            return [.. result];
        }
    }

    /// <returns>保存できたか。</returns>
    bool SaveSettings(Func<PsdSettings, PsdSettings> update)
    {
        if (document == null)
            return false;
        try
        {
            PsdSettings.Update(document.FilePath, update);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            ErrorGuard.Log("お気に入りを保存できませんでした。", ex);
            MessageBox.Show($"お気に入りを保存できませんでした。\n{ex.Message}", ErrorGuard.Caption);
            return false;
        }
    }

    /// <summary>登録しているかどうかで並びが変わらないように、いつも両方を出す。</summary>
    IEnumerable<MenuItem> CreateFavoriteMenuItems(PsdNode node)
    {
        if (selection.Count > 1 && selection.Contains(node))
        {
            var nodes = selection.ToArray();
            return [EditorGuard.CreateMenuItem($"選択した{nodes.Length}つを組にしてお気に入りに登録", favoriteSettings != null, () => AddSet(nodes))];
        }
        ClearSelection();
        bool isRegistered = registeredNodes.Contains(node);
        return
        [
            EditorGuard.CreateMenuItem("お気に入りに登録", favoriteSettings != null && !isRegistered && !node.Notation.IsForced, () => Register(node)),
            EditorGuard.CreateMenuItem("お気に入りから外す", isRegistered, () => Unregister(node)),
        ];
    }

    // ---------------- お気に入りタブの操作 ----------------

    void OnTabChecked(object sender, RoutedEventArgs e) => ErrorGuard.Run("タブを切り替えられませんでした。", () =>
    {
        if (mode != PsdLayerTreeMode.Picker)
            lastTabIsFavorite = IsFavoriteTab;
        layerPanel.Visibility = IsFavoriteTab ? Visibility.Collapsed : Visibility.Visible;
        favoriteView.Visibility = IsFavoriteTab ? Visibility.Visible : Visibility.Collapsed;
        searchArea.Visibility = layerPanel.Visibility;
        favoriteView.ClearSelection();
        notice.Hide();
        HidePreview();
    });

    void OnFavoriteTabChanged()
    {
        if (document != null && favoriteView.CurrentTab is { } tab)
            lastTabs[document.FilePath] = tab;
    }

    void OnTileMouseDown(object sender, MouseButtonEventArgs e) => ErrorGuard.Run("お気に入りを操作できませんでした。", () =>
    {
        if (Owner == null)
            return;
        e.Handled = true;
        HidePreview();
        if (sender is PsdAddTile { Folder: { } folder })
        {
            if (e.ChangedButton == MouseButton.Left)
                AddState(folder);
        }
        else if (sender is PsdFavoriteTile tile)
        {
            if (e.ChangedButton == MouseButton.Left)
                ApplyFavorite(tile);
            else if (e.ChangedButton == MouseButton.Right)
                OpenTileMenu(tile);
        }
    });

    void OpenTileMenu(PsdFavoriteTile tile)
    {
        var menu = new ContextMenu { PlacementTarget = favoriteView };
        if (tile.IsSelected && favoriteView.SelectedKeys.Count > 1)
        {
            var keys = favoriteView.SelectedKeys.ToHashSet();
            var selected = favoriteGroups.SelectMany(x => x.Tiles).Where(x => keys.Contains(x.Key)).ToArray();
            Add($"選択した{selected.Length}件をお気に入りから外す", true, () => RemoveFavorites(selected));
            menu.IsOpen = true;
            return;
        }
        Add("適用", !tile.IsMissing, () => ApplyFavorite(tile, true));
        if (tile.Kind is PsdFavoriteTileKind.State or PsdFavoriteTileKind.Folder)
        {
            Add("いまの状態で上書き", !tile.IsMissing, () => OverwriteState(tile));
            Add("名前を変える", true, () => favoriteView.BeginRename(tile));
            Add("中身を並べる", tile.Folder is { } folder && GetContents(folder).Any(), () => AddList(tile.Folder!, tile));
        }
        else
        {
            // レイヤー1つなら、クリックで非表示にできる。「*」は必ず1つ表示するものなので、非表示にできない
            if (tile.Folder != null || tile.Nodes.Count > 1)
            {
                var normals = tile.Nodes.Where(x => !x.Notation.IsRadio && enabled.Contains(x)).ToArray();
                if (tile.Nodes.Any(x => !x.Notation.IsRadio))
                    Add("非表示にする", normals.Length > 0, () => Edit(normals.Select(x => (x, false))));
            }
            if (tile.Folder is { } child && !folderTabNodes.Contains(child) && !favoriteSettings!.FavoriteFolders.Any(x => GetListPath(x) == GetListFolder(child).Path))
                Add("お気に入りに登録", true, () => Register(child));
        }
        menu.Items.Add(new Separator());
        Add("お気に入りから外す", true, () => RemoveFavorites([tile]));
        menu.IsOpen = true;

        void Add(string header, bool isEnabled, Action action) => menu.Items.Add(EditorGuard.CreateMenuItem(header, isEnabled, action));
    }

    void OnTileRemoving(IFavoriteTile sender)
    {
        if (sender is PsdFavoriteTile tile)
            RemoveFavorites([tile]);
    }

    void OverwriteState(PsdFavoriteTile tile)
    {
        var state = GetCurrentState(tile.Folder!);
        SaveFavorites($"「{tile.Name}」を上書きしました", true, null, x => UpdateState(x, tile, y => y with { Shown = state.Shown, Hidden = state.Hidden }));
    }

    void OnTileRenamed(IFavoriteTile sender, string name)
    {
        if (sender is PsdFavoriteTile tile)
            SaveSettings(x => UpdateState(x, tile, y => y with { Name = name }));
    }

    /// <summary>以前のバージョンで登録したフォルダは、状態を記録する形式に変える。</summary>
    PsdSettings UpdateState(PsdSettings settings, PsdFavoriteTile tile, Func<PsdFolderState, PsdFolderState> update)
        => tile.Kind == PsdFavoriteTileKind.State
            ? settings with { FavoriteStates = [.. settings.FavoriteStates.Select(x => GetKey(x) == tile.Key ? update(x) : x)] }
            : RemoveTiles(settings, [tile]) with
            {
                FavoriteStates = settings.FavoriteStates.Add(update(new PsdFolderState { Id = Guid.NewGuid().ToString("N"), Folder = tile.Folder!.Path, Name = tile.Name })),
            };

    void OnToggleClicked(FavoriteToggle toggle)
    {
        if (Owner == null || toggle.Source is not PsdNode node)
            return;
        HidePreview();
        currentFolder = toggleFolder;
        Edit([(node, !enabled.Contains(node))]);
    }

    void OpenFavoriteGroupMenu(IFavoriteGroup sender)
    {
        var group = (PsdFavoriteGroup)sender;
        HidePreview();
        var menu = new ContextMenu { PlacementTarget = favoriteView };
        if (group.Lists.Count > 0 && document?.FindByPath(group.Lists[0]) is { } folder)
            menu.Items.Add(EditorGuard.CreateMenuItem("1つにまとめる", true, () => AddState(folder, group)));
        menu.Items.Add(EditorGuard.CreateMenuItem("この部位をすべて外す", true, () => SaveFavorites(
            $"「{group.Title}」の{group.Tiles.Count}件を外しました", true, null,
            x => RemoveTiles(x with { FavoriteFolders = x.FavoriteFolders.RemoveAll(group.Lists.Contains) }, group.Tiles))));
        menu.IsOpen = true;
    }

    void OnTileHovered(object? sender)
    {
        hoveredTile = sender is PsdFavoriteTile { IsMissing: false } tile ? tile : null;
        if (sender == null)
        {
            HidePreview();
            return;
        }
        previewTimer.Stop();
        previewTimer.Start();
    }
}
