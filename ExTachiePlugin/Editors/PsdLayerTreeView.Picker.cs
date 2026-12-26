using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ExTachie.Rendering.Psd;

namespace ExTachie.Editors;

/// <summary>「目パチ・口パクの設定」で、レイヤーをドラッグして選ぶための表示。</summary>
internal sealed partial class PsdLayerTreeView
{
    PsdLayerRow? pressedRow;
    Point pressedPosition;

    public PsdDocument? Document => document;

    /// <summary>いま表示にしているレイヤーとフォルダ。</summary>
    public HashSet<PsdNode> EnabledNodes => enabled;

    /// <summary>右クリックしたレイヤーに出すメニュー。</summary>
    public Func<PsdNode, IEnumerable<MenuItem>>? PickerMenu { get; init; }

    /// <summary>PSD か表示状態が変わったときに発火する。</summary>
    public event Action? StateChanged;

    public bool IsFlipped(PsdNode node) => flippedNodes.Contains(node);

    /// <summary>コマにしたフォルダの中身の表示状態。</summary>
    public HashSet<PsdNode> GetFrameContents()
        => document == null || Owner == null ? [] : PsdFrameState.GetContents(document, GetAppearance(Owner.PsdLayers), enabled);

    void OnPickerMouseDown(PsdLayerRow row, object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Right)
        {
            HidePreview();
            var menu = new ContextMenu { PlacementTarget = list };
            foreach (var item in PickerMenu?.Invoke(row.Node) ?? [])
                menu.Items.Add(item);
            menu.IsOpen = menu.Items.Count > 0;
        }
        else if (e.ChangedButton == MouseButton.Left)
        {
            if (FindTag(e.OriginalSource as DependencyObject, (DependencyObject)sender) == "Expander")
            {
                ToggleExpanded(row);
                return;
            }
            pressedRow = row;
            pressedPosition = e.GetPosition(this);
        }
    }

    void OnListMouseMove(object sender, MouseEventArgs e) => ErrorGuard.RunOnce("レイヤーをドラッグできませんでした。", () =>
    {
        if (pressedRow is not { } row || e.LeftButton != MouseButtonState.Pressed)
        {
            pressedRow = null;
            return;
        }
        var moved = e.GetPosition(this) - pressedPosition;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;
        pressedRow = null;
        HidePreview();
        // 「!」は常に表示するものなので、コマにできない
        if (!row.Node.Notation.IsForced)
            DragDrop.DoDragDrop(list, new DataObject(typeof(PsdNode), row.Node), DragDropEffects.Copy);
    });

    /// <summary>ドラッグせずに離したときは、フォルダを開閉する。</summary>
    void OnListMouseUp(object sender, MouseButtonEventArgs e) => ErrorGuard.Run("フォルダを開閉できませんでした。", () =>
    {
        if (pressedRow is { Node.IsFolder: true } row)
            ToggleExpanded(row);
        pressedRow = null;
    });
}
