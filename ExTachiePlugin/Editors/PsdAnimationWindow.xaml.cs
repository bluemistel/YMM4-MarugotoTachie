using System.Collections.Immutable;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ExTachie.Rendering.Psd;
using YukkuriMovieMaker.Plugin.Voice;

namespace ExTachie.Editors;

/// <summary>PSD の目パチ・口パクを設定するウィンドウ。「保存」を押すまでファイルは変わらない。</summary>
internal sealed partial class PsdAnimationWindow : Window
{
    const int ThumbnailSize = 56;
    const int PreviewSize = 560;
    static readonly PsdFrameSlotKind[] volumeSlots = [PsdFrameSlotKind.Open, PsdFrameSlotKind.Middle, PsdFrameSlotKind.Closed];
    static readonly PsdFrameSlotKind[] vowelSlots = [PsdFrameSlotKind.Open, PsdFrameSlotKind.VowelA, PsdFrameSlotKind.VowelI, PsdFrameSlotKind.VowelU, PsdFrameSlotKind.VowelE, PsdFrameSlotKind.VowelO, PsdFrameSlotKind.Closed];
    static readonly Brush areaBrush = new SolidColorBrush(Color.FromArgb(0x80, 0x80, 0x80, 0x80));
    static readonly Brush dropBrush = Brushes.DodgerBlue;

    static PsdAnimationWindow? current;

    readonly string psdPath;
    readonly ExPartsParameterBase owner;
    readonly PsdLayerTreeView tree;
    readonly DispatcherTimer playTimer = new();
    readonly DispatcherTimer previewDelay = new() { Interval = TimeSpan.FromMilliseconds(120) };

    ImmutableList<PsdAnimationSet> sets;
    ImmutableList<PsdAnimationSet> savedSets;
    /// <summary>編集している組の、sets の中での位置。なければ -1。</summary>
    int selected = -1;
    /// <summary>プレビューに使う「開き」。クリックで選ぶ。</summary>
    string? previewOpen;
    bool isUpdating;

    List<(BitmapSource Image, string Caption, int Milliseconds)> frames = [];
    int frameIndex;
    CancellationTokenSource? previewCancellation;
    PsdFrameTile? pressedTile;
    Point pressedPosition;

    PsdAnimationWindow(string psdPath, PsdLayerTreeView host, ImmutableList<PsdAnimationSet> animations)
    {
        this.psdPath = psdPath;
        owner = host.Owner!;
        sets = savedSets = animations;
        InitializeComponent();
        // 派生クラスには暗黙のスタイルが当たらないので、YMM4 のテーマの Window スタイルを明示的に使う
        if (Application.Current?.TryFindResource(typeof(Window)) is Style style)
            Style = style;
        Title = $"目パチ・口パクの設定 - {Path.GetFileName(psdPath)}";

        tree = new PsdLayerTreeView(PsdLayerTreeMode.Picker) { PickerMenu = CreatePickerMenu };
        treePanel.Children.Add(tree);
        tree.StateChanged += UpdateSlots;
        tree.Attach(host.CharacterParameter, owner);

        playTimer.Tick += (_, _) => ErrorGuard.RunQuiet("目パチ・口パクのプレビューを再生できませんでした。", ShowNextFrame);
        previewDelay.Tick += (_, _) => RenderPreview();
        volumeMode.IsChecked = true;
        eyeTab.IsChecked = true;
    }

    PsdAnimationKind Kind => mouthTab.IsChecked == true ? PsdAnimationKind.Mouth : PsdAnimationKind.Eye;

    bool UsesVowels => Kind == PsdAnimationKind.Mouth && vowelMode.IsChecked == true;

    PsdAnimationSet? Current => selected >= 0 ? sets[selected] : null;

    public static void Open(PsdLayerTreeView host)
    {
        if (host.Document is not { } document || host.Owner == null)
            return;
        if (current != null)
        {
            if (current.psdPath == document.FilePath)
            {
                current.Activate();
                return;
            }
            current.Close();
            // 保存の確認でキャンセルされた
            if (current != null)
                return;
        }
        try
        {
            current = new PsdAnimationWindow(document.FilePath, host, PsdSettings.Load(document.FilePath).Animations) { Owner = GetWindow(host) };
            current.Show();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            ErrorGuard.Log("目パチ・口パクの設定を読み取れませんでした。", ex);
            MessageBox.Show($"目パチ・口パクの設定を読み取れません。\n{PsdSettings.GetFilePath(document.FilePath)}\n{ex.Message}", ErrorGuard.Caption);
        }
        catch
        {
            // 表示できなかったウィンドウを残すと、次に開けなくなる
            current?.tree.Detach();
            current = null;
            throw;
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel)
            return;
        if (!ReferenceEquals(sets, savedSets))
        {
            var answer = MessageBox.Show(this, "変更を保存しますか？", Title, MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            e.Cancel = answer == MessageBoxResult.Cancel || (answer == MessageBoxResult.Yes && !Save());
        }
        // 確認のダイアログを出したあとに閉じると、ほかのアプリのウィンドウが前面に来ることがあるので、先に YMM4 をアクティブにする
        if (!e.Cancel)
            Owner?.Activate();
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        if (ReferenceEquals(current, this))
            current = null;
        ErrorGuard.RunQuiet("「目パチ・口パクの設定」の後片付けに失敗しました。", () =>
        {
            playTimer.Stop();
            previewDelay.Stop();
            previewCancellation?.Cancel();
            tree.Detach();
        });
    }

    // ---------------- 保存 ----------------

    void OnSaveClick(object sender, RoutedEventArgs e) => Save();

    bool Save()
    {
        // 何も入れていない組は残さない
        var target = sets.RemoveAll(IsEmpty);
        try
        {
            PsdSettings.Update(psdPath, x => x with { Animations = target });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            ErrorGuard.Log("目パチ・口パクの設定を保存できませんでした。", ex);
            MessageBox.Show(this, $"目パチ・口パクの設定を保存できませんでした。\n{ex.Message}", ErrorGuard.Caption);
            return false;
        }
        catch (Exception ex) when (!ErrorGuard.IsFatal(ex))
        {
            ErrorGuard.Report("目パチ・口パクの設定を保存できませんでした。", ex);
            return false;
        }
        var editing = Current;
        sets = savedSets = target;
        ErrorGuard.RunQuiet("保存した目パチ・口パクの設定を画面に反映できませんでした。", () =>
        {
            selected = editing == null ? -1 : sets.IndexOf(editing);
            UpdateSetList();
            owner.RequestRedraw();
        });
        return true;
    }

    static bool IsEmpty(PsdAnimationSet set) => set.Opens.IsEmpty && set.Middles.IsEmpty && set.Closed == null && set.Vowels == new PsdVowels();

    // ---------------- 組の一覧 ----------------

    void OnKindChecked(object sender, RoutedEventArgs e) => ErrorGuard.Run("目パチと口パクを切り替えられませんでした。", () =>
    {
        bool isEye = Kind == PsdAnimationKind.Eye;
        guessHint.Text = $"「{(isEye ? "目" : "口")}」のフォルダをここにドロップすると、中身の名前から枠に振り分ける";
        mouthModeRow.Visibility = isEye ? Visibility.Collapsed : Visibility.Visible;
        blinkRow.Visibility = isEye ? Visibility.Visible : Visibility.Collapsed;
        selected = sets.FindIndex(x => x.Kind == Kind);
        SelectMouthMode();
        UpdateSetList();
    });

    void SelectMouthMode()
    {
        if (Current is { Kind: PsdAnimationKind.Mouth } set)
            (set.Vowels != new PsdVowels() ? vowelMode : volumeMode).IsChecked = true;
    }

    void UpdateSetList()
    {
        isUpdating = true;
        try
        {
            setList.Items.Clear();
            for (int i = 0; i < sets.Count; i++)
            {
                if (sets[i].Kind == Kind)
                    setList.Items.Add(new ListBoxItem { Content = GetName(sets[i]), Tag = i, IsSelected = i == selected });
            }
        }
        finally
        {
            isUpdating = false;
        }
        UpdateSlots();
    }

    static string GetName(PsdAnimationSet set)
        => set.Opens.IsEmpty ? "（「開き」がない組）" : string.Join("、", set.Opens.Select(PsdFavoriteGroup.GetName));

    void OnSetSelectionChanged(object sender, SelectionChangedEventArgs e) => ErrorGuard.Run("組を選べませんでした。", () =>
    {
        if (isUpdating || setList.SelectedItem is not ListBoxItem { Tag: int index })
            return;
        selected = index;
        previewOpen = null;
        SelectMouthMode();
        UpdateSlots();
    });

    void OnAddClick(object sender, RoutedEventArgs e) => ErrorGuard.Run("組を追加できませんでした。", () => AddSet(new PsdAnimationSet { Kind = Kind }));

    void AddSet(PsdAnimationSet set)
    {
        sets = sets.Add(set);
        previewOpen = null;
        var tab = set.Kind == PsdAnimationKind.Eye ? eyeTab : mouthTab;
        if (tab.IsChecked != true)
            tab.IsChecked = true;
        selected = sets.Count - 1;
        SelectMouthMode();
        UpdateSetList();
    }

    void OnRemoveClick(object sender, RoutedEventArgs e) => ErrorGuard.Run("組を削除できませんでした。", () =>
    {
        if (selected < 0)
            return;
        sets = sets.RemoveAt(selected);
        selected = sets.FindIndex(x => x.Kind == Kind);
        previewOpen = null;
        UpdateSetList();
    });

    void Edit(Func<PsdAnimationSet, PsdAnimationSet> change)
    {
        // 組を作らずに枠へ入れたときは、新しい組にする
        if (selected < 0)
        {
            sets = sets.Add(new PsdAnimationSet { Kind = Kind });
            selected = sets.Count - 1;
        }
        var updated = change(sets[selected]);
        if (ReferenceEquals(updated, sets[selected]))
            return;
        sets = sets.SetItem(selected, updated);
        UpdateSetList();
    }

    // ---------------- 枠 ----------------

    void OnMouthModeChecked(object sender, RoutedEventArgs e) => ErrorGuard.Run("口パクの種類を切り替えられませんでした。", () => UpdateSlots());

    void UpdateSlots() => ErrorGuard.RunQuiet("目パチ・口パクの枠を更新できませんでした。", () =>
    {
        // 初期化の途中で呼ばれたとき
        if (tree?.Document is not { } document)
            return;
        var set = Current ?? new PsdAnimationSet { Kind = Kind };
        var contents = tree.GetFrameContents();
        slotList.ItemsSource = (UsesVowels ? vowelSlots : volumeSlots)
            .Select(kind => new PsdFrameSlot(kind, [.. PsdFrameSlot.GetPaths(set, kind).Select(path => CreateTile(kind, path))]))
            .ToList();
        removeButton.IsEnabled = selected >= 0;
        saveButton.IsEnabled = !ReferenceEquals(sets, savedSets);
        status.Text = GetStatus(document, set);

        isUpdating = true;
        try
        {
            if (ParseSeconds(blinkStartBox.Text) != set.BlinkStart)
                blinkStartBox.Text = set.BlinkStart.ToString(CultureInfo.CurrentCulture);
            if (ParseSeconds(blinkIntervalBox.Text) != set.BlinkInterval)
                blinkIntervalBox.Text = set.BlinkInterval.ToString(CultureInfo.CurrentCulture);
        }
        finally
        {
            isUpdating = false;
        }

        previewDelay.Stop();
        previewDelay.Start();

        PsdFrameTile CreateTile(PsdFrameSlotKind kind, string path)
        {
            var node = document.FindByPath(path);
            var tile = new PsdFrameTile(kind, path, node, layers => layers.Count == 0 ? null : PsdPreviewService.Instance.RenderAsync(document, layers, ThumbnailSize, true));
            tile.Update(node == null ? [] : GetLayers(node, contents));
            return tile;
        }
    }, () => status.Text = "枠を表示できません。詳細は YMM4 のログに記録しました");

    static HashSet<string> GetLayers(PsdNode node, HashSet<PsdNode> contents)
    {
        if (!node.IsFolder)
            return [node.Id];
        var layers = new HashSet<string>();
        PsdLayerState.AddVisibleLayers(node, contents.Contains, layers);
        return layers;
    }

    /// <summary>足りない枠の案内。</summary>
    string GetStatus(PsdDocument document, PsdAnimationSet set)
    {
        if (selected < 0)
            return string.Empty;
        var frameSet = new PsdFrameSet(document, set);
        if (frameSet.Opens.Count == 0)
            return "「開き」に、ふだん表示するレイヤーかフォルダを入れてください";
        if (!frameSet.HasFrames && !frameSet.HasVowels)
            return set.Kind == PsdAnimationKind.Eye || !UsesVowels ? "「閉じ」にレイヤーかフォルダを入れてください" : "「あ」～「お」にレイヤーかフォルダを入れてください";
        if (set.Kind == PsdAnimationKind.Mouth && frameSet.Closed == null)
            return "「閉じ」がないので、話していないときも「開き」のままになります";
        if (!frameSet.Opens.Any(x => PsdLayerState.IsVisible(x, tree.EnabledNodes)))
            return "いまのアイテムでは「開き」を表示していないので、この組は動きません";
        return string.Empty;
    }

    void OnBlinkTextChanged(object sender, TextChangedEventArgs e) => ErrorGuard.RunOnce("まばたきの時間を変更できませんでした。", () =>
    {
        if (isUpdating || Current == null)
            return;
        double start = ParseSeconds(blinkStartBox.Text), interval = ParseSeconds(blinkIntervalBox.Text);
        Edit(x => x.BlinkStart == start && x.BlinkInterval == interval ? x : x with { BlinkStart = start, BlinkInterval = interval });
    });

    /// <summary>読み取れない文字や負の数は、設定していないものとして扱う。</summary>
    static double ParseSeconds(string text)
        => double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out double value) && double.IsFinite(value) ? Math.Max(0, value) : 0;

    // ---------------- 枠に入れる ----------------

    IEnumerable<MenuItem> CreatePickerMenu(PsdNode node)
    {
        if (node.IsFolder)
            yield return EditorGuard.CreateMenuItem("中身を枠に振り分ける", true, () => AddGuess(node));
        foreach (var kind in UsesVowels ? vowelSlots : volumeSlots)
            yield return EditorGuard.CreateMenuItem($"「{PsdFrameSlot.GetTitle(kind)}」に入れる", !node.Notation.IsForced, () => Edit(x => PsdFrameSlot.Add(x, kind, node.Path)));
    }

    void AddGuess(PsdNode node)
    {
        var set = node.IsFolder
            ? PsdFrameGuess.Create(node, Kind, tree.EnabledNodes, tree.IsFlipped)
            : new PsdAnimationSet { Kind = Kind, Opens = [node.Path] };
        if (set == null)
            status.Text = "このフォルダには、コマにできるレイヤーがありません";
        else
            AddSet(set);
    }

    void OnDropAreaDragEnter(object sender, DragEventArgs e) => ((Border)sender).BorderBrush = dropBrush;

    void OnDropAreaDragLeave(object sender, DragEventArgs e) => ((Border)sender).BorderBrush = areaBrush;

    void OnGuessDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(typeof(PsdNode)) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    void OnGuessDrop(object sender, DragEventArgs e) => ErrorGuard.Run("中身を枠に振り分けられませんでした。", () =>
    {
        OnDropAreaDragLeave(sender, e);
        e.Handled = true;
        if (e.Data.GetData(typeof(PsdNode)) is PsdNode node)
            AddGuess(node);
    });

    void OnSlotDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(typeof(PsdNode)) ? DragDropEffects.Copy : e.Data.GetDataPresent(typeof(PsdFrameTile)) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    void OnSlotDrop(object sender, DragEventArgs e) => ErrorGuard.Run("枠に入れられませんでした。", () =>
    {
        OnDropAreaDragLeave(sender, e);
        e.Handled = true;
        if (((FrameworkElement)sender).DataContext is not PsdFrameSlot slot)
            return;
        // コマの上に落としたときは、その手前に入れる
        var before = ((e.OriginalSource as FrameworkElement)?.DataContext as PsdFrameTile)?.Path;
        if (e.Data.GetData(typeof(PsdNode)) is PsdNode node)
            Edit(x => PsdFrameSlot.Add(x, slot.Kind, node.Path, before == node.Path ? null : before));
        else if (e.Data.GetData(typeof(PsdFrameTile)) is PsdFrameTile tile)
            Edit(x => PsdFrameSlot.Add(x, slot.Kind, tile.Path, before, tile.Slot));
    });

    static PsdFrameTile? GetTile(object sender) => (sender as FrameworkElement)?.DataContext as PsdFrameTile;

    void OnTileMouseDown(object sender, MouseButtonEventArgs e)
    {
        pressedTile = GetTile(sender);
        pressedPosition = e.GetPosition(this);
    }

    /// <summary>素早く動かすとコマの外に出てからイベントが届くので、ウィンドウ全体で受け取る。</summary>
    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        base.OnPreviewMouseMove(e);
        ErrorGuard.RunOnce("枠のコマをドラッグできませんでした。", () => DragTile(e));
    }

    void DragTile(MouseEventArgs e)
    {
        if (pressedTile is not { } tile || e.LeftButton != MouseButtonState.Pressed)
        {
            pressedTile = null;
            return;
        }
        var moved = e.GetPosition(this) - pressedPosition;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;
        pressedTile = null;
        DragDrop.DoDragDrop(slotList, new DataObject(typeof(PsdFrameTile), tile), DragDropEffects.Move);
    }

    /// <summary>「開き」のコマをクリックすると、それを使ってプレビューする。</summary>
    void OnTileMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (pressedTile is { Slot: PsdFrameSlotKind.Open, Node: not null } tile)
        {
            previewOpen = tile.Path;
            RenderPreview();
        }
        pressedTile = null;
    }

    void OnTileRemoveClick(object sender, RoutedEventArgs e) => ErrorGuard.Run("枠から外せませんでした。", () =>
    {
        if (GetTile(sender) is { } tile)
            Edit(x => PsdFrameSlot.Remove(x, tile.Slot, tile.Path));
    });

    // ---------------- プレビュー ----------------

    void OnWholeClick(object sender, RoutedEventArgs e) => RenderPreview();

    void OnPlayClick(object sender, RoutedEventArgs e) => ErrorGuard.Run("プレビューの再生を切り替えられませんでした。", () =>
    {
        playButton.Content = playButton.IsChecked == true ? "一時停止" : "再生";
        if (playButton.IsChecked == true)
            ShowNextFrame();
        else
            playTimer.Stop();
    });

    /// <summary>コマごとに立ち絵の画像を作る。アイテムの設定は変えない。</summary>
    void RenderPreview() => ErrorGuard.RunAsync("目パチ・口パクのプレビューを作れませんでした。", async () =>
    {
        previewDelay.Stop();
        previewCancellation?.Cancel();
        var cancellation = previewCancellation = new CancellationTokenSource();
        var document = tree.Document;
        var frameSet = document == null || Current == null ? null : new PsdFrameSet(document, Current);
        var open = frameSet?.Opens.FirstOrDefault(x => x.Path == previewOpen)
            ?? frameSet?.Opens.FirstOrDefault(x => PsdLayerState.IsVisible(x, tree.EnabledNodes))
            ?? frameSet?.Opens.FirstOrDefault();
        if (document == null || frameSet == null || open == null)
        {
            playTimer.Stop();
            frames = [];
            previewImage.Source = null;
            previewCaption.Text = string.Empty;
            return;
        }

        var sequence = GetSequence(frameSet, open);
        var state = new HashSet<PsdNode>(tree.EnabledNodes);
        // 普通のレイヤーでは、組のほかのコマが同時に表示されていることがある
        state.ExceptWith([.. frameSet.Opens, .. sequence.Select(x => x.Node)]);
        for (var node = open; node?.Parent != null; node = node.Parent)
            PsdLayerState.Show(node, state);
        var contents = tree.GetFrameContents();
        var nodes = sequence.Select(x => x.Node).Distinct().ToList();
        var visible = PsdLayerState.GetVisibleLayers(document, state);
        var source = wholeCheck.IsChecked == true ? null : GetSourceRect(document, [.. nodes.SelectMany(x => GetLayers(x, contents))]);
        var tasks = nodes.Select(node =>
        {
            var layers = new HashSet<string>(visible);
            PsdFrameState.Replace(layers, open, node, contents);
            return PsdPreviewService.Instance.RenderAsync(document, layers, PreviewSize, source, PsdFlip.None, cancellation.Token);
        }).ToList();
        var images = await Task.WhenAll(tasks);
        if (cancellation.IsCancellationRequested)
            return;

        frames = [.. sequence.Select(x => (Image: images[nodes.IndexOf(x.Node)], x.Caption, x.Milliseconds)).Where(x => x.Image != null).Select(x => (x.Image!, x.Caption, x.Milliseconds))];
        frameIndex = -1;
        ShowNextFrame();
    });

    List<(PsdNode Node, string Caption, int Milliseconds)> GetSequence(PsdFrameSet set, PsdNode open)
    {
        if (UsesVowels)
        {
            return [
                .. "あいうえお".Zip([MouthShape.A, MouthShape.I, MouthShape.U, MouthShape.E, MouthShape.O]).Select(x => (set.GetFrame(open, x.Second), x.First.ToString(), 350)),
                (set.GetFrame(open, MouthShape.Silent), "閉じ", 700)];
        }
        var middles = set.Middles.Select((x, i) => (x, $"中間{i + 1}", 120)).ToList();
        List<(PsdNode, string, int)> sequence = [(open, "開き", 900), .. middles];
        if (set.Closed != null)
            sequence.Add((set.Closed, "閉じ", 250));
        sequence.AddRange(Enumerable.Reverse(middles));
        return sequence;
    }

    /// <summary>コマの絵のある範囲を、まわりが分かる広さで切り出す。</summary>
    static Int32Rect? GetSourceRect(PsdDocument document, HashSet<string> layers)
    {
        var bounds = PsdPreviewService.GetBounds(document, layers);
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return null;
        int margin = Math.Max(bounds.Width, bounds.Height) * 3 / 4;
        int left = Math.Max(0, bounds.X - margin), top = Math.Max(0, bounds.Y - margin);
        int right = Math.Min(document.Width, bounds.X + bounds.Width + margin), bottom = Math.Min(document.Height, bounds.Y + bounds.Height + margin);
        return new Int32Rect(left, top, right - left, bottom - top);
    }

    void ShowNextFrame()
    {
        playTimer.Stop();
        if (frames.Count == 0)
        {
            previewImage.Source = null;
            previewCaption.Text = string.Empty;
            return;
        }
        frameIndex = (frameIndex + 1) % frames.Count;
        var (image, caption, milliseconds) = frames[frameIndex];
        previewImage.Source = image;
        previewCaption.Text = caption;
        if (playButton.IsChecked != true || frames.Count == 1)
            return;
        playTimer.Interval = TimeSpan.FromMilliseconds(milliseconds);
        playTimer.Start();
    }
}
