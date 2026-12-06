using Lexplosion.UI.WPF.Tools;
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

        var hoverColor = Color.FromRgb(51, 51, 51);
        var pressedColor = Color.FromRgb(77, 77, 77);
        var disabledColor = Color.FromRgb(179, 179, 179);

        if (color != Colors.Black)
        {
            var luminance = ColorTools.CalculateLuminance(color);
            Func<Color, float, Color> colorSelectorByLuminance = luminance < 140 ? ColorTools.GetLighterColor : ColorTools.GetDarkerColor;

            hoverColor = colorSelectorByLuminance(color, 10);
            pressedColor = colorSelectorByLuminance(color, 20);
            disabledColor = colorSelectorByLuminance(color, -70);
        }

        SetColorAndBrush(dictionary, "DefaultButtonBackground", color);
        SetColorAndBrush(dictionary, "DefaultButtonHoverBackground", hoverColor);
        SetColorAndBrush(dictionary, "DefaultButtonPressedBackground", pressedColor);
        SetColorAndBrush(dictionary, "DefaultButtonDisableBackground", disabledColor);

        var foreground = ColorTools.ForegroundByColor(color);
        SetColorAndBrush(dictionary, "DefaultButtonForeground", foreground);
        dictionary["BrandColorForegroundColor"] = foreground;
        dictionary["BrandColorForegroundSolidColorBrush"] = new SolidColorBrush(foreground);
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
