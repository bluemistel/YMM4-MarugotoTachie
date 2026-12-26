using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ExTachie.Editors;

/// <summary>検索できるコンボボックスで、項目を送る状態ではないときに、閉じた欄の上でホイールを回したときの動作。</summary>
internal static class ComboBoxWheel
{
    /// <summary>
    /// 標準の ComboBox は、フォーカスがあると閉じていてもホイールで値を変え、イベントを処理済みにする。
    /// 項目を選んだあともフォーカスは残るので、ComboBox の代わりに <paramref name="container"/> から発火し、設定欄をスクロールする。
    /// </summary>
    public static void PassThroughWhenClosed(UIElement container)
        => container.PreviewMouseWheel += (_, e) => ErrorGuard.RunOnce("設定欄をスクロールできませんでした。", () => OnPreviewMouseWheel(container, e));

    static void OnPreviewMouseWheel(UIElement container, MouseWheelEventArgs e)
    {
        // Ctrl・Shift・右ボタンを押しながらのホイールは、YMM4 のコンボボックスで値を送る操作に使われる
        if (e.Handled || e.RightButton == MouseButtonState.Pressed || (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0
            || FindComboBox(e.OriginalSource as DependencyObject) is not { IsDropDownOpen: false, IsKeyboardFocusWithin: true })
            return;
        e.Handled = true;
        container.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = container });
    }

    /// <summary>開いた一覧の中は別のビジュアルツリーなので、見つからない。</summary>
    static ComboBox? FindComboBox(DependencyObject? source)
    {
        while (source is Visual and not ComboBox)
            source = VisualTreeHelper.GetParent(source);
        return source as ComboBox;
    }
}
