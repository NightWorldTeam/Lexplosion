using Lexplosion.UI.WPF.Extensions;
using System;
using System.Globalization;

namespace Lexplosion.UI.WPF.Core.Converters
{
    public sealed class PositiveIntToShortStringConverter : ConverterBase<PositiveIntToShortStringConverter>
    {
        public override object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is int number)
                return Math.Max(0L, number).LongToString(culture);

            if (value is long count)
                return Math.Max(0L, count).LongToString(culture);

            return string.Empty;
        }
    }
}
