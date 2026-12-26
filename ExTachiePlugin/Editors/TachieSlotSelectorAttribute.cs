using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Views.Converters;

namespace ExTachie.Editors;

/// <summary>アイテムで使う立ち絵を、キャラクターの設定に登録してあるものから選ぶ。</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class TachieSlotSelectorAttribute : PropertyEditorAttribute2, IPropertyEditorForTachieParameterAttribute
{
    object? characterParameter;

    public object? CharacterParameter { get => characterParameter; set => Set(ref characterParameter, value); }

    public override FrameworkElement Create() => EditorGuard.Create(() => new TachieSlotSelector());

    public override void SetBindings(FrameworkElement control, ItemProperty[] itemProperties) => EditorGuard.Bind(() =>
    {
        if (control is not TachieSlotSelector selector)
            return;
        var type = itemProperties[0].PropertyInfo.PropertyType;
        selector.Attach(CharacterParameter as ExCharacterParameter, type == typeof(FaceTachieSlot));
        selector.SetBinding(TachieSlotSelector.ValueProperty, ItemPropertiesBinding.Create2([.. itemProperties.Where(x => x.PropertyInfo.PropertyType == type)]));
    });

    public override void ClearBindings(FrameworkElement control) => EditorGuard.Bind(() =>
    {
        if (control is not TachieSlotSelector selector)
            return;
        BindingOperations.ClearBinding(selector, TachieSlotSelector.ValueProperty);
        selector.Attach(null, false);
    });
}

internal sealed class TachieSlotSelector : Grid, IPropertyEditorControl
{
    sealed record Choice(object Value, string Name)
    {
        public override string ToString() => Name;
    }

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(object), typeof(TachieSlotSelector),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((TachieSlotSelector)d).Refresh()));

    readonly ComboBox comboBox = new();
    ExCharacterParameter? characterParameter;
    bool isFace, isLoading;

    /// <summary><see cref="TachieSlot"/> か <see cref="FaceTachieSlot"/>。</summary>
    public object? Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    public event EventHandler? BeginEdit;
    public event EventHandler? EndEdit;

    public TachieSlotSelector()
    {
        Children.Add(comboBox);
        comboBox.SelectionChanged += (_, _) => Apply();
    }

    public void Attach(ExCharacterParameter? characterParameter, bool isFace)
    {
        if (this.characterParameter != null)
            PropertyChangedEventManager.RemoveHandler(this.characterParameter, OnTachiesChanged, nameof(ExCharacterParameter.SubTachies));
        this.characterParameter = characterParameter;
        this.isFace = isFace;
        if (characterParameter != null)
            PropertyChangedEventManager.AddHandler(characterParameter, OnTachiesChanged, nameof(ExCharacterParameter.SubTachies));
        Refresh();
    }

    void OnTachiesChanged(object? sender, PropertyChangedEventArgs e) => Dispatcher.BeginInvoke(Refresh);

    void Refresh() => ErrorGuard.RunQuiet("立ち絵の選択欄を更新できませんでした。", () =>
    {
        isLoading = true;
        try
        {
            var choices = (characterParameter?.TachieSlots ?? [TachieSlot.Main]).Select(x => new Choice(ToValue(x), GetName(x))).ToList();
            if (isFace)
                choices.Insert(0, new Choice(FaceTachieSlot.Keep, "切り替えない"));
            if (Value is { } value && choices.All(x => !x.Value.Equals(value)))
                choices.Add(new Choice(value, $"{SubTachie.GetName(value is FaceTachieSlot face ? (TachieSlot)(face - FaceTachieSlot.Main) : (TachieSlot)value)}（削除済み）"));
            comboBox.ItemsSource = choices;
            comboBox.SelectedItem = choices.Find(x => x.Value.Equals(Value));
        }
        finally
        {
            isLoading = false;
        }
    });

    object ToValue(TachieSlot slot) => isFace ? FaceTachieSlot.Main + (int)slot : slot;

    /// <summary>番号だけでは区別しにくいので、フォルダ名か PSD のファイル名を付ける。</summary>
    string GetName(TachieSlot slot)
    {
        var name = SubTachie.GetName(slot);
        if (slot == TachieSlot.Main || characterParameter?.GetTachie(slot).Path is not { Length: > 0 } path)
            return name;
        return $"{name}：{Path.GetFileName(Path.TrimEndingDirectorySeparator(path))}";
    }

    void Apply() => ErrorGuard.Run("立ち絵を変更できませんでした。", () =>
    {
        if (isLoading || comboBox.SelectedItem is not Choice choice || choice.Value.Equals(Value))
            return;
        EditorGuard.Edit(() => BeginEdit?.Invoke(this, EventArgs.Empty), () => Value = choice.Value, () => EndEdit?.Invoke(this, EventArgs.Empty));
    });
}
