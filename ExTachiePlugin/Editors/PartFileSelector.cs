using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using YukkuriMovieMaker.Controls;
using YukkuriMovieMaker.Settings;

namespace ExTachie.Editors;

/// <summary>部位のファイルを、使っている立ち絵のフォルダの中から選ぶ。</summary>
internal sealed class PartFileSelector : StackPanel
{
    ExCharacterParameter? characterParameter;
    ExPartsParameterBase? owner;

    public PartKind Kind { get; }

    public FileSelector Inner { get; } = new();

    public PartFileSelector(PartKind kind)
    {
        Kind = kind;
        Children.Add(Inner);
        ComboBoxWheel.PassThroughWhenClosed(this);
        Inner.FileType = FileType.動画 | FileType.画像;
        Inner.FileGroup = FileGroupType.TachieParts;
        Inner.ShowThumbnail = true;
        Inner.IsDirectoryPathLocked = true;
        Inner.ListupFilter = TachiePaths.IsListed;
        // FileSelector は選んだときに DirectoryPath を直接書き換えるので、バインディングを付け直す
        Inner.EndEdit += (_, _) => BindDirectory();
    }

    public void Attach(ExCharacterParameter? characterParameter, ExPartsParameterBase owner)
    {
        this.characterParameter = characterParameter;
        this.owner = owner;
        BindDirectory();
        Inner.SetBinding(FileSelector.ValueProperty, new Binding(Kind.ToString()) { Source = owner });
    }

    public void Detach()
    {
        BindingOperations.ClearBinding(Inner, FileSelector.ValueProperty);
        BindingOperations.ClearBinding(Inner, FileSelector.DirectoryPathProperty);
        characterParameter = null;
        owner = null;
    }

    void BindDirectory() => ErrorGuard.RunQuiet("パーツのフォルダを設定できませんでした。", () =>
    {
        if (owner != null)
            Inner.SetBinding(FileSelector.DirectoryPathProperty, CreateBinding(new DirectoryConverter(Kind, characterParameter, owner)));
    });

    MultiBinding CreateBinding(IMultiValueConverter converter)
    {
        var result = new MultiBinding { Converter = converter };
        foreach (var binding in CreateTriggerBindings(characterParameter, owner))
            result.Bindings.Add(binding);
        return result;
    }

    /// <summary>フォルダの指定が変わったら一覧を作り直すためのバインディング。値はコンバーターで使わない。</summary>
    static IEnumerable<Binding> CreateTriggerBindings(ExCharacterParameter? cp, ExPartsParameterBase? owner)
    {
        if (cp != null)
        {
            foreach (var name in new[]
            {
                nameof(ExCharacterParameter.Directory), nameof(ExCharacterParameter.SubTachies),
                nameof(ExCharacterParameter.ExtraFrontFolder), nameof(ExCharacterParameter.ExtraUnderHairFolder),
                nameof(ExCharacterParameter.ExtraOnBodyFolder), nameof(ExCharacterParameter.ExtraBackFolder),
            })
                yield return new Binding(name) { Source = cp, Mode = BindingMode.OneWay };
        }
        if (owner != null)
            yield return new Binding(nameof(ExPartsParameterBase.EditorTachieSlot)) { Source = owner, Mode = BindingMode.OneWay };
    }

    sealed class DirectoryConverter(PartKind kind, ExCharacterParameter? cp, ExPartsParameterBase? owner) : IMultiValueConverter
    {
        public object? Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            // WPF は、コンバーターの例外を受け取らない
            string? result = null;
            if (cp != null)
                ErrorGuard.RunQuiet("パーツのフォルダを調べられませんでした。", () => result = TachiePaths.GetPartDirectory(cp.GetFolder(TachieEditorHints.GetSlot(cp, owner)), kind, cp));
            return result;
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
