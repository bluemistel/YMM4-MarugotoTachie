using System.Windows;
using System.Windows.Controls;
using YukkuriMovieMaker.Commons;

namespace ExTachie.Editors;

/// <summary>設定欄に共通の、失敗したときの処理。</summary>
internal static class EditorGuard
{
    /// <summary>設定欄のコントロールを作る。作れなければ、その場所に案内を表示する。</summary>
    public static FrameworkElement Create(Func<FrameworkElement> create)
    {
        FrameworkElement? result = null;
        ErrorGuard.RunQuiet("設定欄を作れませんでした。", () => result = create());
        return result ?? new FailedEditor();
    }

    /// <summary>設定欄にアイテムを割り当てるか、外す。</summary>
    public static void Bind(Action action) => ErrorGuard.RunQuiet("設定欄を更新できませんでした。", action);

    /// <summary>「元に戻す」の1回分として変更する。途中で失敗しても、記録を終える処理は必ず呼ぶ。</summary>
    public static void Edit(Action beginEdit, Action change, Action endEdit)
    {
        beginEdit();
        try
        {
            change();
        }
        finally
        {
            endEdit();
        }
    }

    public static MenuItem CreateMenuItem(string header, bool isEnabled, Action action)
    {
        var item = new MenuItem { Header = header, IsEnabled = isEnabled };
        item.Click += (_, _) => ErrorGuard.Run($"「{header}」を実行できませんでした。", action);
        return item;
    }

    sealed class FailedEditor : TextBlock, IPropertyEditorControl
    {
        public event EventHandler? BeginEdit { add { } remove { } }
        public event EventHandler? EndEdit { add { } remove { } }

        public FailedEditor()
        {
            Text = "この設定欄を表示できません。詳細は YMM4 のログに記録しました";
            TextWrapping = TextWrapping.Wrap;
        }
    }
}
