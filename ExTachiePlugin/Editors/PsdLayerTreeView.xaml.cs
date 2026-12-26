using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ExTachie.Rendering.Psd;
using YukkuriMovieMaker.Commons;

namespace ExTachie.Editors;

internal enum PsdLayerTreeMode
{
    /// <summary>アイテムの設定欄に埋め込む。</summary>
    Panel,
    /// <summary>「別ウィンドウ」で開く。</summary>
    Window,
    /// <summary>レイヤーをドラッグして選ぶ。アイテムの設定は変えない。</summary>
    Picker,
}

/// <summary>PSD のレイヤーのツリー。</summary>
internal sealed partial class PsdLayerTreeView : UserControl, IItemEditorView<PsdLayerTreeView>
{
    const int ThumbnailSize = 56;
    const int PreviewSize = 360;
    const int InitialRowCount = 30;
    const double MinListHeight = 120;

    static double listHeight = 320;
    // 開いているフォルダは、PSD ごとに YMM4 の起動中だけ記憶する
    static readonly Dictionary<string, HashSet<string>> expandedFolders = [];
    static readonly ConditionalWeakTable<PsdDocument, ConcurrentDictionary<string, Task<BitmapSource?>>> thumbnails = [];

    readonly PsdLayerTreeMode mode;
    readonly ObservableCollection<PsdLayerRow> rows = [];
    readonly Dictionary<PsdNode, PsdLayerRow> rowCache = [];
    readonly DispatcherTimer previewTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    PsdDocument? document;
    HashSet<PsdNode> enabled = [];
    HashSet<PsdNode> flippedNodes = [];
    PsdLayerRow? hoveredRow;
    PsdFavoriteTile? hoveredTile;
    CancellationTokenSource? previewCancellation;
    int refreshVersion;

    public PsdLayerTreeView? Host { get; set; }

    public ExCharacterParameter? CharacterParameter { get; private set; }

    public ExPartsParameterBase? Owner { get; private set; }

    public event EventHandler? BeginEdit;
    public event EventHandler? EndEdit;

    public static string WindowTitle => "PSDのレイヤー";

    public static PsdLayerTreeView CreateForWindow() => new(PsdLayerTreeMode.Window);

    public void RaiseBeginEdit() => BeginEdit?.Invoke(this, EventArgs.Empty);
    public void RaiseEndEdit() => EndEdit?.Invoke(this, EventArgs.Empty);

    public PsdLayerTreeView() : this(PsdLayerTreeMode.Panel)
    {
    }

    public PsdLayerTreeView(PsdLayerTreeMode mode)
    {
        InitializeComponent();
        this.mode = mode;
        list.ItemsSource = rows;
        previewTimer.Tick += (_, _) => ShowPreview();
        IsVisibleChanged += (_, _) => HidePreview();
        MainWindowMonitor.Watch(PsdPreviewService.Instance.Shutdown);
        if (mode != PsdLayerTreeMode.Panel)
        {
            windowButton.Visibility = Visibility.Collapsed;
            heightThumb.Visibility = Visibility.Collapsed;
        }
        else
        {
            body.Height = listHeight;
        }
        if (mode == PsdLayerTreeMode.Picker)
        {
            tabRow.Visibility = Visibility.Collapsed;
            resetButton.Visibility = Visibility.Collapsed;
            animationButton.Visibility = Visibility.Collapsed;
            notice.Visibility = Visibility.Collapsed;
            layerTab.IsChecked = true;
            list.MouseLeave += OnListMouseMove;
            return;
        }
        (lastTabIsFavorite ? favoriteTab : layerTab).IsChecked = true;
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
            owner.PropertyChanged += OnSourcePropertyChanged;
        PsdSettings.Saved += OnSettingsSaved;
        TachieFormatState.Attach(owner, characterParameter);
        Refresh();
    }

    public void Detach()
    {
        if (CharacterParameter != null)
            CharacterParameter.PropertyChanged -= OnSourcePropertyChanged;
        if (Owner != null)
            Owner.PropertyChanged -= OnSourcePropertyChanged;
        PsdSettings.Saved -= OnSettingsSaved;
        CharacterParameter = null;
        Owner = null;
        refreshVersion++;
        HidePreview();
        favoriteView.ClearSelection();
        notice.Hide();
        SetDocument(null);
    }

    void OnSourcePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (ReferenceEquals(sender, CharacterParameter)
            || e.PropertyName is nameof(ExPartsParameterBase.PsdPreset) or nameof(ExPartsParameterBase.PsdLayers) or nameof(ExPartsParameterBase.EditorTachieSlot))
            Dispatcher.BeginInvoke(Refresh);
    }

    /// <summary>PSD の読み込みで画面が止まらないように、別スレッドで読んでから一覧を更新する。</summary>
    void Refresh() => ErrorGuard.RunAsync("PSD のレイヤーの一覧を表示できませんでした。", async () =>
    {
        int version = ++refreshVersion;
        var path = CharacterParameter?.GetPsdPath(TachieEditorHints.GetSlot(CharacterParameter, Owner));
        if (Owner == null || string.IsNullOrWhiteSpace(path))
        {
            SetDocument(null);
            ShowMessage(Owner == null ? "PSD の立ち絵を使うアイテムを選択してください" : "キャラクターの設定で PSD を指定してください");
            return;
        }

        PsdDocument? loaded = null;
        PsdSettings? loadedFavorites = null;
        try
        {
            (loaded, loadedFavorites) = await Task.Run(() => File.Exists(path) ? (PsdDocument.Load(path), LoadFavorites(path)) : (null, null));
        }
        catch (Exception ex)
        {
            // 対応していない形式・壊れたファイル・読み取れないファイル。下でまとめて案内する
            ErrorGuard.Log($"PSD のレイヤーを読み込めませんでした: {path}", ex);
        }
        if (version != refreshVersion || Owner == null)
            return;
        SetDocument(loaded);
        if (loaded == null)
        {
            ShowMessage("この PSD はレイヤーの一覧に対応していません");
            return;
        }
        SetFavorites(loadedFavorites);
        ShowMessage(null);
        UpdateRows();
    }, () => ShowMessage("レイヤーの一覧を表示できません。詳細は YMM4 のログに記録しました"));

    void ShowMessage(string? text)
    {
        message.Text = text;
        message.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
        content.Visibility = text == null ? Visibility.Visible : Visibility.Hidden;
        toolbar.IsEnabled = text == null;
        animationButton.IsEnabled = text == null;
    }

    void SetDocument(PsdDocument? value)
    {
        if (ReferenceEquals(document, value))
            return;
        document = value;
        rows.Clear();
        rowCache.Clear();
        selection.Clear();
        currentFolder = null;
        favoriteSettings = new();
        flippedNodes = value == null ? [] : [.. value.FlipPairs.Select(x => x.Flipped)];
        notice.Hide();
        BuildFavoriteGroups();
    }

    // ---------------- 表示状態 ----------------

    /// <summary>このアイテムの変更を重ねたときに、表示になるレイヤーとフォルダ。</summary>
    HashSet<PsdNode> Resolve(ImmutableList<PsdLayerOverride> overrides) => PsdLayerState.Resolve(document!, GetAppearance(overrides));

    PsdAppearance GetAppearance(ImmutableList<PsdLayerOverride> overrides)
    {
        var (appearance, _) = GetBase();
        return appearance with { Overrides = [.. appearance.Overrides, .. overrides] };
    }

    /// <summary>このアイテムの変更を重ねる前の見せ方（土台）。IsKnown が false なら推測したもので、実際の表示と違うことがある。</summary>
    (PsdAppearance Appearance, bool IsKnown) GetBase()
    {
        var path = document!.FilePath;
        // プリセットを選んでいない表情アイテムは、立ち絵アイテムと、重なっているほかの表情アイテムの表示に重なる
        if (Owner is ExFaceParameter face && string.IsNullOrWhiteSpace(face.PsdPreset))
        {
            if (TachieEditorHints.FindBase(face, path) is { } known)
                return (known with { Flip = PsdFlip.None }, true);
            var hint = TachieEditorHints.Find(CharacterParameter!);
            return (new PsdAppearance(PsdPresets.Find(path, hint?.PsdPreset ?? string.Empty), hint?.PsdLayers ?? [], PsdFlip.None), false);
        }
        return (new PsdAppearance(PsdPresets.Find(path, Owner!.PsdPreset), [], PsdFlip.None), true);
    }

    void Edit(IEnumerable<(PsdNode Node, bool IsVisible)> changes)
        // 土台と同じ状態に戻したものは記録しない。まだ描画していない表情アイテムは土台が分からないので、選んだものをすべて記録する
        => SetLayers(PsdLayerState.Change(Owner!.PsdLayers, changes, Resolve, !GetBase().IsKnown));

    void SetLayers(ImmutableList<PsdLayerOverride> layers)
    {
        if (Owner == null || layers.SequenceEqual(Owner.PsdLayers))
            return;
        EditorGuard.Edit(RaiseBeginEdit, () => Owner.PsdLayers = layers, RaiseEndEdit);
        // プロパティの変更通知による更新は遅れて行われる。ホイールを続けて回したときに古い状態から計算しないよう、すぐに更新する
        UpdateRows();
    }

    // ---------------- 行 ----------------

    HashSet<string> Expanded
    {
        get
        {
            if (!expandedFolders.TryGetValue(document!.FilePath, out var paths))
                expandedFolders[document.FilePath] = paths = GetInitialExpanded();
            return paths;
        }
    }

    /// <summary>最初は表示中のフォルダを、一覧が長くなりすぎない範囲で上の階層から開く。</summary>
    HashSet<string> GetInitialExpanded()
    {
        var result = new HashSet<string>();
        int count = document!.Root.Children.Count;
        var queue = new Queue<PsdNode>(document.Root.Children);
        while (queue.TryDequeue(out var node))
        {
            if (!node.IsFolder || !enabled.Contains(node) || flippedNodes.Contains(node) || count + node.Children.Count > InitialRowCount)
                continue;
            result.Add(node.Path);
            count += node.Children.Count;
            foreach (var child in node.Children)
                queue.Enqueue(child);
        }
        return result;
    }

    void UpdateRows()
    {
        if (document == null || Owner == null)
            return;
        enabled = Resolve(Owner.PsdLayers);
        resetButton.IsEnabled = Owner.PsdLayers.Count > 0;

        var changed = Owner.PsdLayers.Count == 0 ? [] : PsdLayerState.GetChangedPaths(document, Owner.PsdLayers, Resolve([]), enabled);
        var search = ToSearchKey(searchBox.Text.Trim());
        var target = new List<PsdLayerRow>();
        AddRows(document.Root, 0, true);
        ReplaceRows(target);
        UpdateFavorites();
        StateChanged?.Invoke();

        bool AddRows(PsdNode folder, int depth, bool isVisible)
        {
            bool hasMatch = false;
            foreach (var node in folder.Children)
            {
                // 反転用のレイヤーは「PSDの反転」で自動的に使われるので出さない
                if (flippedNodes.Contains(node))
                    continue;
                bool isNodeVisible = isVisible && enabled.Contains(node);
                int index = target.Count;
                bool isMatch = search.Length > 0 && ToSearchKey(node.Notation.DisplayName).Contains(search, StringComparison.Ordinal);
                bool isExpanded = node.IsFolder && Expanded.Contains(node.Path);
                if (search.Length > 0)
                {
                    // 検索中は、見つかったものとその上の階層だけを出す
                    isExpanded = node.IsFolder && AddRows(node, depth + 1, isNodeVisible);
                    if (!isMatch && !isExpanded)
                        continue;
                    hasMatch = true;
                }
                else if (isExpanded)
                {
                    AddRows(node, depth + 1, isNodeVisible);
                }
                var row = GetRow(node, depth);
                row.Update(enabled.Contains(node), isVisible, changed.Contains(node.Path), registeredNodes.Contains(node), folderTabNodes.Contains(node), mode != PsdLayerTreeMode.Picker && favoriteSettings != null, selection.Contains(node), isExpanded, GetThumbnailLayers(node));
                target.Insert(index, row);
            }
            return hasMatch;
        }
    }

    /// <summary>
    /// 全角・半角、大文字・小文字、ひらがな・カタカナの違いをなくす。
    /// 日本語のカルチャの比較は長音を直前の母音と同じとみなし、「あ」で「レイヤー」が見つかるので使わない。
    /// </summary>
    static string ToSearchKey(string text)
        => string.Concat(text.Normalize(NormalizationForm.FormKC).ToLowerInvariant().Select(c => c is >= 'ァ' and <= 'ヶ' ? (char)(c - 0x60) : c));

    PsdLayerRow GetRow(PsdNode node, int depth)
    {
        if (!rowCache.TryGetValue(node, out var row))
            rowCache[node] = row = new PsdLayerRow(node, depth, LoadThumbnail);
        return row;
    }

    /// <summary>スクロール位置が変わらないように、変わった行だけを出し入れする。</summary>
    void ReplaceRows(List<PsdLayerRow> target)
    {
        int start = 0;
        while (start < rows.Count && start < target.Count && ReferenceEquals(rows[start], target[start]))
            start++;
        int end = 0;
        while (end < rows.Count - start && end < target.Count - start && ReferenceEquals(rows[^(end + 1)], target[^(end + 1)]))
            end++;
        for (int i = rows.Count - end - 1; i >= start; i--)
            rows.RemoveAt(i);
        for (int i = start; i < target.Count - end; i++)
            rows.Insert(i, target[i]);
    }

    HashSet<string> GetThumbnailLayers(PsdNode node)
    {
        if (!node.IsFolder)
            return [node.Id];
        var layers = new HashSet<string>();
        PsdLayerState.AddVisibleLayers(node, enabled.Contains, layers);
        return layers;
    }

    Task<BitmapSource?>? LoadThumbnail(HashSet<string> layers)
    {
        if (document is not { } source || layers.Count == 0)
            return null;
        return thumbnails.GetOrCreateValue(source).GetOrAdd(string.Join(',', layers.Order()), _ => PsdPreviewService.Instance.RenderAsync(source, layers, ThumbnailSize, true));
    }

    // ---------------- 操作 ----------------

    static PsdLayerRow? GetRow(object? sender) => (sender as FrameworkElement)?.DataContext as PsdLayerRow;

    void OnRowMouseDown(object sender, MouseButtonEventArgs e) => ErrorGuard.Run("レイヤーを操作できませんでした。", () =>
    {
        if (GetRow(sender) is not { } row || Owner == null)
            return;
        e.Handled = true;
        previewTimer.Stop();
        if (mode == PsdLayerTreeMode.Picker)
        {
            OnPickerMouseDown(row, sender, e);
            return;
        }
        switch (e.ChangedButton)
        {
            case MouseButton.Left when Keyboard.Modifiers.HasFlag(ModifierKeys.Control):
                ToggleSelected(row.Node);
                break;
            case MouseButton.Left:
                ClearSelection();
                var part = FindTag(e.OriginalSource as DependencyObject, (DependencyObject)sender);
                if (part == "Star")
                    ToggleFavorite(row.Node);
                else if (row.Node.IsFolder && part != "Marker")
                    ToggleExpanded(row);
                else
                    ToggleVisible(row);
                break;
            case MouseButton.Middle:
                ShowOnly(row.Node);
                break;
            case MouseButton.Right:
                OpenMenu(row);
                break;
        }
    });

    static string? FindTag(DependencyObject? element, DependencyObject root)
    {
        for (; element != null && element != root; element = VisualTreeHelper.GetParent(element))
        {
            if (element is FrameworkElement { Tag: string tag })
                return tag;
        }
        return null;
    }

    void ToggleExpanded(PsdLayerRow row)
    {
        if (searchBox.Text.Trim().Length > 0)
            return;
        if (!Expanded.Remove(row.Node.Path))
            Expanded.Add(row.Node.Path);
        UpdateRows();
    }

    void ToggleVisible(PsdLayerRow row)
    {
        if (row.Node.Notation.IsForced)
            return;
        Edit([(row.Node, row.Node.Notation.IsRadio || !row.IsChecked)]);
    }

    IEnumerable<PsdNode> GetSiblings(PsdNode node)
        => node.Parent!.Children.Where(x => !flippedNodes.Contains(x) && !x.Notation.IsForced);

    /// <summary>同じフォルダの中で、それだけを表示する。</summary>
    void ShowOnly(PsdNode node)
    {
        if (node.Notation.IsForced)
            return;
        Edit(GetSiblings(node).Where(x => x != node && enabled.Contains(x)).Select(x => (x, false)).Append((node, true)));
    }

    void OnListMouseWheel(object sender, MouseWheelEventArgs e) => ErrorGuard.RunOnce("ホイールでレイヤーを切り替えられませんでした。", () =>
    {
        bool isShift = mode != PsdLayerTreeMode.Picker && ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0 || e.RightButton == MouseButtonState.Pressed);
        if (!isShift || hoveredRow == null || Owner == null)
        {
            HidePreview();
            return;
        }
        e.Handled = true;
        ShiftVisible(hoveredRow.Node, e.Delta < 0 ? 1 : -1);
    });

    /// <summary>同じフォルダの中で、表示を上下に1つ送る。端まで来たら止まる。</summary>
    void ShiftVisible(PsdNode node, int direction)
    {
        if (node.Notation.IsForced)
            return;
        var siblings = GetSiblings(node).Where(x => x.Notation.IsRadio == node.Notation.IsRadio).ToList();
        var shown = siblings.Select((x, i) => (Node: x, Index: i)).Where(x => enabled.Contains(x.Node)).Select(x => x.Index).ToHashSet();
        if (shown.Count == 0 || shown.Contains(direction > 0 ? siblings.Count - 1 : 0))
            return;
        Edit(siblings
            .Select((x, i) => (Node: x, IsVisible: shown.Contains(i - direction), WasVisible: shown.Contains(i)))
            .Where(x => x.IsVisible != x.WasVisible)
            .OrderBy(x => x.IsVisible)
            .Select(x => (x.Node, x.IsVisible)));
    }

    void OpenMenu(PsdLayerRow row)
    {
        HidePreview();
        var paths = row.Node.Descendants().Prepend(row.Node).Select(x => x.Path).ToHashSet();
        var menu = new ContextMenu { PlacementTarget = list };
        foreach (var item in CreateFavoriteMenuItems(row.Node))
            menu.Items.Add(item);
        menu.Items.Add(new Separator());
        menu.Items.Add(EditorGuard.CreateMenuItem("同じフォルダでこれだけを表示", !row.Node.Notation.IsForced, () => ShowOnly(row.Node)));
        menu.Items.Add(EditorGuard.CreateMenuItem(row.Node.IsFolder ? "フォルダの中の変更を取り消す" : "変更を取り消す",
            Owner!.PsdLayers.Any(x => paths.Contains(x.Path)),
            () => SetLayers(Owner?.PsdLayers.RemoveAll(x => paths.Contains(x.Path)) ?? [])));
        menu.IsOpen = true;
    }

    void OnResetAllClick(object sender, RoutedEventArgs e) => ErrorGuard.Run("変更を取り消せませんでした。", () => SetLayers([]));

    void OnSearchTextChanged(object sender, TextChangedEventArgs e) => ErrorGuard.RunOnce("レイヤーを検索できませんでした。", () =>
    {
        searchHint.Visibility = searchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateRows();
    });

    void OnWindowClick(object sender, RoutedEventArgs e) => ErrorGuard.Run("別ウィンドウを開けませんでした。", () => ItemEditorWindow<PsdLayerTreeView>.Open(this));

    void OnAnimationClick(object sender, RoutedEventArgs e) => ErrorGuard.Run("「目パチ・口パクの設定」を開けませんでした。", () => PsdAnimationWindow.Open(this));

    void OnHeightDragDelta(object sender, DragDeltaEventArgs e)
    {
        listHeight = Math.Max(MinListHeight, body.Height + e.VerticalChange);
        body.Height = listHeight;
    }

    // ---------------- ホバーのプレビュー ----------------

    void OnRowMouseEnter(object sender, MouseEventArgs e)
    {
        hoveredRow = GetRow(sender);
        previewTimer.Stop();
        previewTimer.Start();
    }

    void OnListMouseLeave(object sender, MouseEventArgs e)
    {
        hoveredRow = null;
        HidePreview();
    }

    void HidePreview()
    {
        previewTimer.Stop();
        previewCancellation?.Cancel();
        previewCancellation = null;
        previewPopup.IsOpen = false;
    }

    /// <summary>マウスを重ねたレイヤーを表示した立ち絵の全体を出す。アイテムの設定は変えない。</summary>
    void ShowPreview() => ErrorGuard.RunAsync("PSD のプレビューを表示できませんでした。", async () =>
    {
        previewTimer.Stop();
        object? target = IsFavoriteTab ? hoveredTile : hoveredRow;
        if (target == null || document == null)
            return;
        previewCancellation?.Cancel();
        var cancellation = previewCancellation = new CancellationTokenSource();

        var state = new HashSet<PsdNode>(enabled);
        string name;
        PsdNode? node;
        if (target is PsdFavoriteTile tile)
        {
            foreach (var (changed, isVisible) in GetFavoriteChanges(tile, true))
            {
                if (isVisible)
                    PsdLayerState.Show(changed, state);
                else
                    state.Remove(changed);
            }
            (name, node) = (tile.Name, tile.Nodes[0].Parent);
        }
        else
        {
            var row = (PsdLayerRow)target;
            (name, node) = (row.Name, row.Node);
        }
        for (; node?.Parent != null; node = node.Parent)
            PsdLayerState.Show(node, state);
        var flip = (Owner as ExItemParameter)?.PsdFlip ?? PsdFlip.None;
        var layers = PsdLayerState.GetVisibleLayers(document, state);
        PsdLayerState.ApplyFlip(document, layers, state, flip);
        var image = await PsdPreviewService.Instance.RenderAsync(document, layers, PreviewSize, false, flip, cancellation.Token);
        if (cancellation.IsCancellationRequested || !ReferenceEquals(IsFavoriteTab ? hoveredTile : hoveredRow, target) || image == null)
            return;

        previewPopup.Show(this, image, name);
    });
}
