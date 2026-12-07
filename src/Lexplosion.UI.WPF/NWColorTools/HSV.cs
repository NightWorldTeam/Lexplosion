using System;

namespace Lexplosion.UI.WPF.NWColorTools
{
    public class HSV
    {
        //private int _hue;
        //private double _saturation;
        // or brithness
        //private double _value;
        public double Hue { get; set; }
        public double Saturation { get; private set; }
        public double Value { get; private set; }


        #region Constructors


        public HSV(double hue, double saturation, double value)
        {
            Hue = (hue % 360 + 360) % 360;
            Saturation = Math.Max(0, Math.Min(1, saturation));
            Value = Math.Max(0, Math.Min(1, value));
        }

        public HSV(ColorModel colorModel) : this(colorModel.Hue, colorModel.Saturation, (double)colorModel.Max / 255)
        {
        }


        #endregion Constructors


        #region Public & Protected Methods


        public static HSV[] ParseArraysToHSV(int[] hues, double[] saturations, double[] values)
        {
            if (hues.Length != saturations.Length || hues.Length != values.Length)
                return new HSV[0];

            HSV[] hsvValues = new HSV[hues.Length];
            for (var i = 0; i < hues.Length; i++)
            {
                hsvValues[i] = new(hues[i], saturations[i], values[i]);
            }
            return hsvValues;
        }


        public (byte, byte, byte) ToRGBTuple()
        {
            // Hue remains publicly mutable; normalize at conversion as well as construction.
            double hue = (Hue % 360 + 360) % 360;
            double chroma = Value * Saturation;
            // intermediate value X for the second largest component of this color
            double x = chroma * (1 - Math.Abs(((double)hue / 60) % 2 - 1));
            double matchValue = Value - chroma;

            double tempR = 0;
            double tempG = 0;
            double tempB = 0;

            if (hue < 60 && hue >= 0)
            {
                tempR = chroma;
                tempG = x;
                tempB = 0;
            }
            else if (hue < 120 && hue >= 60)
            {
                tempR = x;
                tempG = chroma;
                tempB = 0;
            }
            else if (hue < 180 && hue >= 120)
            {
                tempR = 0;
                tempG = chroma;
                tempB = x;
            }
            else if (hue < 240 && hue >= 180)
            {
                tempR = 0;
                tempG = x;
                tempB = chroma;
            }
            else if (hue < 300 && hue >= 240)
            {
                tempR = x;
                tempG = 0;
                tempB = chroma;
            }
            else if (hue < 360 && hue >= 300)
            {
                tempR = chroma;
                tempG = 0;
                tempB = x;
            }

            return (Convert.ToByte((tempR + matchValue) * 255), Convert.ToByte((tempG + matchValue) * 255), Convert.ToByte((tempB + matchValue) * 255));
        }

        public ColorModel ToColorModel()
        {
            return new(ToRGBTuple());
        }


        #endregion Public & Protected Methods
    }
}
