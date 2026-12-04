using System;
using System.Globalization;
using System.Windows.Data;

namespace Lexplosion.UI.WPF.Core.Converters;

/// <summary>
/// Fits theme previews into equal columns, allowing them to shrink slightly before wrapping.
/// </summary>
public sealed class ThemeColumnsConverter : IValueConverter
{
    private const double MinimumColumnWidth = 180;

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not double width || double.IsNaN(width) || double.IsInfinity(width) || width <= 0)
            return 1;

        var columnWidth = MinimumColumnWidth;
        if (parameter is string text && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var requestedWidth) && requestedWidth > 0 && !double.IsInfinity(requestedWidth))
            columnWidth = requestedWidth;

        return Math.Max(1, (int)(width / columnWidth));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return Binding.DoNothing;
    }
}
