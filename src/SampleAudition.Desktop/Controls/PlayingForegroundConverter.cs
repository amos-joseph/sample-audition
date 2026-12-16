using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace SampleAudition.Desktop.Controls;

/// <summary>
/// Row text colour: <see cref="PlayingBrush"/> while the row's sample plays, otherwise the brush passed
/// as the second value (the grid's own foreground). Returning "unset" instead would leave rows with no
/// foreground at all, so every row gets an explicit brush.
/// </summary>
public sealed class PlayingForegroundConverter : IMultiValueConverter
{
    public IBrush? PlayingBrush { get; set; }

    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture) =>
        values is [true, _] ? PlayingBrush : values.Count > 1 ? values[1] as IBrush : null;
}
