using System;
using System.Globalization;
using System.Windows.Data;

namespace Lexplosion.UI.WPF.Core.Converters;

/// <summary>
/// Fits three wardrobe cards in the viewport with two 12-DIP gaps.
/// </summary>
public sealed class SkinCardSizeConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not double width || double.IsNaN(width) || double.IsInfinity(width))
            width = 0;

        if (parameter is string mode && mode == "Preview")
            return Math.Max(1, width * 1.18);

        // Only two gaps are needed: no trailing margin after the third card.
        return Math.Max(1, Math.Floor((width - 24) / 3));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return Binding.DoNothing;
    }
}
