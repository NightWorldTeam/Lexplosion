using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Media;

namespace Lexplosion.UI.WPF.Tools
{
    public static class ColorTools
    {
        public static IEnumerable<string> _colors;

        static ColorTools()
        {
            Type colorType = typeof(Colors);
            PropertyInfo[] propInfos = colorType.GetProperties(BindingFlags.Static | BindingFlags.DeclaredOnly | BindingFlags.Public);
            var colors = new string[propInfos.Length];
            for (var i = 0; i < propInfos.Length; i++)
            {
                colors[i] = propInfos[i].Name;
            }
            _colors = colors;
        }



        public static Color GetColorByHex(string hexValue)
        {
            return (Color)ColorConverter.ConvertFromString(hexValue);
        }

        /// <summary>
        /// Formats RGB as six hexadecimal digits; alpha is intentionally omitted.
        /// </summary>
        public static string GetHexByColor(Color color)
        {
            return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        }

        /// <summary>
        /// Darkens by a percentage. Negative percentages lighten instead.
        /// </summary>
        public static Color GetDarkerColor(Color color, float percentages)
        {
            return GetLighterColor(color, -percentages);
        }

        /// <summary>
        /// Moves RGB toward black or white using a signed factor in [-1, 1].
        /// Out-of-range factors saturate rather than wrapping byte channels.
        /// </summary>
        public static Color ChangeColorBrightness(Color color, float correctionFactor)
        {
            if (float.IsNaN(correctionFactor))
                throw new ArgumentOutOfRangeException(nameof(correctionFactor));

            double factor = Math.Max(-1, Math.Min(1, correctionFactor));
            var target = factor < 0 ? Colors.Black : Colors.White;
            var result = Interpolate(color, target, Math.Abs(factor));
            result.A = color.A;
            return result;
        }

        /// <summary>
        /// Changes brightness by a signed percentage while preserving alpha.
        /// Positive values approach white, negative values approach black.
        /// </summary>
        public static Color GetLighterColor(Color color, float percentages)
        {
            return ChangeColorBrightness(color, percentages / 100);
        }

        /// <summary>
        /// Returns the legacy weighted RGB brightness on a 0–255 scale.
        /// Use relative luminance for contrast calculations.
        /// </summary>
        public static float CalculateLuminance(Color color)
        {
            return (float)(0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B);
        }

        /// <summary>
        /// Returns relative luminance in linear sRGB for an opaque background.
        /// Composite translucent colors against their surface first.
        /// </summary>
        public static double CalculateRelativeLuminance(Color color)
        {
            return 0.2126 * Linearize(color.R) + 0.7152 * Linearize(color.G) + 0.0722 * Linearize(color.B);
        }

        private static double Linearize(byte channel)
        {
            double value = channel / 255d;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        /// <summary>
        /// Selects the black or white foreground with greater contrast.
        /// </summary>
        public static Color ForegroundByColor(Color color)
        {
            double luminance = CalculateRelativeLuminance(color);
            return (luminance + 0.05) / 0.05 >= 1.05 / (luminance + 0.05) ? Colors.Black : Colors.White;
        }

        /// <summary>
        /// Selects a visually balanced foreground for accent controls.
        /// Prefers white in the moderately dark, perceptually saturated range
        /// when its contrast is at least 3:1. Otherwise maximizes contrast.
        /// This UI preference is not a guarantee of WCAG AA for normal text.
        /// </summary>
        public static Color AccentForegroundByColor(Color color)
        {
            double luminance = CalculateRelativeLuminance(color);
            double whiteContrast = 1.05 / (luminance + 0.05);
            if (whiteContrast >= 3 && CalculatePerceptualLightness(color) <= 0.65)
                return Colors.White;

            return ForegroundByColor(color);
        }

        /// <summary>
        /// Computes OKLab lightness from linear sRGB. Unlike weighted RGB,
        /// this approximates perceived lightness across different hues.
        /// </summary>
        public static double CalculatePerceptualLightness(Color color)
        {
            double red = Linearize(color.R);
            double green = Linearize(color.G);
            double blue = Linearize(color.B);

            double l = Math.Pow(0.4122214708 * red + 0.5363325363 * green + 0.0514459929 * blue, 1d / 3);
            double m = Math.Pow(0.2119034982 * red + 0.6806995451 * green + 0.1073969566 * blue, 1d / 3);
            double s = Math.Pow(0.0883024619 * red + 0.2817188376 * green + 0.6299787005 * blue, 1d / 3);

            return 0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s;
        }

        /// <summary>
        /// Accepts WPF hexadecimal colors with or without a leading hash,
        /// and named WPF colors. Invalid input returns null.
        /// </summary>
        public static Color? ConvertColor(string strColor)
        {
            if (string.IsNullOrWhiteSpace(strColor))
                return null;

            string value = strColor.Trim();
            if (IsHex(value))
                return GetColorByHex(value.StartsWith("#") ? value : "#" + value);

            foreach (string name in _colors)
            {
                if (string.Equals(name, value, StringComparison.OrdinalIgnoreCase))
                    return (Color)ColorConverter.ConvertFromString(name);
            }

            return null;
        }

        /// <summary>
        /// Recognizes RGB, ARGB, RRGGBB and AARRGGBB hexadecimal notation.
        /// </summary>
        public static bool IsHex(string strHex)
        {
            if (string.IsNullOrEmpty(strHex))
                return false;

            int start = strHex[0] == '#' ? 1 : 0;
            int length = strHex.Length - start;
            if (length != 3 && length != 4 && length != 6 && length != 8)
                return false;

            for (int i = start; i < strHex.Length; i++)
            {
                char c = strHex[i];
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Interpolates all four encoded sRGB channels, including alpha.
        /// The amount is clamped to [0, 1].
        /// </summary>
        public static Color Interpolate(Color from, Color to, double amount)
        {
            if (double.IsNaN(amount))
                throw new ArgumentOutOfRangeException(nameof(amount));

            amount = Math.Max(0, Math.Min(1, amount));
            return Color.FromArgb(
                InterpolateChannel(from.A, to.A, amount),
                InterpolateChannel(from.R, to.R, amount),
                InterpolateChannel(from.G, to.G, amount),
                InterpolateChannel(from.B, to.B, amount));
        }

        private static byte InterpolateChannel(byte from, byte to, double amount)
        {
            return (byte)Math.Round(from + (to - from) * amount);
        }

        /// <summary>
        /// Returns exactly intervalCount samples, including both endpoints
        /// when at least two samples are requested. A single sample is the start.
        /// </summary>
        public static IEnumerable<Color> GetIntervalColor(Color color1, Color color2, int intervalCount = 50)
        {
            if (intervalCount < 0)
                throw new ArgumentOutOfRangeException(nameof(intervalCount));

            var colors = new Color[intervalCount];
            for (int i = 0; i < intervalCount; i++)
            {
                colors[i] = Interpolate(color1, color2, intervalCount <= 1 ? 0 : (double)i / (intervalCount - 1));
            }

            return colors;
        }

        public static Color GetColor(uint hex)
        {
            return Color.FromArgb(
                (byte)((hex >> 24) & 0xFF), // Alpha
                (byte)((hex >> 16) & 0xFF), // Red
                (byte)((hex >> 8) & 0xFF),  // Green
                (byte)(hex & 0xFF)          // Blue
            );
        }
    }
}
