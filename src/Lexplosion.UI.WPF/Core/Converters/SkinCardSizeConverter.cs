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
            return 104d;

        return Math.Max(104, Math.Min(156, width / 5 - 8));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return Binding.DoNothing;
    }
}
