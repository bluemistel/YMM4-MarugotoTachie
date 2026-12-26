using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ExTachie.Editors;

/// <summary>
/// お気に入りタブの一覧。PSD とフォルダ形式の立ち絵で共通に使う。
/// まとまりをタブで切り替え、「すべて」では見出しを付けて縦に並べる。
/// <see cref="IFavoriteGroup"/> と <see cref="IFavoriteTile"/> のほかに、まとまりの Note・Toggles と、
/// マスの Thumbnail・ItemOpacity・Count・CountVisibility・Caption・IsActive を表示する。
/// </summary>
internal sealed partial class FavoriteListView : UserControl
{
    /// <summary>「すべて」のタブ。</summary>
    public const string AllTabKey = "all";
    const double ThreeRowsHeight = 198;
    const double ThreeRowsHeightWithLabel = 252;

    public static readonly DependencyProperty HeaderVisibilityProperty = DependencyProperty.Register(nameof(HeaderVisibility), typeof(Visibility), typeof(FavoriteListView), new PropertyMetadata(Visibility.Visible));
    public static readonly DependencyProperty TilesMaxHeightProperty = DependencyProperty.Register(nameof(TilesMaxHeight), typeof(double), typeof(FavoriteListView), new PropertyMetadata(ThreeRowsHeight));

    readonly HashSet<object> selectedKeys = [];
    IReadOnlyList<IFavoriteGroup> allGroups = [];
    // 表示しているまとまり
    IReadOnlyList<IFavoriteGroup> groups = [];
    // 一覧に入ったら選ぶタブ
    string? pendingTab;
    // Shift+クリックで選ぶ範囲の始まり
    IFavoriteTile? anchor;

    public Visibility HeaderVisibility { get => (Visibility)GetValue(HeaderVisibilityProperty); private set => SetValue(HeaderVisibilityProperty, value); }
    public double TilesMaxHeight { get => (double)GetValue(TilesMaxHeightProperty); private set => SetValue(TilesMaxHeightProperty, value); }

    /// <summary>選んでいるタブ（<see cref="IFavoriteGroup.Key"/>）。</summary>
    public string? CurrentTab { get; private set; }

    /// <summary>利用者がタブを切り替えたときに発火する。</summary>
    public event Action? TabChanged;

    /// <summary>マスが押されたときに発火する。sender はマスのデータ。Ctrl か Shift を押しながらの左クリックは選択に使うので、発火しない。</summary>
    public event MouseButtonEventHandler? TileMouseDown;

    /// <summary>マウスを重ねたマスが変わったときに発火する。引数はマスのデータで、離れたときは null。</summary>
    public event Action<object?>? TileHovered;

    /// <summary>マスの★が押されたときに発火する。</summary>
    public event Action<IFavoriteTile>? TileRemoving;

    /// <summary>マスの名前の入力が終わったときに発火する。</summary>
    public event Action<IFavoriteTile, string>? TileRenamed;

    /// <summary>マスの下の ON/OFF の項目が押されたときに発火する。</summary>
    public event Action<FavoriteToggle>? ToggleClicked;

    /// <summary>タブが右クリックされたときに発火する。</summary>
    public event Action<IFavoriteGroup>? GroupMenuOpening;

    public event Action? Scrolled;

    /// <summary>選択しているもの（<see cref="IFavoriteTile.SelectionKey"/>）。</summary>
    public IReadOnlyCollection<object> SelectedKeys => selectedKeys;

    public FavoriteListView() => InitializeComponent();

    /// <param name="initialTab">まだタブを選んでいないときに選ぶもの。</param>
    public void SetGroups(IReadOnlyList<IFavoriteGroup> value, string? initialTab)
    {
        allGroups = value;
        string[] keys = [.. value.Select(x => x.Key), .. value.Count > 0 ? [AllTabKey] : Array.Empty<string>()];
        if (keys.Length == 0 || keys.Contains(pendingTab))
        {
            CurrentTab = pendingTab;
            pendingTab = null;
        }
        CurrentTab ??= initialTab;
        if (!keys.Contains(CurrentTab))
            CurrentTab = keys.FirstOrDefault();
        tabs.Children.Clear();
        if (value.Count > 0)
            AddTab(AllTabKey, "すべて", null);
        foreach (var group in value)
            AddTab(group.Key, group.Title, group);
        tabPanel.Visibility = value.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowCurrentTab();
    }

    /// <summary>タブを選ぶ。まだなければ、一覧に入ったときに選ぶ。</summary>
    public void SelectTab(string key)
    {
        if (tabs.Children.OfType<RadioButton>().FirstOrDefault(x => (string)x.Tag == key) is { } tab)
            tab.IsChecked = true;
        else
            pendingTab = key;
    }

    void AddTab(string key, string title, IFavoriteGroup? group)
    {
        var tab = new RadioButton
        {
            Content = new TextBlock { Text = title },
            Tag = key,
            Padding = new Thickness(8, 2, 8, 2),
            Margin = new Thickness(0, 0, 2, 2),
            Focusable = false,
            IsChecked = key == CurrentTab,
            ToolTip = group?.ToolTip,
        };
        tab.SetResourceReference(StyleProperty, typeof(System.Windows.Controls.Primitives.ToggleButton));
        tab.Checked += (_, _) => ErrorGuard.Run("タブを切り替えられませんでした。", () =>
        {
            CurrentTab = key;
            Scrolled?.Invoke();
            ShowCurrentTab();
            favoritePanel.ScrollToTop();
            TabChanged?.Invoke();
        });
        if (group != null)
        {
            tab.PreviewMouseRightButtonDown += (_, e) => ErrorGuard.Run("お気に入りのメニューを開けませんでした。", () =>
            {
                e.Handled = true;
                ClearSelection();
                GroupMenuOpening?.Invoke(group);
            });
        }
        tabs.Children.Add(tab);
    }

    void ShowCurrentTab()
    {
        bool isAll = CurrentTab == AllTabKey;
        HeaderVisibility = isAll ? Visibility.Visible : Visibility.Collapsed;
        TilesMaxHeight = allGroups.Any(x => x.Items.Any(y => y.Label != null)) ? ThreeRowsHeightWithLabel : ThreeRowsHeight;
        ShowGroups(isAll ? allGroups : [.. allGroups.Where(x => x.Key == CurrentTab)]);
    }

    void ShowGroups(IReadOnlyList<IFavoriteGroup> value)
    {
        if (renameBox != null)
            EndRename(renameBox, true);
        ClearSelection();
        anchor = null;
        groups = value;
        // 登録したり外したりしたあとも、見ていた位置のままにする
        var offsets = FindTilePanels().Where(x => x.Panel.VerticalOffset > 0).ToDictionary(x => x.Group.Key, x => x.Panel.VerticalOffset);
        favoriteList.ItemsSource = value;
        if (!value.Any(x => offsets.ContainsKey(x.Key)))
            return;
        UpdateLayout();
        foreach (var (group, panel) in FindTilePanels())
        {
            if (offsets.TryGetValue(group.Key, out double offset))
                panel.ScrollToVerticalOffset(offset);
        }
    }

    IEnumerable<(IFavoriteGroup Group, ScrollViewer Panel)> FindTilePanels()
    {
        foreach (var item in favoriteList.Items)
        {
            if (favoriteList.ItemContainerGenerator.ContainerFromItem(item) is ContentPresenter presenter
                // 非表示の間などで、まだマスを作っていないことがある
                && VisualTreeHelper.GetChildrenCount(presenter) > 0
                && presenter.ContentTemplate?.FindName("tiles", presenter) is ScrollViewer panel)
                yield return ((IFavoriteGroup)item, panel);
        }
    }

    /// <summary>一覧の上に出す案内。空なら出さない。</summary>
    public string Message
    {
        get => favoriteMessage.Text;
        set
        {
            favoriteMessage.Text = value;
            favoriteMessage.Visibility = value.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    // ---------------- 複数選択 ----------------

    public void ClearSelection()
    {
        if (selectedKeys.Count == 0)
            return;
        selectedKeys.Clear();
        UpdateSelection();
    }

    void UpdateSelection()
    {
        foreach (var tile in groups.SelectMany(x => x.Items))
            tile.IsSelected = tile.SelectionKey is { } key && selectedKeys.Contains(key);
    }

    void Select(IFavoriteTile tile, ModifierKeys modifiers)
    {
        // Esc で解除できるように、フォーカスを移す
        Focus();
        if (tile.SelectionKey is not { } key)
            return;
        if (modifiers.HasFlag(ModifierKeys.Shift))
        {
            if (!modifiers.HasFlag(ModifierKeys.Control))
                selectedKeys.Clear();
            selectedKeys.UnionWith(GetRange(anchor ?? tile, tile));
            anchor ??= tile;
        }
        else
        {
            if (!selectedKeys.Remove(key))
                selectedKeys.Add(key);
            anchor = tile;
        }
        UpdateSelection();
    }

    /// <summary>並んでいる順で、2つのマスの間にあるもの。選択できないマスは含めない。</summary>
    IEnumerable<object> GetRange(IFavoriteTile from, IFavoriteTile to)
    {
        var tiles = groups.SelectMany(x => x.Items).ToList();
        int end = tiles.IndexOf(to), start = tiles.IndexOf(from);
        if (start < 0)
            start = end;
        return tiles.Skip(Math.Min(start, end)).Take(Math.Abs(end - start) + 1).Select(x => x.SelectionKey).OfType<object>();
    }

    void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || selectedKeys.Count == 0)
            return;
        e.Handled = true;
        ClearSelection();
    }

    /// <summary>フォーカスを移したときに、設定欄がこの一覧の先頭までスクロールしないようにする。</summary>
    void OnRequestBringIntoView(object sender, RequestBringIntoViewEventArgs e) => e.Handled |= ReferenceEquals(e.OriginalSource, this);

    // ---------------- マスの操作 ----------------

    void OnTileMouseDown(object sender, MouseButtonEventArgs e) => ErrorGuard.Run("お気に入りを操作できませんでした。", () =>
    {
        if (((FrameworkElement)sender).DataContext is not IFavoriteTile tile)
            return;
        // 名前の入力欄の中では、カーソルの移動などに使う
        if (e.OriginalSource is Visual source && FindAncestor<TextBox>(source, (DependencyObject)sender) != null)
            return;
        var modifiers = Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift);
        if (e.ChangedButton == MouseButton.Left && modifiers != ModifierKeys.None)
        {
            e.Handled = true;
            Scrolled?.Invoke();
            Select(tile, modifiers);
            return;
        }
        if (e.ChangedButton == MouseButton.Left && e.OriginalSource is Visual clicked
            && FindAncestor<Border>(clicked, (DependencyObject)sender, x => x.Tag is "Star") != null)
        {
            e.Handled = true;
            Scrolled?.Invoke();
            ClearSelection();
            TileRemoving?.Invoke(tile);
            return;
        }
        // 選択したマスの右クリックだけは、選択したものをまとめて扱う
        if (e.ChangedButton == MouseButton.Left || !tile.IsSelected)
            ClearSelection();
        if (e.ChangedButton == MouseButton.Left)
            anchor = tile;
        TileMouseDown?.Invoke(tile, e);
    });

    static T? FindAncestor<T>(DependencyObject? element, DependencyObject root, Func<T, bool>? predicate = null) where T : DependencyObject
    {
        for (; element != null && element != root; element = VisualTreeHelper.GetParent(element))
        {
            if (element is T target && predicate?.Invoke(target) != false)
                return target;
        }
        return null;
    }

    void OnTileMouseEnter(object sender, MouseEventArgs e) => TileHovered?.Invoke(((FrameworkElement)sender).DataContext);

    void OnTileMouseLeave(object sender, MouseEventArgs e) => TileHovered?.Invoke(null);

    void OnToggleMouseDown(object sender, MouseButtonEventArgs e) => ErrorGuard.Run("レイヤーの表示を切り替えられませんでした。", () =>
    {
        e.Handled = true;
        ClearSelection();
        if (((FrameworkElement)sender).DataContext is FavoriteToggle toggle)
            ToggleClicked?.Invoke(toggle);
    });

    // ---------------- 名前の入力 ----------------

    TextBox? renameBox;

    /// <summary>マスの名前を入力できるようにする。Enter か、ほかの場所をクリックすると決まり、Esc で取りやめる。</summary>
    public void BeginRename(IFavoriteTile tile)
        // メニューが閉じるときにフォーカスが戻るので、そのあとで始める
        => Dispatcher.BeginInvoke(DispatcherPriority.Background, () => tile.IsRenaming = groups.Any(x => x.Items.Contains(tile)));

    // マスやタブはフォーカスを受け取らないので、入力欄のフォーカスが外れない。クリックの処理が終わったところで決める
    protected override void OnPreviewMouseUp(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseUp(e);
        if (renameBox is { IsMouseOver: false, IsMouseCaptureWithin: false } box)
            EndRename(box, true);
    }

    void OnRenameVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not TextBox { IsVisible: true, DataContext: IFavoriteTile tile } box)
            return;
        renameBox = box;
        box.Text = tile.Label;
        box.Focus();
        box.SelectAll();
    }

    void OnRenameKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape))
            return;
        e.Handled = true;
        EndRename((TextBox)sender, e.Key == Key.Enter);
    }

    void OnRenameLostFocus(object sender, KeyboardFocusChangedEventArgs e) => EndRename((TextBox)sender, true);

    void EndRename(TextBox box, bool isAccepted) => ErrorGuard.Run("名前を変えられませんでした。", () =>
    {
        renameBox = null;
        if (box.DataContext is not IFavoriteTile { IsRenaming: true } tile)
            return;
        // 入力欄が消えるとフォーカスが外れて、もう一度呼ばれる
        tile.IsRenaming = false;
        var name = box.Text.Trim();
        if (isAccepted && name.Length > 0 && name != tile.Label)
        {
            // 保存すると一覧を作り直すので、いまの操作が終わってから知らせる
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () => ErrorGuard.Run("名前を変えられませんでした。", () => TileRenamed?.Invoke(tile, name)));
        }
    });

    // ---------------- スクロール ----------------

    /// <summary>まとまりの枠の中をスクロールする。端まで来ているか、枠の中に収まっていれば、一覧全体をスクロールする。</summary>
    void OnFavoriteMouseWheel(object sender, MouseWheelEventArgs e)
    {
        Scrolled?.Invoke();
        e.Handled = true;
        var tiles = (ScrollViewer)sender;
        bool canScroll = e.Delta < 0 ? tiles.VerticalOffset < tiles.ScrollableHeight : tiles.VerticalOffset > 0;
        var target = canScroll ? tiles : favoritePanel;
        target.ScrollToVerticalOffset(target.VerticalOffset - e.Delta);
    }
}
