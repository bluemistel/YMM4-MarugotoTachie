using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ExTachie.Editors;

/// <summary>マウスを重ねたものを反映した立ち絵の全体を、一覧の横に出す。</summary>
internal sealed class HoverPreviewPopup : Popup
{
    readonly Image image = new() { Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Center };
    readonly TextBlock name = new() { Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };

    public HoverPreviewPopup()
    {
        AllowsTransparency = true;
        IsHitTestVisible = false;
        Placement = PlacementMode.Right;
        PopupAnimation = PopupAnimation.None;
        Child = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xF0, 0x60, 0x60, 0x60)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6),
            CornerRadius = new CornerRadius(4),
            Child = new StackPanel { Children = { image, name } },
        };
    }

    public void Show(FrameworkElement target, BitmapSource source, string text)
    {
        image.Source = source;
        name.Text = text;
        PlacementTarget = target;
        VerticalOffset = Math.Max(0, Mouse.GetPosition(target).Y - source.PixelHeight / 2.0);
        IsOpen = true;
    }
}
