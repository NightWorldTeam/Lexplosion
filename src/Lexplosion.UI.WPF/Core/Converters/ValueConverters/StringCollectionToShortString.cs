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

                int limit = int.TryParse(parameter as string, out var count) && count > 0 ? count : 1;
                string visible = string.Join(", ", labels.Take(limit));

                if (labels.Length <= limit)
                    return visible;

                return $"{visible} + {labels.Length - limit}";
            }

            Runtime.DebugWrite("[Error] Wrong string collection format.", color: ConsoleColor.Red);

            return "wrong string collection format";
        }
    }
}
