using System.Windows.Media;
using Lexplosion.UI.WPF.NWColorTools;

namespace Lexplosion.UI.WPF.Core.Resources.Theme;

public enum ThemeColorFamily
{
    All,
    Red,
    Orange,
    Brown,
    Yellow,
    Lime,
    Green,
    Turquoise,
    Blue,
    Purple,
    Pink,
    Neutral
}

/// <summary>
/// Groups palette colors by hue, treating low-chroma colors as neutral
/// and muted or dark warm colors as brown instead of orange or yellow.
/// </summary>
public static class ThemePaletteFilter
{
    public static ThemeColorFamily Classify(Color color)
    {
        var model = new ColorModel(color.R, color.G, color.B);
        var hsv = new HSV(model);

        if (color.A < 32 || model.Max < 18 || model.Max - model.Min < 9 || hsv.Saturation < 0.10)
            return ThemeColorFamily.Neutral;

        var hue = hsv.Hue;

        if (hue < 15 || hue >= 345)
            return ThemeColorFamily.Red;

        if (hue < 55 && (hsv.Value < 0.65 || (hsv.Value < 0.85 && hsv.Saturation < 0.5)))
            return ThemeColorFamily.Brown;

        if (hue < 45)
            return ThemeColorFamily.Orange;

        if (hue < 70)
            return ThemeColorFamily.Yellow;

        if (hue < 95)
            return ThemeColorFamily.Lime;

        if (hue < 160)
            return ThemeColorFamily.Green;

        if (hue < 195)
            return ThemeColorFamily.Turquoise;

        if (hue < 255)
            return ThemeColorFamily.Blue;

        if (hue < 295)
            return ThemeColorFamily.Purple;

        return ThemeColorFamily.Pink;
    }
}
