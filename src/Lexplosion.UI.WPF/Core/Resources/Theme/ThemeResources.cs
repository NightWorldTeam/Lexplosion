using System;
using System.Windows;
using System.Windows.Media;

namespace Lexplosion.UI.WPF.Core.Resources.Theme;

/// <summary>
/// Materializes semantic component brushes from the palette of an individual theme.
/// </summary>
public static class ThemeResources
{
    /// <summary>
    /// Populates shared component brushes without cross-dictionary resource lookup.
    /// </summary>
    public static void ApplyPalette(ResourceDictionary dictionary)
    {
        SetBrushes(dictionary, (Color)dictionary["SeparateColor"],
            "PageItemSeparatorSolidColorBrush",
            "LeftPanelItemsSeparateSolidColorBrush",
            "ServerFormBorderSolidColorBrush",
            "ServerFormTagSolidColorBrush",
            "TextBoxBorderSolidColorBrush",
            "ConfirmAlertBorderSolidColorBrush",
            "FriendBorderSolidColorBrush",
            "LanguageSelectorBorderSolidColorBrush",
            "LanguageSelectorUnselectedBorderSolidColorBrush",
            "InstancesFilterBorderSolidColorBrush");

        SetBrushes(dictionary, (Color)dictionary["PrimaryColor"],
            "LeftPanelSolidColorBrush",
            "InstanceFormSolidColorBrush",
            "TextBoxSolidColorBrush",
            "FriendSolidColorBrush",
            "LanguageSelectorSolidColorBrush",
            "InstancesFilterSolidColorBrush");

        SetBrushes(dictionary, (Color)dictionary["PrimaryForegroundColor"],
            "TextBoxForegroundSolidColorBrush");

        SetBrushes(dictionary, (Color)dictionary["SecondaryForegroundColor"],
            "TextBoxPlaceholderSolidColorBrush");

        ApplyAccent(dictionary, (Color)dictionary["ActivityColor"]);
    }

    /// <summary>
    /// Updates accent-dependent brushes and generated button states.
    /// </summary>
    public static void ApplyAccent(ResourceDictionary dictionary, Color color)
    {
        dictionary["ActivityColor"] = color;
        dictionary["ActivitySolidColorBrush"] = new SolidColorBrush(color);

        SetBrushes(dictionary, color,
            "TextBoxCaretSolidColorBrush",
            "TextBoxSelectionSolidColorBrush",
            "TextBoxFocusedSolidColorBrush",
            "LanguageSelectorSelectedSolidColorBrush",
            "InGameSolidColorBrush");

        var focusBrush = new SolidColorBrush(color) { Opacity = 0.4 };
        dictionary["KeyboardNavigationSolidColorBrush"] = focusBrush;

        var surface = (Color)dictionary["PrimaryColor"];

        // Use the text contrast to choose the direction of interaction feedback.
        // Interpolation toward white or black also works for pure black and white,
        // unlike multiplying the original RGB channels by a percentage.
        var foreground = GetContrastingForeground(Composite(color, surface));
        var target = foreground == Colors.White ? Colors.White : Colors.Black;
        target = GetInteractionTarget(color, surface, foreground, target);
        var hoverColor = Mix(color, target, 0.10);
        var pressedColor = Mix(color, target, 0.20);

        // Disabled is a muted accent on the current theme surface, not an inverse
        // hover operation. A signed brightness factor could turn bright accents
        // into saturated neon colors and dark accents into nearly black ones.
        var disabledColor = Mix(surface, Composite(color, surface), 0.45);

        SetColorAndBrush(dictionary, "DefaultButtonBackground", color);
        SetColorAndBrush(dictionary, "DefaultButtonHoverBackground", hoverColor);
        SetColorAndBrush(dictionary, "DefaultButtonPressedBackground", pressedColor);
        SetColorAndBrush(dictionary, "DefaultButtonDisableBackground", disabledColor);

        SetColorAndBrush(dictionary, "DefaultButtonForeground", foreground);
        dictionary["BrandColorForegroundColor"] = foreground;
        dictionary["BrandColorForegroundSolidColorBrush"] = new SolidColorBrush(foreground);
    }

    /// <summary>
    /// Interpolates encoded sRGB channels for UI state colors. Keeps the source
    /// alpha so translucent custom accents retain their transparency.
    /// </summary>
    private static Color Mix(Color from, Color to, double amount)
    {
        return Color.FromArgb(from.A,
            (byte)Math.Round(from.R + (to.R - from.R) * amount),
            (byte)Math.Round(from.G + (to.G - from.G) * amount),
            (byte)Math.Round(from.B + (to.B - from.B) * amount));
    }

    /// <summary>
    /// Resolves a translucent accent against its theme surface for contrast and
    /// disabled-state calculations without changing the stored accent.
    /// </summary>
    private static Color Composite(Color color, Color surface)
    {
        return Mix(Color.FromRgb(surface.R, surface.G, surface.B), color, color.A / 255d);
    }

    /// <summary>
    /// Selects black or white using relative luminance in linear sRGB.
    /// The contrast crossover is where both colors have the same ratio.
    /// </summary>
    private static Color GetContrastingForeground(Color color)
    {
        double luminance = 0.2126 * Linearize(color.R) + 0.7152 * Linearize(color.G) + 0.0722 * Linearize(color.B);
        return (luminance + 0.05) / 0.05 >= 1.05 / (luminance + 0.05) ? Colors.Black : Colors.White;
    }

    /// <summary>
    /// Preserves readable text during interaction. If the usual direction
    /// would reduce contrast below 4.5:1, use the opposite direction instead.
    /// </summary>
    private static Color GetInteractionTarget(Color color, Color surface, Color foreground, Color target)
    {
        var candidate = Mix(color, target, 0.20);
        var effective = Composite(candidate, surface);
        double luminance = 0.2126 * Linearize(effective.R) + 0.7152 * Linearize(effective.G) + 0.0722 * Linearize(effective.B);
        double contrast = foreground == Colors.White ? 1.05 / (luminance + 0.05) : (luminance + 0.05) / 0.05;
        if (contrast >= 4.5)
            return target;

        return foreground == Colors.White ? Colors.Black : Colors.White;
    }

    private static double Linearize(byte channel)
    {
        double value = channel / 255d;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    private static void SetColorAndBrush(ResourceDictionary dictionary, string name, Color color)
    {
        dictionary[name + "Color"] = color;
        dictionary[name + "ColorBrush"] = new SolidColorBrush(color);
    }

    private static void SetBrushes(ResourceDictionary dictionary, Color color, params string[] keys)
    {
        foreach (var key in keys)
        {
            dictionary[key] = new SolidColorBrush(color);
        }
    }
}
