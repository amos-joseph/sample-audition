using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;

namespace SampleAudition.Desktop.Controls;

/// <summary>
/// Maps a bool to <see cref="TrueValue"/> or <see cref="FalseValue"/>. A value left unset means
/// "don't override", so e.g. a row's normal foreground still comes from the theme.
/// </summary>
public sealed class BoolToValueConverter : IValueConverter
{
    public object? TrueValue { get; set; } = AvaloniaProperty.UnsetValue;
    public object? FalseValue { get; set; } = AvaloniaProperty.UnsetValue;

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? TrueValue : FalseValue;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
