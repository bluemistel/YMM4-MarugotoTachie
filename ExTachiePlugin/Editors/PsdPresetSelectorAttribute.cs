using System.ComponentModel;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using ExTachie.Rendering.Psd;
using YukkuriMovieMaker.Commons;

namespace ExTachie.Editors;

/// <summary>PSD の立ち絵のプリセット（-ymm.json）を選ぶ。</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class PsdPresetSelectorAttribute : PropertyEditorAttribute, IPropertyEditorForTachieParameterAttribute
{
    object? characterParameter;

    public object? CharacterParameter { get => characterParameter; set => Set(ref characterParameter, value); }

    public override FrameworkElement Create() => EditorGuard.Create(() => new PsdPresetSelector());

    public override void SetBindings(FrameworkElement control, object item, object propertyOwner, PropertyInfo propertyInfo) => EditorGuard.Bind(() =>
    {
        if (control is not PsdPresetSelector selector)
            return;
        selector.CharacterParameter = CharacterParameter as ExCharacterParameter;
        selector.Owner = propertyOwner as ExPartsParameterBase;
        TachieFormatState.Attach(selector.Owner, selector.CharacterParameter);
        selector.ShowCurrent();
    });

    public override void ClearBindings(FrameworkElement control) => EditorGuard.Bind(() =>
    {
        if (control is not PsdPresetSelector selector)
            return;
        selector.CharacterParameter = null;
        selector.Owner = null;
    });
}

internal sealed class PsdPresetSelector : Grid, IPropertyEditorControl
{
    const string NoneItem = "（なし）";
    readonly SearchableComboBox comboBox = new() { NoMatchMessage = "一致するプリセットがありません" };

    public ExCharacterParameter? CharacterParameter { get; set; }

    public ExPartsParameterBase? Owner
    {
        get => owner;
        set
        {
            if (owner != null)
                PropertyChangedEventManager.RemoveHandler(owner, OnPresetChanged, nameof(ExPartsParameterBase.PsdPreset));
            owner = value;
            comboBox.StopWheelSelection();
            if (owner != null)
                PropertyChangedEventManager.AddHandler(owner, OnPresetChanged, nameof(ExPartsParameterBase.PsdPreset));
        }
    }
    ExPartsParameterBase? owner;

    public event EventHandler? BeginEdit;
    public event EventHandler? EndEdit;

    public PsdPresetSelector()
    {
        Children.Add(comboBox);
        comboBox.ItemsLoader = LoadNames;
        comboBox.Committed += Apply;
    }

    string? PsdPath => CharacterParameter?.GetPsdPath(TachieEditorHints.GetSlot(CharacterParameter, Owner));

    /// <summary>「元に戻す」などで変わったプリセットを表示する。</summary>
    void OnPresetChanged(object? sender, PropertyChangedEventArgs e) => Dispatcher.BeginInvoke(ShowCurrent);

    public void ShowCurrent() => comboBox.SelectedItem = string.IsNullOrEmpty(Owner?.PsdPreset) ? NoneItem : Owner.PsdPreset;

    IReadOnlyList<string>? LoadNames()
    {
        IReadOnlyList<string>? result = null;
        ErrorGuard.Run("PSD のプリセットの一覧を読み込めませんでした。", () =>
        {
            ShowCurrent();
            // 標準の PSD 立ち絵のプリセットと同じ並び順にする
            var names = PsdPresets.Load(PsdPath).Keys.Order().Prepend(NoneItem);
            // PSD のファイル設定から消えたプリセットでも、選んでいるものは出す
            result = [.. (Owner?.PsdPreset is { Length: > 0 } current ? names.Append(current) : names).Distinct()];
        });
        return result;
    }

    void Apply(string name) => ErrorGuard.Run("PSD のプリセットを変更できませんでした。", () =>
    {
        var value = name == NoneItem ? string.Empty : name;
        if (Owner == null || value == Owner.PsdPreset)
            return;
        EditorGuard.Edit(() => BeginEdit?.Invoke(this, EventArgs.Empty), () => Owner.PsdPreset = value, () => EndEdit?.Invoke(this, EventArgs.Empty));
    });
}
