using System;
using System.Windows.Media;
using System.Linq;
using Lexplosion.UI.WPF.Tools;

namespace Lexplosion.UI.WPF.NWColorTools
{
    public static class Gradient
    {
        public static Color[] GenerateGradient(Color startColor, Color endColor, int length)
        {
            return ColorTools.GetIntervalColor(startColor, endColor, length).ToArray();
        }

        public static Color[] GenerateGradient(Color startColor, Color endColor, int length, bool correctToEnd = true)
        {
            if (length < 0)
                throw new ArgumentOutOfRangeException(nameof(length));

            if (length == 0)
                return Array.Empty<Color>();

            if (length == 1)
                return new[] { startColor };

            var startHSV = new HSV(new ColorModel(startColor.R, startColor.G, startColor.B));
            var endHSV = new HSV(new ColorModel(endColor.R, endColor.G, endColor.B));

            // Achromatic colors have no meaningful hue; borrow the chromatic endpoint.
            if (startHSV.Saturation == 0)
                startHSV.Hue = endHSV.Hue;
            if (endHSV.Saturation == 0)
                endHSV.Hue = startHSV.Hue;

            if (startHSV.Hue - endHSV.Hue > 180)
            {
                endHSV.Hue += 360;
            }
            else if (startHSV.Hue - endHSV.Hue < -180)
            {
                startHSV.Hue += 360;
            }

            var hues = LinearInterpolate(startHSV.Hue, endHSV.Hue, length);
            var saturations = LinearInterpolate(startHSV.Saturation, endHSV.Saturation, length);
            var values = LinearInterpolate(startHSV.Value, endHSV.Value, length);

            var colors = new Color[length];
            var HSVs = new ColorModel[length];
            for (var i = 0; i < length; i++)
            {
                HSVs[i] = new HSV(hues[i], saturations[i], values[i]).ToColorModel();
            }

            var reds = ColorModel.GetRedsFromArray(HSVs);
            var greens = ColorModel.GetGreensFromArray(HSVs);
            var blues = ColorModel.GetBluesFromArray(HSVs);

            for (var i = 0; i < length; i++)
            {
                colors[i] = Color.FromArgb((byte)Math.Round(startColor.A + (endColor.A - startColor.A) * (double)i / (length - 1)), reds[i], greens[i], blues[i]);
            }

            colors[0] = startColor;
            if (correctToEnd)
                colors[length - 1] = endColor;

            return colors;
        }

        public static double[] LinearInterpolate(double start, double end, int length)
        {
            if (length < 0)
                throw new ArgumentOutOfRangeException(nameof(length));

            var values = new double[length];
            for (int i = 0; i < length; i++)
            {
                values[i] = length <= 1 ? start : start + (end - start) * i / (length - 1);
            }

            if (length > 1)
                values[length - 1] = end;

            return values;
        }

        public static int[] LinearInterpolate(int start, int end, int length)
        {
            return LinearInterpolate((double)start, end, length).Select(value => Convert.ToInt32(Math.Round(value))).ToArray();
        }
    }
}
