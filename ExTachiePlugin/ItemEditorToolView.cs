using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using ExTachie.Editors;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Settings;

namespace ExTachie;

/// <summary>
/// 「別ウィンドウ」で開くウィンドウに共通の画面。タイムラインで選んでいるアイテムに合わせて中身が変わる。
/// 設定欄は、同じ枠にドッキングして後ろに隠れると更新されなくなるので、選んでいるアイテムはタイムラインから取得する。
/// タイムラインの監視は、表示している間だけ行う。
/// </summary>
public abstract class ItemEditorToolView : UserControl
{
    const double DefaultWidth = 420;
    const double DefaultHeight = 720;

    static readonly List<ItemEditorToolView> visibleViews = [];
    /// <summary>キャラクターの設定画面にある設定欄。タイムラインのアイテムではないので、設定欄を通して編集する。</summary>
    static readonly List<IItemEditorView> characterHosts = [];
    /// <summary>キャラクターの設定画面で「別ウィンドウ」を押したか。タイムラインでアイテムを選び直すと false に戻す。</summary>
    static bool isCharacterRequested;

    IItemEditorView? view;
    ItemEditorToolViewModel? viewModel;
    TimelineSelection? selection;
    /// <summary>編集している設定欄。タイムラインのアイテムを編集しているときは null。</summary>
    IItemEditorView? host;
    ExCharacterParameter? characterParameter;
    ExPartsParameterBase? parameter;
    bool isRefreshPending;

    private protected abstract SubTachieKind Kind { get; }

    private protected abstract IItemEditorView CreateView();

    private protected ItemEditorToolView()
    {
        DataContextChanged += (_, _) => Guard(SetViewModel);
        IsVisibleChanged += (_, _) => Guard(Reconnect);
    }

    void Guard(Action action) => ErrorGuard.RunQuiet("別ウィンドウを更新できませんでした。", action, ShowError);

    // ---------------- 開く ----------------

    /// <param name="source">「別ウィンドウ」のボタンを押した設定欄。</param>
    internal static void Open(IItemEditorView source, Type viewModelType)
    {
        try
        {
            OpenCore((FrameworkElement)source, viewModelType);
        }
        catch (Exception ex) when (ex is TypeLoadException or MissingMemberException)
        {
            throw new NotSupportedException("この YMM4 のバージョンでは使えません。", ex);
        }
        Follow(source);
        // 押した設定欄を優先する
        isCharacterRequested = characterHosts.Remove(source);
        if (isCharacterRequested)
            characterHosts.Add(source);
        RefreshAll();
    }

    // YMM4 の型を読み込めないときの例外を Open で受け取れるように、インライン化させない
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void OpenCore(FrameworkElement source, Type viewModelType)
    {
        // CommandType の値は YMM4 の更新で変わることがあるので、定数として埋め込まずに実行時に取得する
        var command = CommandSettings.Default[Commands.OpenToolWindow.Type];
        var args = new OpenToolWindowCommandArgs(viewModelType);
        // キャラクターの設定画面はメインウィンドウの外にあるので、メインウィンドウに送る
        IInputElement? target = new IInputElement?[] { source, Window.GetWindow(source)?.Owner, Application.Current.MainWindow }
            .FirstOrDefault(x => x != null && command?.CanExecute(args, x) == true);
        if (target == null)
            throw new NotSupportedException("YMM4 の「ツール」メニューから開いてください。");
        command!.Execute(args, target);
        source.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => ErrorGuard.RunQuiet("別ウィンドウを前面に出せませんでした。", () =>
        {
            if (visibleViews.Find(x => x.viewModel?.GetType() == viewModelType) is { } opened)
                GetRootWindow(opened)?.Activate();
        }));
    }

    /// <summary>はじめて開いたときに、YMM4 のウィンドウの中央に縦長で置く。</summary>
    void PlaceWindow() => ErrorGuard.RunQuiet("別ウィンドウの位置を決められませんでした。", () =>
    {
        // YMM4 の起動時は、表示されたあとに前回の状態が読み込まれることがある
        if (!IsVisible || viewModel is not { IsPlaced: false })
            return;
        viewModel.IsPlaced = true;
        // 切り離したウィンドウの中身は子ウィンドウとして埋め込まれるので、Window.GetWindow では YMM4 のメインウィンドウになる
        if (Window.GetWindow(this) is not { } owner || GetRootWindow(this) is not { } window || ReferenceEquals(window, owner))
            return;
        double height = Math.Min(DefaultHeight, SystemParameters.WorkArea.Height);
        // 最大化しているウィンドウの Left と Top は、最大化する前の値になる
        var origin = PresentationSource.FromVisual(owner)?.CompositionTarget is { } target ? target.TransformFromDevice.Transform(owner.PointToScreen(default)) : new Point(owner.Left, owner.Top);
        var state = new YukkuriMovieMaker.Settings.WindowState(0, 0, 0, 0, false)
        {
            X = origin.X + (owner.ActualWidth - DefaultWidth) / 2,
            Y = origin.Y + (owner.ActualHeight - height) / 2,
            Width = DefaultWidth,
            Height = height,
        };
        state.BringWindowIntoScreen();
        window.Width = state.Width;
        window.Height = state.Height;
        window.Left = state.X;
        window.Top = state.Y;
    });

    static Window? GetRootWindow(Visual visual)
        => PresentationSource.FromVisual(visual) is HwndSource source ? HwndSource.FromHwnd(GetAncestor(source.Handle, 2 /* GA_ROOT */))?.RootVisual as Window : null;

    [DllImport("user32.dll")]
    static extern nint GetAncestor(nint window, uint flags);

    // ---------------- 編集するアイテム ----------------

    /// <summary>キャラクターの設定画面の設定欄を登録する。タイムラインのアイテムの設定欄なら何もしない。</summary>
    internal static void Follow(IItemEditorView source)
    {
        if (source.Owner == null || source.Context is not { IsTimelineItem: false })
            return;
        if (!characterHosts.Contains(source))
            characterHosts.Add(source);
        RefreshAll();
    }

    internal static void Release(IItemEditorView source)
    {
        if (characterHosts.Remove(source))
            RefreshAll();
    }

    /// <summary>キャラクターの設定を表示するのは「別ウィンドウ」を押したときと、立ち絵を使うアイテムを選んでいないとき。</summary>
    IItemEditorView? FindCharacterHost()
    {
        if (characterHosts.Count == 0)
            isCharacterRequested = false;
        return isCharacterRequested || selection?.Parameter == null
            ? characterHosts.FindLast(x => x.GetType() == view?.GetType() && x.Owner != null)
            : null;
    }

    static void RefreshAll()
    {
        foreach (var x in visibleViews)
            x.QueueRefresh();
    }

    void SetViewModel()
    {
        if (viewModel != null)
            viewModel.TimelineInfoChanged -= OnTimelineInfoChanged;
        viewModel = DataContext as ItemEditorToolViewModel;
        if (viewModel != null)
            viewModel.TimelineInfoChanged += OnTimelineInfoChanged;
        Reconnect();
    }

    void OnTimelineInfoChanged() => Guard(Reconnect);

    /// <summary>表示していればタイムラインの監視を始め、隠れていれば止める。</summary>
    // YMM4 の本体の型を読み込めないときの例外を呼び出し元で受け取れるように、インライン化させない
    [MethodImpl(MethodImplOptions.NoInlining)]
    void Reconnect()
    {
        if (selection != null)
        {
            selection.Changed -= OnSelectionChanged;
            selection.Dispose();
            selection = null;
        }
        visibleViews.Remove(this);
        if (!IsVisible)
        {
            Detach();
            return;
        }
        visibleViews.Add(this);
        if (viewModel?.TimelineInfo is { Timeline: not null } info)
        {
            selection = new TimelineSelection(info);
            selection.Changed += OnSelectionChanged;
        }
        Refresh();
        if (viewModel is { IsPlaced: false })
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, PlaceWindow);
    }

    void OnSelectionChanged()
    {
        isCharacterRequested = false;
        QueueRefresh();
    }

    /// <summary>1回の操作で通知が続くことがあるので、まとめて更新する。</summary>
    void QueueRefresh()
    {
        if (isRefreshPending)
            return;
        isRefreshPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            isRefreshPending = false;
            Guard(Refresh);
        });
    }

    void OnSourcePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // 立ち絵の種類か、編集する立ち絵が変わると、対象のアイテムかどうかが変わる
        if (ReferenceEquals(sender, characterParameter) || e.PropertyName == nameof(ExPartsParameterBase.EditorTachieSlot))
            QueueRefresh();
    }

    void Refresh()
    {
        if (!IsVisible)
            return;
        if (view == null)
        {
            view = CreateView();
            view.BeginEdit += (_, _) => host?.RaiseBeginEdit();
            view.EndEdit += (_, _) => EndEdit();
            ((FrameworkElement)view).Margin = new Thickness(6);
        }
        var newHost = FindCharacterHost();
        var (cp, owner) = newHost != null ? (newHost.CharacterParameter, newHost.Owner) : (selection?.CharacterParameter, selection?.Parameter);
        bool isSame = ReferenceEquals(cp, characterParameter) && ReferenceEquals(owner, parameter);
        host = newHost;
        Content = view;
        if (!isSame)
        {
            Unsubscribe();
            (characterParameter, parameter) = (cp, owner);
            if (cp != null)
                cp.PropertyChanged += OnSourcePropertyChanged;
            if (owner != null)
                owner.PropertyChanged += OnSourcePropertyChanged;
        }
        // 種類の違う立ち絵のアイテムを選んでいるときは、アイテムを選んでいないときと同じ案内を出す
        if (cp == null || owner == null || cp.GetTachie(TachieEditorHints.GetSlot(cp, owner)).Kind != Kind)
            (cp, owner) = (null, null);
        view.Context = owner == null ? null : host?.Context ?? selection;
        if (!isSame || !ReferenceEquals(view.Owner, owner))
            view.Attach(cp, owner);
    }

    /// <summary>「元に戻す」の1回分として記録する。</summary>
    void EndEdit()
    {
        if (host != null)
            host.RaiseEndEdit();
        else
            selection?.Record();
    }

    void Unsubscribe()
    {
        if (characterParameter != null)
            characterParameter.PropertyChanged -= OnSourcePropertyChanged;
        if (parameter != null)
            parameter.PropertyChanged -= OnSourcePropertyChanged;
        (characterParameter, parameter) = (null, null);
    }

    void Detach()
    {
        Unsubscribe();
        host = null;
        if (view == null)
            return;
        view.Context = null;
        view.Detach();
    }

    void ShowError()
    {
        Detach();
        Content = new TextBlock { Text = "表示できません。詳細は YMM4 のログに記録しました", Margin = new Thickness(6), TextWrapping = TextWrapping.Wrap };
    }
}
