using System;
using System.Globalization;
using System.Windows.Data;

namespace Lexplosion.UI.WPF.Core.Converters;

/// <summary>
/// Keeps wardrobe cards compact in a small viewport and grows them gradually in larger windows.
/// </summary>
public sealed class SkinCardSizeConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not double width || double.IsNaN(width) || double.IsInfinity(width))
            width = 0;

        if (parameter is string mode && mode == "Preview")
            return Math.Max(144, width * 1.18);

        return Math.Max(124, Math.Min(184, width / 4 - 10));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return Binding.DoNothing;
    }
}
