using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Data;
using YukkuriMovieMaker.ItemEditor;

namespace ExTachie.Editors;

internal enum TachieFormat
{
    /// <summary>動く立ち絵のフォルダ。</summary>
    Folder,
    Psd,
}

/// <summary>
/// 設定欄で編集している立ち絵の形式。キャラクターの設定は表示条件の属性には渡されないので、
/// 渡されるエディターが <see cref="Attach"/> で知らせる。
/// </summary>
internal sealed class TachieFormatState : INotifyPropertyChanged
{
    static readonly ConditionalWeakTable<ExPartsParameterBase, TachieFormatState> states = [];

    readonly WeakReference<ExPartsParameterBase> owner;
    ExCharacterParameter? characterParameter;

    public TachieFormat Format { get; private set; }

    public event PropertyChangedEventHandler? PropertyChanged;

    TachieFormatState(ExPartsParameterBase owner)
    {
        this.owner = new(owner);
        PropertyChangedEventManager.AddHandler(owner, OnSourceChanged, nameof(ExPartsParameterBase.EditorTachieSlot));
    }

    public static TachieFormatState For(ExPartsParameterBase owner) => states.GetValue(owner, x => new TachieFormatState(x));

    public static void Attach(ExPartsParameterBase? owner, ExCharacterParameter? characterParameter)
    {
        if (owner == null || characterParameter == null)
            return;
        var state = For(owner);
        if (!ReferenceEquals(state.characterParameter, characterParameter))
        {
            if (state.characterParameter != null)
                PropertyChangedEventManager.RemoveHandler(state.characterParameter, state.OnSourceChanged, string.Empty);
            state.characterParameter = characterParameter;
            PropertyChangedEventManager.AddHandler(characterParameter, state.OnSourceChanged, string.Empty);
        }
        state.Update();
    }

    void OnSourceChanged(object? sender, PropertyChangedEventArgs e) => Update();

    void Update()
    {
        if (characterParameter == null || !owner.TryGetTarget(out var parameter))
            return;
        var slot = TachieEditorHints.GetSlot(characterParameter, parameter);
        var format = characterParameter.GetTachie(slot).Kind == SubTachieKind.Psd ? TachieFormat.Psd : TachieFormat.Folder;
        if (Format == format)
            return;
        Format = format;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Format)));
    }
}

/// <summary>
/// 編集している立ち絵がその形式のときだけ表示する。
/// propertyName を指定すると、そのプロパティの値が value と等しいことも条件に加える。
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class ShowForTachieAttribute(TachieFormat format, string? propertyName = null, object? value = null) : Attribute, ICustomVisibilityAttribute
{
    public Binding GetBinding(object item)
        => new(nameof(Condition.Visibility)) { Source = new Condition(item as ExPartsParameterBase, format, propertyName, value), Mode = BindingMode.OneWay };

    sealed class Condition : INotifyPropertyChanged
    {
        readonly ExPartsParameterBase? owner;
        readonly TachieFormatState? state;
        readonly TachieFormat format;
        readonly string? propertyName;
        readonly object? value;

        public event PropertyChangedEventHandler? PropertyChanged;

        public Condition(ExPartsParameterBase? owner, TachieFormat format, string? propertyName, object? value)
        {
            this.owner = owner;
            this.format = format;
            this.propertyName = propertyName;
            this.value = value;
            if (owner == null)
                return;
            state = TachieFormatState.For(owner);
            PropertyChangedEventManager.AddHandler(state, OnChanged, string.Empty);
            if (propertyName != null)
                PropertyChangedEventManager.AddHandler(owner, OnChanged, propertyName);
        }

        void OnChanged(object? sender, PropertyChangedEventArgs e) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Visibility)));

        public Visibility Visibility
            => owner == null || state == null
                || (state.Format == format && (propertyName == null || Equals(owner.GetType().GetProperty(propertyName)?.GetValue(owner), value)))
                ? Visibility.Visible
                : Visibility.Collapsed;
    }
}
