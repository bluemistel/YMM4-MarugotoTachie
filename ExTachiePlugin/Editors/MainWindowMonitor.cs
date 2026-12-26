using System.Windows;

namespace ExTachie.Editors;

/// <summary>
/// YMM4 のメインウィンドウがすべて閉じられるのを見張る。
/// YMM4 は最後のメインウィンドウの Closed の中で未解放のオブジェクトを調べるので、
/// Application.Exit や Dispatcher.ShutdownStarted では間に合わない。Closing はあとから取り消されることがある。
/// 閉じることが決まったあと、調べる前に DataContext が null になるので、それを合図にする。
/// </summary>
internal static class MainWindowMonitor
{
    static readonly HashSet<Window> windows = [];
    static Action? lastWindowClosed;

    /// <param name="action">終了するときに UI スレッドで呼ぶ処理。2回以上呼ばれることがある。</param>
    public static void Watch(Action action)
    {
        if (Application.Current is not { } app)
            return;
        if (lastWindowClosed == null)
            app.Exit += (_, _) => NotifyLastWindowClosed();
        lastWindowClosed = action;
        AddWindows(app.MainWindow?.GetType());
    }

    /// <summary>開いているメインウィンドウを、見張る対象に加える。</summary>
    static void AddWindows(Type? type)
    {
        if (type == null)
            return;
        foreach (var window in Application.Current.Windows.OfType<Window>())
        {
            if (window.GetType() == type && window.DataContext != null && windows.Add(window))
                window.DataContextChanged += OnDataContextChanged;
        }
    }

    static void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue != null)
            return;
        var window = (Window)sender;
        window.DataContextChanged -= OnDataContextChanged;
        windows.Remove(window);
        // 見張り始めたあとに開いたメインウィンドウが残っていることがある
        ErrorGuard.RunQuiet("メインウィンドウを見張れませんでした。", () => AddWindows(window.GetType()));
        if (windows.Count == 0)
            NotifyLastWindowClosed();
    }

    static void NotifyLastWindowClosed() => ErrorGuard.RunQuiet("終了時の後片付けに失敗しました。", () => lastWindowClosed?.Invoke());
}
