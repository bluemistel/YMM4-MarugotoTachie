using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace ExTachie.Editors;

/// <summary>一覧の下の案内。出したり消したりしても一覧の位置が変わらないように、いつも同じ高さを取る。</summary>
internal sealed partial class NoticeBar : UserControl
{
    readonly DispatcherTimer timer = new();
    Action? undo;

    public NoticeBar()
    {
        InitializeComponent();
        timer.Tick += (_, _) =>
        {
            // 押そうとしているときに消さない
            if (!IsMouseOver)
                Hide();
        };
        Unloaded += (_, _) => Hide();
    }

    /// <summary>案内を出す。しばらくすると消える。</summary>
    /// <param name="undo">「取り消す」の処理。null ならボタンを出さない。</param>
    public void Show(string text, Action? undo)
    {
        this.undo = undo;
        noticeText.Text = text;
        undoButton.Visibility = undo == null ? Visibility.Collapsed : Visibility.Visible;
        panel.Visibility = Visibility.Visible;
        timer.Stop();
        timer.Interval = TimeSpan.FromSeconds(undo == null ? 5 : 15);
        timer.Start();
    }

    public void Hide()
    {
        timer.Stop();
        undo = null;
        panel.Visibility = Visibility.Hidden;
    }

    void OnUndoClick(object sender, RoutedEventArgs e) => ErrorGuard.Run("お気に入りを元に戻せませんでした。", () =>
    {
        var action = undo;
        Hide();
        action?.Invoke();
    });

    void OnCloseClick(object sender, RoutedEventArgs e) => Hide();
}
