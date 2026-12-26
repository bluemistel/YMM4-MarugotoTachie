using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using YukkuriMovieMaker.Commons;

namespace ExTachie.Editors;

/// <summary>立ち絵のフォルダの preset.ini から表情を呼び出す・保存する。</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class PresetSelectorAttribute : PropertyEditorAttribute, IPropertyEditorForTachieParameterAttribute
{
    object? characterParameter;

    public object? CharacterParameter { get => characterParameter; set => Set(ref characterParameter, value); }

    public override FrameworkElement Create() => EditorGuard.Create(() => new PresetSelector());

    public override void SetBindings(FrameworkElement control, object item, object propertyOwner, PropertyInfo propertyInfo) => EditorGuard.Bind(() =>
    {
        if (control is not PresetSelector selector)
            return;
        selector.CharacterParameter = CharacterParameter as ExCharacterParameter;
        selector.Owner = propertyOwner as ExPartsParameterBase;
        TachieFormatState.Attach(selector.Owner, selector.CharacterParameter);
    });

    public override void ClearBindings(FrameworkElement control) => EditorGuard.Bind(() =>
    {
        if (control is not PresetSelector selector)
            return;
        selector.CharacterParameter = null;
        selector.Owner = null;
    });
}

internal sealed class PresetSelector : Grid, IPropertyEditorControl
{
    readonly SearchableComboBox comboBox = new() { Margin = new Thickness(0, 0, 4, 0), EmptyMessage = "プリセットがありません", NoMatchMessage = "一致するプリセットがありません" };
    readonly Button saveButton = new() { Content = "保存", Padding = new Thickness(8, 0, 8, 0) };

    public ExCharacterParameter? CharacterParameter { get; set; }

    public ExPartsParameterBase? Owner
    {
        get;
        set
        {
            field = value;
            comboBox.StopWheelSelection();
        }
    }

    public event EventHandler? BeginEdit;
    public event EventHandler? EndEdit;

    public PresetSelector()
    {
        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        SetColumn(saveButton, 1);
        Children.Add(comboBox);
        Children.Add(saveButton);

        comboBox.ItemsLoader = LoadNames;
        comboBox.Committed += Apply;
        saveButton.Click += (_, _) => Save();
    }

    string? TachieDirectory => Owner == null ? null : CharacterParameter?.GetFolder(TachieEditorHints.GetSlot(CharacterParameter, Owner));

    IReadOnlyList<string>? LoadNames()
    {
        IReadOnlyList<string>? result = null;
        // 標準の動く立ち絵のプリセットと同じ並び順にする
        ErrorGuard.Run("プリセットの一覧を読み込めませんでした。立ち絵のフォルダの preset.ini を確認してください。",
            () => result = [.. PresetIni.Load(TachieDirectory).Select(x => x.Name).Distinct().Order(new NaturalComparer())]);
        return result;
    }

    void Apply(string name) => ErrorGuard.Run("プリセットを適用できませんでした。立ち絵のフォルダの preset.ini を確認してください。", () =>
    {
        if (Owner == null || CharacterParameter == null)
            return;
        var dir = TachieDirectory;
        if (dir == null)
            return;
        var preset = PresetIni.Load(dir).FirstOrDefault(x => x.Name == name);
        if (preset.Values == null)
            return;

        var parts = PresetIni.ToParts(preset.Values, dir, CharacterParameter);
        EditorGuard.Edit(() => BeginEdit?.Invoke(this, EventArgs.Empty), () => Owner.ApplyPreset(parts), () => EndEdit?.Invoke(this, EventArgs.Empty));
    });

    void Save() => ErrorGuard.Run("プリセットを保存できませんでした。立ち絵のフォルダの preset.ini を確認してください。", () =>
    {
        var dir = TachieDirectory;
        if (Owner == null || CharacterParameter == null || dir == null || !Directory.Exists(dir))
        {
            MessageBox.Show("立ち絵のフォルダが見つかりません。キャラクターの設定で立ち絵のフォルダを指定してください。", ErrorGuard.Caption);
            return;
        }
        var name = NameInputDialog.Show(Window.GetWindow(this), "プリセット名", comboBox.SelectedItem ?? string.Empty)?.Trim();
        if (name == null)
            return;
        if (!PresetIni.IsValidName(name))
        {
            MessageBox.Show("プリセット名に [ ] = ; と改行は使えません。", ErrorGuard.Caption);
            return;
        }
        try
        {
            PresetIni.Save(dir, name, Owner, CharacterParameter);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorGuard.Log("preset.ini に保存できませんでした。", ex);
            MessageBox.Show($"preset.ini に保存できませんでした。\n{ex.Message}", ErrorGuard.Caption);
            return;
        }
        comboBox.SelectedItem = name;
    });
}
