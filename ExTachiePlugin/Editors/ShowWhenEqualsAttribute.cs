using System.Globalization;
using System.Windows;
using System.Windows.Data;
using YukkuriMovieMaker.ItemEditor;

namespace ExTachie.Editors;

/// <summary>
/// 指定したプロパティの値が value と等しいときだけ表示する。
/// YMM4 標準の ShowPropertyEditorWhen は enum をフラグとして比較する（値 3 なら 7・11 も一致する、値 0 は常に一致する）ため、
/// 等しいかどうかで判定するために用意した。
/// </summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false)]
internal sealed class ShowWhenEqualsAttribute(string propertyName, object value) : Attribute, ICustomVisibilityAttribute
{
    public string PropertyName { get; } = propertyName;

    public object Value { get; } = value;

    public Binding GetBinding(object item) => new(PropertyName)
    {
        Source = item,
        Converter = new EqualsToVisibilityConverter(Value),
    };

    sealed class EqualsToVisibilityConverter(object expected) : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => Equals(value, expected) ? Visibility.Visible : Visibility.Collapsed;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
