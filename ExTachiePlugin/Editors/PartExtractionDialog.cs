using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace ExTachie.Editors;

/// <summary>表情アイテムに抜き出す部位を選ぶダイアログ。</summary>
internal sealed class PartExtractionDialog : Window
{
    /// <summary>1行に並べる部位。</summary>
    static readonly PartKind[][] rows =
    [
        [PartKind.Eyebrow], [PartKind.Eye], [PartKind.Mouth], [PartKind.Hair], [PartKind.Complexion], [PartKind.Body],
        [PartKind.Back1, PartKind.Back2, PartKind.Back3],
        [PartKind.Etc1, PartKind.Etc2, PartKind.Etc3],
        [PartKind.ExtraFront], [PartKind.ExtraUnderHair], [PartKind.ExtraOnBody], [PartKind.ExtraBack],
    ];

    readonly List<(PartKind Kind, CheckBox CheckBox)> checkBoxes = [];
    readonly HashSet<PartKind> availableParts;
    readonly CheckBox removeCheckBox;
    readonly TextBlock note = new() { Text = "チェックした部位に、画像を選んでいるものがありません", Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
    readonly Button ok = new() { Content = "OK", IsDefault = true, Width = 80, Margin = new Thickness(4) };

    public PartKind[] CheckedParts => [.. checkBoxes.Where(x => x.CheckBox.IsChecked == true).Select(x => x.Kind)];

    public bool IsRemovedFromSource => removeCheckBox.IsChecked == true;

    /// <param name="availableParts">元のアイテムで画像を選んでいる部位。ほかの部位は薄く表示する。</param>
    public PartExtractionDialog(HashSet<PartKind> availableParts, bool canRemove, IEnumerable<PartKind> checkedParts, bool isRemovedFromSource)
    {
        this.availableParts = availableParts;
        Title = "表情アイテムに抜き出す部位";
        Width = 300;
        // 画面が低いときは、部位の一覧だけをスクロールする
        MaxHeight = SystemParameters.WorkArea.Height;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        // 派生クラスには暗黙のスタイルが当たらないので、YMM4 のテーマの Window スタイルを明示的に使う
        if (Application.Current?.TryFindResource(typeof(Window)) is Style style)
            Style = style;

        var parts = checkedParts.ToHashSet();
        var list = new StackPanel { Children = { new TextBlock { Text = "顔", Margin = new Thickness(0, 4, 0, 4) } } };
        foreach (var row in rows)
        {
            var panel = new UniformGrid { Rows = 1, Margin = new Thickness(12, 0, 0, 0) };
            foreach (var kind in row)
                panel.Children.Add(CreateCheckBox(kind, parts.Contains(kind)));
            list.Children.Add(panel);
        }
        removeCheckBox = new CheckBox
        {
            Content = "元のアイテムから外す",
            IsChecked = canRemove && isRemovedFromSource,
            IsEnabled = canRemove,
            ToolTip = canRemove ? null : "立ち絵アイテムの部位は外さない",
            Margin = new Thickness(0, 8, 0, 0),
        };
        ToolTipService.SetShowOnDisabled(removeCheckBox, true);

        ok.Click += (_, _) => DialogResult = true;
        var cancel = new Button { Content = "キャンセル", IsCancel = true, Width = 80, Margin = new Thickness(4) };
        var footer = new StackPanel
        {
            Children =
            {
                new Separator { Margin = new Thickness(0, 6, 0, 0) },
                removeCheckBox,
                note,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0), Children = { ok, cancel } },
            },
        };
        DockPanel.SetDock(footer, Dock.Bottom);
        Content = new DockPanel
        {
            Margin = new Thickness(12, 8, 12, 8),
            Children = { footer, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = list } },
        };
        KeyboardNavigation.SetTabIndex(footer, 1);
        Update();
    }

    CheckBox CreateCheckBox(PartKind kind, bool isChecked)
    {
        bool isAvailable = availableParts.Contains(kind);
        var result = new CheckBox
        {
            Content = TachiePaths.GetDisplayName(kind).Trim('（', '）'),
            IsChecked = isChecked,
            Opacity = isAvailable ? 1 : 0.5,
            ToolTip = isAvailable ? null : "画像を選んでいない部位",
            Margin = new Thickness(0, 4, 0, 4),
        };
        result.Click += (_, _) => Update();
        checkBoxes.Add((kind, result));
        return result;
    }

    void Update()
    {
        ok.IsEnabled = CheckedParts.Any(availableParts.Contains);
        note.Visibility = ok.IsEnabled ? Visibility.Hidden : Visibility.Visible;
    }
}
