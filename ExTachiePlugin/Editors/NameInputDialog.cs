using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ExTachie.Editors;

/// <summary>名前を1行入力するダイアログ。</summary>
internal sealed class NameInputDialog : Window
{
    readonly TextBox textBox;

    NameInputDialog(string title, string initial)
    {
        Title = title;
        Width = 320;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        // 派生クラスには暗黙のスタイルが当たらないので、YMM4 のテーマの Window スタイルを明示的に使う
        if (Application.Current?.TryFindResource(typeof(Window)) is Style style)
            Style = style;

        textBox = new TextBox { Text = initial, Margin = new Thickness(8) };
        textBox.SelectAll();

        var ok = new Button { Content = "OK", IsDefault = true, Width = 80, Margin = new Thickness(4) };
        ok.Click += (_, _) => DialogResult = true;
        var cancel = new Button { Content = "キャンセル", IsCancel = true, Width = 80, Margin = new Thickness(4) };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(4, 0, 4, 8),
        };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var panel = new StackPanel();
        panel.Children.Add(textBox);
        panel.Children.Add(buttons);
        Content = panel;

        Loaded += (_, _) => Keyboard.Focus(textBox);
    }

    /// <summary>ダイアログを表示し、入力された文字列を返す。キャンセルなら null。</summary>
    public static string? Show(Window? owner, string title, string initial)
    {
        var dialog = new NameInputDialog(title, initial) { Owner = owner };
        return dialog.ShowDialog() == true ? dialog.textBox.Text : null;
    }
}
