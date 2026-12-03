using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Lexplosion.UI.WPF.Core.Converters
{
    internal class StringCollectionToShortString : ConverterBase<StringCollectionToShortString>
    {
        // TODO: Need to know scalling coef;
        public override object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null) 
            {
                return string.Empty;
            }

            if (value is IEnumerable<string> items) 
            {
                var labels = items.Where(item => !string.IsNullOrWhiteSpace(item)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (labels.Length == 0)
                    return string.Empty;

                if (labels.Length == 1)
                    return labels[0];

                return $"{labels[0]} + {labels.Length - 1}";
            }

            Runtime.DebugWrite("[Error] Wrong string collection format.", color: ConsoleColor.Red);

            return "wrong string collection format";
        }
    }
}
