using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using YukkuriMovieMaker.Commons;

namespace ExTachie.Editors;

/// <summary>
/// 開くと検索欄が出るコンボボックス。YMM4 のフォントの選択欄（FontComboBox）と同じ見た目と操作にする。
/// FontComboBox はフォント専用なので、同じ動きのものを用意した。
/// </summary>
internal sealed partial class SearchableComboBox : UserControl
{
    const string OpenError = "一覧を開けませんでした。";
    const string InputError = "一覧を操作できませんでした。";
    const int PageSize = 10;

    IReadOnlyList<string> items = [];
    readonly ToolTip displayToolTip = new();
    string? selectedItem;
    bool isDisplayPressed;
    /// <summary>一覧を開いている間に、最後にマウスを押した時刻。同じ押下かどうかの判定に使う。</summary>
    int? pressWhileOpen;
    ToolTip? itemToolTip;
    Window? wheelWindow;

    /// <summary>一覧を開くたびに呼ばれる。null を返すと開かない。</summary>
    public Func<IReadOnlyList<string>?>? ItemsLoader { get; set; }

    /// <summary>一覧が空のときの表示。</summary>
    public string EmptyMessage { get; set; } = "項目がありません";

    /// <summary>検索に一致する項目がないときの表示。</summary>
    public string NoMatchMessage { get; set; } = "一致する項目がありません";

    /// <summary>利用者が一覧から選んだとき。選んである項目を選び直したときも発火する。</summary>
    public event Action<string>? Committed;

    /// <summary>表示する項目。変えても <see cref="Committed"/> は発火しない。</summary>
    public string? SelectedItem
    {
        get => selectedItem;
        set
        {
            selectedItem = value;
            display.ItemsSource = value == null ? null : new[] { value };
            display.SelectedIndex = value == null ? -1 : 0;
            displayToolTip.Content = value;
            display.ToolTip = value == null ? null : displayToolTip;
        }
    }

    public SearchableComboBox()
    {
        InitializeComponent();
        PreviewMouseWheel += OnWheelWhenClosed;
        ComboBoxWheel.PassThroughWhenClosed(this);
        Unloaded += (_, _) =>
        {
            Close();
            StopWheelSelection();
        };
    }

    // ---------------- 開く・閉じる ----------------

    public void Open() => ErrorGuard.Run(OpenError, () =>
    {
        if (popup.IsOpen || ItemsLoader?.Invoke() is not { } loaded)
            return;
        items = loaded;
        searchBox.Clear();
        Filter();
        // Closed が発生する前に開き直しても、二重に登録しない
        InputManager.Current.PreNotifyInput -= OnPreNotifyInput;
        InputManager.Current.PreNotifyInput += OnPreNotifyInput;
        pressWhileOpen = null;
        HideToolTip(displayToolTip);
        popup.IsOpen = true;
    });

    void Close()
    {
        HideItemToolTip();
        popup.IsOpen = false;
    }

    /// <summary>項目のツールチップは一覧とは別のウィンドウなので、一覧が消えたあとも、選んだ項目の反映が終わるまで残って見える。</summary>
    void HideItemToolTip()
    {
        if (itemToolTip is { } toolTip)
            HideToolTip(toolTip);
        itemToolTip = null;
    }

    /// <summary>IsOpen を false にしてもすぐには消えないので、ウィンドウを直接隠す。</summary>
    static void HideToolTip(ToolTip toolTip)
    {
        if (PresentationSource.FromVisual(toolTip) is HwndSource source)
            ShowWindow(source.Handle, 0);
        toolTip.IsOpen = false;
    }

    /// <summary>外側をクリックすると、Popup は <see cref="Close"/> を通らずに閉じる。</summary>
    void OnListMouseLeave(object sender, MouseEventArgs e) => HideItemToolTip();

    /// <summary>表示の欄のツールチップも別のウィンドウなので、一覧を開いている間は出さない。欄をクリックして閉じると、一覧より後に消える。</summary>
    void OnDisplayToolTipOpening(object sender, ToolTipEventArgs e) => e.Handled |= popup.IsOpen;

    void OnItemToolTipOpened(object sender, RoutedEventArgs e) => itemToolTip = sender as ToolTip;

    /// <summary>標準のコンボボックスと同じく、一覧を開いている間は設定欄をスクロールしない。</summary>
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        e.Handled |= popup.IsOpen;
    }

    void OnPopupOpened(object? sender, EventArgs e) => ErrorGuard.RunQuiet(OpenError, () =>
    {
        // Popup のウィンドウにフォーカスがないと、IME で入力できない
        if (PresentationSource.FromVisual(popup.Child) is HwndSource source)
            SetFocus(source.Handle);
        Keyboard.Focus(searchBox);
        if (list.SelectedItem is { } item)
            list.ScrollIntoView(item);
    });

    void OnPopupClosed(object? sender, EventArgs e) => ErrorGuard.RunQuiet("一覧を閉じる処理に失敗しました。", () =>
    {
        InputManager.Current.PreNotifyInput -= OnPreNotifyInput;
        bool hadFocus = searchBox.IsKeyboardFocusWithin || IsKeyboardFocusWithin;
        items = [];
        list.ItemsSource = null;
        searchBox.Clear();
        // 閉じたあとに YMM4 のショートカットキーが使えるように、フォントの選択欄と同じ場所へフォーカスを戻す
        if (hadFocus)
            FocusHelper.FocusWindowContent(this);
        StartWheelSelection();
    });

    [LibraryImport("user32.dll")]
    private static partial nint SetFocus(nint hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint hWnd, int command);

    // ---------------- 閉じたあとのホイール ----------------

    /// <summary>
    /// 標準のコンボボックスと同じく、閉じたあとはホイールで前後の項目を選べるようにする。
    /// フォーカスは YMM4 に戻しているので、ほかの場所をクリックするまでを、標準のフォーカスがある間とみなす。
    /// </summary>
    void StartWheelSelection()
    {
        StopWheelSelection();
        if (!IsLoaded || Window.GetWindow(this) is not { } window)
            return;
        wheelWindow = window;
        window.AddHandler(PreviewMouseDownEvent, new MouseButtonEventHandler(OnWindowMouseDown), true);
        window.Deactivated += OnWindowDeactivated;
    }

    /// <summary>ホイールで設定欄をスクロールする状態に戻す。</summary>
    public void StopWheelSelection()
    {
        if (wheelWindow == null)
            return;
        wheelWindow.RemoveHandler(PreviewMouseDownEvent, new MouseButtonEventHandler(OnWindowMouseDown));
        wheelWindow.Deactivated -= OnWindowDeactivated;
        wheelWindow = null;
    }

    void OnWindowMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not Visual source || !IsAncestorOf(source))
            StopWheelSelection();
    }

    /// <summary>ほかのウィンドウに移ったときと、失敗の案内が出たとき。ホイールを回すたびに同じ案内を出さない。</summary>
    void OnWindowDeactivated(object? sender, EventArgs e) => StopWheelSelection();

    void OnWheelWhenClosed(object sender, MouseWheelEventArgs e) => ErrorGuard.RunOnce(InputError, () =>
    {
        if (wheelWindow == null || popup.IsOpen || e.Delta == 0 || e.RightButton == MouseButtonState.Pressed
            || (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0)
            return;
        e.Handled = true;
        if (ItemsLoader?.Invoke() is not { } loaded)
        {
            StopWheelSelection();
            return;
        }
        // 標準のコンボボックスと同じく、回した量によらず1件ずつ送り、端で止める
        int index = loaded.ToList().IndexOf(SelectedItem ?? string.Empty), next = index + (e.Delta < 0 ? 1 : -1);
        if (next >= 0 && next < loaded.Count)
            Commit(loaded[next]);
    });

    // ---------------- 表示の欄 ----------------

    void OnDisplayMouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        isDisplayPressed = !popup.IsOpen && e.Timestamp != pressWhileOpen;
    }

    void OnDisplayMouseUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        bool wasPressed = isDisplayPressed;
        isDisplayPressed = false;
        if (wasPressed)
            Open();
    }

    void OnDisplayMouseLeave(object sender, MouseEventArgs e) => isDisplayPressed = false;

    void OnDisplayKeyDown(object sender, KeyEventArgs e)
    {
        bool isOpenKey = e.Key == Key.System
            ? e.SystemKey is Key.Up or Key.Down
            : Keyboard.Modifiers == ModifierKeys.None && e.Key is Key.F4 or Key.Return or Key.Space;
        if (!isOpenKey)
            return;
        e.Handled = true;
        Open();
    }

    /// <summary>
    /// UI オートメーションなどで標準の一覧が開かれたら、検索できる一覧に切り替える。
    /// 欄のクリックは <see cref="OnDisplayMouseUp"/> で開くので、マウスを押している間に開かれたときは切り替えない。
    /// </summary>
    void OnDisplayDropDownOpened(object? sender, EventArgs e)
    {
        display.IsDropDownOpen = false;
        if (Mouse.LeftButton == MouseButtonState.Pressed)
            return;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, Open);
    }

    // ---------------- 検索 ----------------

    void OnSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        if (popup.IsOpen)
            ErrorGuard.RunOnce("一覧を絞り込めませんでした。", Filter);
    }

    void Filter()
    {
        var keyword = Normalize(searchBox.Text);
        IReadOnlyList<string> matches = keyword.Length == 0 ? items : [.. items.Where(x => Normalize(x).Contains(keyword, StringComparison.Ordinal))];
        list.ItemsSource = matches;
        // 検索していないときは、選んでいる項目だけを選択状態にする。Enter を押しただけで先頭の項目に変わらないようにする
        list.SelectedIndex = keyword.Length == 0 ? matches.ToList().IndexOf(SelectedItem ?? string.Empty) : matches.Count > 0 ? 0 : -1;
        if (list.SelectedItem is { } item)
            list.ScrollIntoView(item);
        message.Text = items.Count == 0 ? EmptyMessage : NoMatchMessage;
        message.Visibility = matches.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>大文字と小文字・全角と半角・ひらがなとカタカナの違いをなくす。</summary>
    internal static string Normalize(string text)
    {
        try
        {
            text = text.Normalize(NormalizationForm.FormKC);
        }
        catch (ArgumentException)
        {
            // 壊れたサロゲートペアを含む文字列は正規化できない。元の文字のまま比べる
        }
        return string.Create(text.Length, text, static (result, source) =>
        {
            for (int i = 0; i < source.Length; i++)
                result[i] = source[i] is >= 'ァ' and <= 'ヶ' ? (char)(source[i] - ('ァ' - 'ぁ')) : char.ToLowerInvariant(source[i]);
        });
    }

    // ---------------- 選ぶ ----------------

    void OnSearchKeyDown(object sender, KeyEventArgs e) => ErrorGuard.RunOnce(InputError, () =>
    {
        // IME の変換中のキーは Key.ImeProcessed になるので、変換を確定する Enter では選ばれない
        switch (e.Key)
        {
            case Key.Down: Move(1); break;
            case Key.Up: Move(-1); break;
            case Key.PageDown: Move(PageSize); break;
            case Key.PageUp: Move(-PageSize); break;
            case Key.Return: Commit(list.SelectedItem as string); break;
            case Key.Escape or Key.Tab: Close(); break;
            default: return;
        }
        e.Handled = true;
    });

    void Move(int delta)
    {
        int count = list.Items.Count;
        if (count == 0)
            return;
        int index = list.SelectedIndex;
        list.SelectedIndex = index >= 0 ? Math.Clamp(index + delta, 0, count - 1) : delta > 0 ? 0 : count - 1;
        list.ScrollIntoView(list.SelectedItem);
    }

    void OnListMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source || ItemsControl.ContainerFromElement(list, source) is not ListBoxItem { DataContext: string item })
            return;
        e.Handled = true;
        Commit(item);
    }

    /// <summary>一覧をクリックしたあとも、続けて検索できるようにする。</summary>
    void OnPopupMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (popup.IsOpen && !searchBox.IsKeyboardFocused)
            Keyboard.Focus(searchBox);
    }

    void Commit(string? item)
    {
        if (item == null)
            return;
        Close();
        SelectedItem = item;
        Committed?.Invoke(item);
    }

    // ---------------- 一覧を開いている間の入力 ----------------

    void OnPreNotifyInput(object sender, NotifyInputEventArgs e)
    {
        if (e.StagingItem.Input is MouseButtonEventArgs button)
            OnMouseInput(button);
        else if (e.StagingItem.Input is KeyEventArgs key)
            CloseByShortcut(key);
    }

    /// <summary>
    /// 一覧の外側を押すと、PreviewMouseDown で一覧が閉じ、続く MouseDown はマウスの下にある要素で発生する。
    /// 表示の欄で発生すると標準の一覧が開くので、一覧を閉じた押下は欄に渡さない。
    /// </summary>
    void OnMouseInput(MouseButtonEventArgs e)
    {
        if (e.RoutedEvent == Mouse.PreviewMouseDownEvent && popup.IsOpen)
            pressWhileOpen = e.Timestamp;
        else if (e.RoutedEvent == Mouse.MouseDownEvent && !popup.IsOpen && e.Timestamp == pressWhileOpen && display.IsMouseOver)
            e.Handled = true;
    }

    /// <summary>
    /// 一覧を開いている間に YMM4 のショートカットキーが押されたら、一覧を閉じるだけにする。
    /// YMM4 のウィンドウは PreviewKeyDown でも処理するので、それより前に受け取る。
    /// </summary>
    void CloseByShortcut(KeyEventArgs args)
    {
        if (args.RoutedEvent != Keyboard.PreviewKeyDownEvent
            || !IsShortcut(args.Key == Key.System ? args.SystemKey : args.Key, args.KeyboardDevice.Modifiers))
            return;
        args.Handled = true;
        ErrorGuard.RunOnce(InputError, Close);
    }

    /// <summary>検索欄の文字の編集に使わない、Ctrl か Alt との組み合わせ。</summary>
    internal static bool IsShortcut(Key key, ModifierKeys modifiers)
    {
        bool isControl = modifiers.HasFlag(ModifierKeys.Control), isAlt = modifiers.HasFlag(ModifierKeys.Alt);
        // Ctrl と Alt の両方は、キーボードによっては文字の入力（AltGr）に使われる
        if (isControl == isAlt || key is Key.None or Key.ImeProcessed or Key.DeadCharProcessed
            or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return false;
        // Alt とテンキーは、文字コードでの入力に使われる
        if (isAlt)
            return key is < Key.NumPad0 or > Key.NumPad9;
        return key is not (Key.A or Key.C or Key.V or Key.X or Key.Y or Key.Z or Key.Left or Key.Right or Key.Home or Key.End or Key.Back or Key.Delete or Key.Insert);
    }
}
