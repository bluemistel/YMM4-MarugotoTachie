using System.Reflection;
using System.Windows;
using YukkuriMovieMaker.Commons;

namespace ExTachie.Editors;

/// <summary>動く立ち絵（フォルダ）の部位のファイルとお気に入りを、1つの欄にまとめて出す。</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class FolderPartsAttribute : PropertyEditorAttribute, IPropertyEditorForTachieParameterAttribute
{
    object? characterParameter;

    public object? CharacterParameter { get => characterParameter; set => Set(ref characterParameter, value); }

    public override FrameworkElement Create() => EditorGuard.Create(() => new FolderPartsView());

    public override void SetBindings(FrameworkElement control, object item, object propertyOwner, PropertyInfo propertyInfo) => EditorGuard.Bind(() =>
    {
        if (control is not FolderPartsView view)
            return;
        view.Attach(CharacterParameter as ExCharacterParameter, propertyOwner as ExPartsParameterBase);
        ItemEditorWindow<FolderPartsView>.Follow(view);
    });

    public override void ClearBindings(FrameworkElement control) => EditorGuard.Bind(() =>
    {
        if (control is not FolderPartsView view)
            return;
        view.Detach();
        view.SetEditorInfo(null);
        ItemEditorWindow<FolderPartsView>.Release(view);
    });
}
