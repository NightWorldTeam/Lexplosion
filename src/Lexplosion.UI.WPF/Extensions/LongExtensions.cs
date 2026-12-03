using System.Globalization;

namespace Lexplosion.UI.WPF.Extensions
{
    public static class LongExtensions
    {
        /// <summary>
        /// Formats a count using decimal thousands, millions or billions.
        /// </summary>
        public static string LongToString(this long number)
        {
            return number.LongToString(CultureInfo.CurrentCulture);
        }

        public static string LongToString(this long number, CultureInfo culture)
        {
            if (number >= 1_000_000_000)
                return (number / 1_000_000_000m).ToString("0.##", culture) + "B";

            if (number >= 1_000_000)
                return (number / 1_000_000m).ToString("0.##", culture) + "M";

            if (number >= 10_000)
                return (number / 1_000m).ToString("0.##", culture) + "k";

            return number.ToString(culture);
        }
    }
}
