using System.Reflection;
using System.Windows;
using YukkuriMovieMaker.Commons;

namespace ExTachie.Editors;

/// <summary>PSD のレイヤーをツリーで表示し、レイヤーごとに表示・非表示を変える。</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class PsdLayerTreeAttribute : PropertyEditorAttribute, IPropertyEditorForTachieParameterAttribute
{
    object? characterParameter;

    public object? CharacterParameter { get => characterParameter; set => Set(ref characterParameter, value); }

    public override FrameworkElement Create() => EditorGuard.Create(() => new PsdLayerTreeView());

    public override void SetBindings(FrameworkElement control, object item, object propertyOwner, PropertyInfo propertyInfo) => EditorGuard.Bind(() =>
    {
        if (control is not PsdLayerTreeView view)
            return;
        view.Attach(CharacterParameter as ExCharacterParameter, propertyOwner as ExPartsParameterBase);
        ItemEditorToolView.Follow(view);
    });

    public override void ClearBindings(FrameworkElement control) => EditorGuard.Bind(() =>
    {
        if (control is not PsdLayerTreeView view)
            return;
        view.Detach();
        view.SetEditorInfo(null);
        ItemEditorToolView.Release(view);
    });
}
