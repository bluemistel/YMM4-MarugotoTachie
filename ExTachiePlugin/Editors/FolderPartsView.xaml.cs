using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using ExTachie.Rendering.Psd;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Settings;

namespace ExTachie.Editors;

/// <summary>
/// 動く立ち絵（フォルダ）の部位のファイルを選ぶ画面。
/// お気に入りは、YMM4 のファイルの一覧にある☆（<see cref="FileGroup.FavoriteFiles"/>）をそのまま使う。
/// </summary>
internal sealed partial class FolderPartsView : UserControl, IItemEditorView<FolderPartsView>, IPropertyEditorControl2
{
    const int PreviewSize = 360;
    const double MinListHeight = 120;

    static double listHeight = 320;
    // 最後に開いた部位のタブを、YMM4 の起動中だけ記憶する
    static string? lastTab;
    // 最後に開いたタブを、YMM4 の起動中だけ記憶する
    static bool lastTabIsFavorite;

    readonly bool isWindow;
    readonly List<PartFileSelector> selectors = [];
    readonly Dictionary<PartKind, FrameworkElement> rows = [];
    readonly DispatcherTimer previewTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    IReadOnlyList<FolderFavoriteGroup> favoriteGroups = [];
    bool isBuildPending;
    FolderTile? hoveredTile;
    CancellationTokenSource? previewCancellation;
    IEditorInfo? editorInfo;

    public ExCharacterParameter? CharacterParameter { get; private set; }

    public ExPartsParameterBase? Owner { get; private set; }

    /// <summary>別ウィンドウのときに、元になる設定欄。</summary>
    public FolderPartsView? Host { get; set; }

    IEditorInfo? EditorInfo => Host?.editorInfo ?? editorInfo;

    public event EventHandler? BeginEdit;
    public event EventHandler? EndEdit;

    public static string WindowTitle => "立ち絵のパーツ";

    public static FolderPartsView CreateForWindow() => new(true);

    public void RaiseBeginEdit() => BeginEdit?.Invoke(this, EventArgs.Empty);
    public void RaiseEndEdit() => EndEdit?.Invoke(this, EventArgs.Empty);

    static FileGroup FavoriteGroup => FileSettings.Default.Groups.TachieParts;

    public FolderPartsView() : this(false)
    {
    }

    FolderPartsView(bool isWindow)
    {
        InitializeComponent();
        this.isWindow = isWindow;
        foreach (var kind in TachiePaths.AllParts)
            AddSelector(kind);
        previewTimer.Tick += (_, _) => ShowPreview();
        IsVisibleChanged += (_, _) => HidePreview();
        MainWindowMonitor.Watch(PsdPreviewService.Instance.Shutdown);
        if (isWindow)
        {
            windowButton.Visibility = Visibility.Collapsed;
            partsPanel.Child = null;
            partsPanel.Child = new ScrollViewer
            {
                Content = partsList,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
            };
        }
        else
        {
            VerticalAlignment = VerticalAlignment.Top;
        }
        (lastTabIsFavorite ? favoriteTab : partsTab).IsChecked = true;
    }

    void AddSelector(PartKind kind)
    {
        var selector = new PartFileSelector(kind);
        selector.Inner.BeginEdit += (_, _) => RaiseBeginEdit();
        selector.Inner.EndEdit += (_, _) => RaiseEndEdit();
        selectors.Add(selector);

        // YMM4 の設定欄と同じ並びにする
        var label = new TextBlock
        {
            Text = TachiePaths.GetDisplayName(kind),
            HorizontalAlignment = YMMSettings.Default.EditorLabelPosition switch
            {
                EditorLabelPosition.Left => HorizontalAlignment.Left,
                EditorLabelPosition.Right => HorizontalAlignment.Right,
                _ => HorizontalAlignment.Center,
            },
        };
        var row = new Grid { Margin = new Thickness(0, 0, 0, 2) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.Children.Add(new Viewbox { Child = label, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = label.HorizontalAlignment, Height = 26, Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Top });
        row.Children.Add(selector);
        Grid.SetColumn(selector, 1);
        partsList.Children.Add(row);
        rows.Add(kind, row);
    }

    // ---------------- 編集するアイテム ----------------

    public void Attach(ExCharacterParameter? characterParameter, ExPartsParameterBase? owner)
    {
        Detach();
        CharacterParameter = characterParameter;
        Owner = owner;
        if (characterParameter != null)
            characterParameter.PropertyChanged += OnSourcePropertyChanged;
        if (owner != null)
        {
            owner.PropertyChanged += OnSourcePropertyChanged;
            foreach (var selector in selectors)
                selector.Attach(characterParameter, owner);
        }
        FavoriteGroup.FavoriteFiles.CollectionChanged += OnFavoritesChanged;
        TachieFormatState.Attach(owner, characterParameter);
        Refresh();
    }

    public void Detach()
    {
        if (CharacterParameter != null)
            CharacterParameter.PropertyChanged -= OnSourcePropertyChanged;
        if (Owner != null)
            Owner.PropertyChanged -= OnSourcePropertyChanged;
        FavoriteGroup.FavoriteFiles.CollectionChanged -= OnFavoritesChanged;
        foreach (var selector in selectors)
            selector.Detach();
        CharacterParameter = null;
        Owner = null;
        HidePreview();
        notice.Hide();
        SetGroups([]);
    }

    public void SetEditorInfo(IEditorInfo? info)
    {
        editorInfo = info;
        // キャラクターの設定画面にはタイムラインがない
        extractButton.IsEnabled = info is { EditorType: EditorType.ItemEditor };
    }

    void OnSourcePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (ReferenceEquals(sender, CharacterParameter) || e.PropertyName == nameof(ExPartsParameterBase.EditorTachieSlot))
            Dispatcher.BeginInvoke(Refresh);
        else
        {
            Dispatcher.BeginInvoke(() =>
            {
                UpdateRows();
                UpdateTiles();
            });
        }
    }

    void OnFavoritesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // まとめて外すと1件ごとに通知されるので、一覧は最後に1回だけ作り直す
        if (isBuildPending)
            return;
        isBuildPending = true;
        Dispatcher.BeginInvoke(() =>
        {
            isBuildPending = false;
            BuildGroups();
        });
    }

    string? TachieDirectory => Owner == null ? null : CharacterParameter?.GetFolder(TachieEditorHints.GetSlot(CharacterParameter, Owner));

    void Refresh() => ErrorGuard.RunQuiet("パーツの設定欄を更新できませんでした。", () =>
    {
        var text = Owner == null || (CharacterParameter != null && CharacterParameter.GetTachie(TachieEditorHints.GetSlot(CharacterParameter, Owner)).Kind == SubTachieKind.Psd)
            ? "動く立ち絵（フォルダ）を使うアイテムを選択してください"
            : null;
        message.Text = text;
        message.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
        content.Visibility = text == null ? Visibility.Visible : Visibility.Hidden;
        toolbar.IsEnabled = text == null;
        extractButton.Visibility = text == null ? Visibility.Visible : Visibility.Hidden;
        UpdateRows();
        BuildGroups();
    });

    /// <summary>フォルダを指定していない追加パーツの欄を隠す。アイテムに値が残っている間は、選択を外せるように出しておく。</summary>
    void UpdateRows() => ErrorGuard.RunQuiet("パーツの欄の表示を更新できませんでした。", () =>
    {
        if (Owner == null || CharacterParameter == null)
            return;
        foreach (var kind in TachiePaths.ExtraParts)
        {
            bool isUsed = TachiePaths.GetIniKey(kind, CharacterParameter) != null || !string.IsNullOrEmpty(Owner.GetPart(kind));
            rows[kind].Visibility = isUsed ? Visibility.Visible : Visibility.Collapsed;
        }
    });

    // ---------------- お気に入り ----------------

    bool IsFavoriteTab => favoriteTab.IsChecked == true;

    void SetGroups(IReadOnlyList<FolderFavoriteGroup> groups)
    {
        hoveredTile = null;
        favoriteGroups = groups;
        favoriteView.SetGroups(groups, lastTab);
    }

    /// <summary>部位のフォルダにある、☆の付いたファイルを並べる。見つからないファイルは出さないが、登録は消さない。</summary>
    void BuildGroups() => ErrorGuard.RunQuiet("お気に入りを表示できませんでした。", () =>
    {
        if (!IsFavoriteTab || Owner == null || CharacterParameter == null)
            return;
        var directory = TachieDirectory;
        var favorites = FavoriteGroup.FavoriteFiles
            .Where(x => !string.IsNullOrWhiteSpace(x) && Path.IsPathFullyQualified(x) && TachiePaths.IsListed(x))
            .Select(x => (Path: x, FullPath: Path.GetFullPath(x)))
            .DistinctBy(x => x.FullPath, StringComparer.OrdinalIgnoreCase)
            .ToLookup(x => Path.GetDirectoryName(x.FullPath) ?? string.Empty, x => x.Path, StringComparer.OrdinalIgnoreCase);

        var groups = new List<FolderFavoriteGroup>();
        foreach (var kind in TachiePaths.AllParts)
        {
            if (TachiePaths.GetPartDirectory(directory, kind, CharacterParameter) is not { } folder)
                continue;
            var tiles = favorites[Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder))]
                .Where(x => (FileSettings.Default.FileExtensions.GetFileType(x) & (FileType.画像 | FileType.動画)) != 0 && File.Exists(x))
                .OrderBy(x => Path.GetFileName(x), new NaturalComparer())
                .Select(x => new FolderFavoriteTile(kind, x))
                .ToList();
            if (tiles.Count > 0)
                groups.Add(CreateGroup(kind, tiles));
        }
        SetGroups(groups);
        favoriteView.Message = groups.Count > 0 ? string.Empty
            : directory == null ? "キャラクターの設定で立ち絵のフォルダを指定してください"
            : "お気に入りはまだありません。「パーツ」タブの一覧で、画像の☆をクリックして登録してください";
        UpdateTiles();

        // 追加パーツは、タブが長くならないようにフォルダ名だけを出し、重ねる位置はツールチップに出す
        FolderFavoriteGroup CreateGroup(PartKind kind, IReadOnlyList<FolderFavoriteTile> tiles)
        {
            var name = TachiePaths.GetDisplayName(kind);
            var folder = TachiePaths.IsExtra(kind) ? CharacterParameter.GetExtraFolder(kind) : null;
            return new FolderFavoriteGroup(kind, folder ?? name, folder == null ? name : $"{name} {folder}", tiles);
        }
    }, ShowFavoriteError);

    void ShowFavoriteError()
    {
        SetGroups([]);
        favoriteView.Message = "お気に入りを表示できません。詳細は YMM4 のログに記録しました";
    }

    void UpdateTiles() => ErrorGuard.RunQuiet("お気に入りの表示を更新できませんでした。", () =>
    {
        if (Owner == null || CharacterParameter == null)
            return;
        var directory = TachieDirectory;
        foreach (var group in favoriteGroups)
        {
            var part = Owner.GetPart(group.Kind);
            group.Unselected.IsActive = string.IsNullOrEmpty(part);
            var path = TachiePaths.MapPart(part, directory, group.Kind, CharacterParameter);
            foreach (var tile in group.Tiles)
                tile.IsActive = IsSameFile(path, tile.FilePath);
        }
    });

    static bool IsSameFile(string? a, string b) => !string.IsNullOrEmpty(a) && string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    void SetPart(PartKind kind, string? path)
    {
        if (Owner == null || Owner.GetPart(kind) == path)
            return;
        EditorGuard.Edit(RaiseBeginEdit, () => Owner.SetPart(kind, path), RaiseEndEdit);
    }

    void OnTileMouseDown(object sender, MouseButtonEventArgs e) => ErrorGuard.Run("パーツを変更できませんでした。", () =>
    {
        if (sender is not FolderTile item || Owner == null)
            return;
        e.Handled = true;
        HidePreview();
        if (e.ChangedButton == MouseButton.Left)
        {
            if (!item.IsActive)
                SetPart(item.Kind, (item as FolderFavoriteTile)?.FilePath);
        }
        else if (e.ChangedButton == MouseButton.Right && item is FolderFavoriteTile tile)
        {
            var menu = new ContextMenu { PlacementTarget = favoriteView };
            if (tile.IsSelected && favoriteView.SelectedKeys.Count > 1)
            {
                var selected = favoriteView.SelectedKeys.Cast<string>().ToHashSet();
                menu.Items.Add(EditorGuard.CreateMenuItem($"選択した{selected.Count}件をお気に入りから外す", true, () => RemoveFavorites(selected)));
            }
            else
            {
                menu.Items.Add(EditorGuard.CreateMenuItem("未選択にする", tile.IsActive, () => SetPart(tile.Kind, null)));
                menu.Items.Add(EditorGuard.CreateMenuItem("お気に入りから外す", true, () => RemoveFavorites([(string)tile.SelectionKey])));
            }
            menu.IsOpen = true;
        }
    });

    void OnTileRemoving(IFavoriteTile tile)
    {
        if (tile.SelectionKey is string key)
            RemoveFavorites([key]);
    }

    void OpenGroupMenu(IFavoriteGroup group)
    {
        HidePreview();
        var keys = group.Items.Select(x => x.SelectionKey).OfType<string>().ToHashSet();
        new ContextMenu
        {
            PlacementTarget = favoriteView,
            Items = { EditorGuard.CreateMenuItem("この部位をすべて外す", true, () => RemoveFavorites(keys)) },
            IsOpen = true,
        };
    }

    void OnFavoriteTabChanged() => lastTab = favoriteView.CurrentTab;

    /// <summary>YMM4 の☆を外し、「取り消す」の付いた案内を出す。</summary>
    /// <param name="keys">外すファイルの <see cref="FolderFavoriteTile.SelectionKey"/>。</param>
    void RemoveFavorites(HashSet<string> keys)
    {
        var files = FavoriteGroup.FavoriteFiles;
        var original = files.ToArray();
        // 大文字と小文字の違いなどで、同じファイルが2つ登録されていることがある
        var removed = original.Where(x => GetKey(x) is { } key && keys.Contains(key)).ToArray();
        if (removed.Length == 0)
            return;
        foreach (var file in removed)
            files.Remove(file);
        notice.Show(keys.Count == 1 ? $"「{Path.GetFileNameWithoutExtension(removed[0])}」を外しました" : $"{removed.Select(GetKey).Distinct().Count()}件を外しました", () => FavoriteRestorer.Restore(files, original, removed, x => x));

        static string? GetKey(string path)
            => !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path) ? Path.GetFullPath(path).ToUpperInvariant() : null;
    }

    // ---------------- 画面の操作 ----------------

    void OnTabChecked(object sender, RoutedEventArgs e) => ErrorGuard.Run("タブを切り替えられませんでした。", () =>
    {
        lastTabIsFavorite = IsFavoriteTab;
        partsPanel.Visibility = IsFavoriteTab ? Visibility.Collapsed : Visibility.Visible;
        favoriteView.Visibility = IsFavoriteTab ? Visibility.Visible : Visibility.Collapsed;
        // 設定欄の「パーツ」タブは、すべての部位が収まる高さにする
        body.Height = !isWindow && IsFavoriteTab ? listHeight : double.NaN;
        heightThumb.Visibility = !isWindow && IsFavoriteTab ? Visibility.Visible : Visibility.Collapsed;
        notice.Visibility = favoriteView.Visibility;
        favoriteView.ClearSelection();
        notice.Hide();
        HidePreview();
        BuildGroups();
    });

    void OnWindowClick(object sender, RoutedEventArgs e) => ErrorGuard.Run("別ウィンドウを開けませんでした。", () => ItemEditorWindow<FolderPartsView>.Open(this));

    void OnHeightDragDelta(object sender, DragDeltaEventArgs e)
    {
        listHeight = Math.Max(MinListHeight, body.Height + e.VerticalChange);
        body.Height = listHeight;
    }

    void OnExtractClick(object sender, RoutedEventArgs e) => PartExtractionCommand.Execute(Window.GetWindow(this), EditorInfo, RaiseBeginEdit, RaiseEndEdit);

    // ---------------- ホバーのプレビュー ----------------

    void OnTileHovered(object? sender)
    {
        hoveredTile = sender as FolderTile;
        if (hoveredTile == null)
        {
            HidePreview();
            return;
        }
        previewTimer.Stop();
        previewTimer.Start();
    }

    void HidePreview()
    {
        previewTimer.Stop();
        previewCancellation?.Cancel();
        previewCancellation = null;
        previewPopup.IsOpen = false;
    }

    /// <summary>マウスを重ねた画像に替えた立ち絵の全体を出す。アイテムの設定は変えない。</summary>
    void ShowPreview() => ErrorGuard.RunAsync("パーツのプレビューを表示できませんでした。", async () =>
    {
        previewTimer.Stop();
        if (hoveredTile is not { } tile || Owner == null || CharacterParameter == null)
            return;
        previewCancellation?.Cancel();
        var cancellation = previewCancellation = new CancellationTokenSource();
        var image = await PsdPreviewService.Instance.RenderFolderAsync(GetPreviewParts(tile), PreviewSize, cancellation.Token);
        if (cancellation.IsCancellationRequested || !ReferenceEquals(hoveredTile, tile) || image == null)
            return;
        previewPopup.Show(this, image, tile.Name);
    });

    List<FolderPart> GetPreviewParts(FolderTile tile)
    {
        var item = Owner as ExItemParameter ?? EditorInfo?.Tachie?.ItemParameter as ExItemParameter;
        var directory = TachieDirectory;
        var result = new List<FolderPart>();
        foreach (var kind in TachiePaths.AllParts)
        {
            var path = kind != tile.Kind ? Map(TachieEditorHints.ResolvePart(kind, Owner!, item))
                : tile is FolderFavoriteTile favorite ? favorite.FilePath
                : Map(TachieEditorHints.ResolveUnselectedPart(kind, Owner!, item));
            result.Add(FolderPart.Create(kind, path, item));

            string? Map(string? part) => TachiePaths.MapPart(part, directory, kind, CharacterParameter!);
        }
        return result;
    }
}
