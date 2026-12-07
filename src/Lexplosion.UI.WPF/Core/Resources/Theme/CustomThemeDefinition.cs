using System.Collections.Generic;

namespace Lexplosion.UI.WPF.Core.Resources.Theme;

/// <summary>
/// Versioned data-only format for a theme derived from a built-in palette.
/// </summary>
public sealed class CustomThemeDefinition
{
    public int Version { get; set; } = 1;
    public string Name { get; set; }
    public string BaseTheme { get; set; } = "Open Space";
    /// <summary>
    /// Optional accent content color: Auto, Light, Dark or an opaque HEX color.
    /// Missing values preserve automatic contrast for older themes.
    /// </summary>
    public string AccentForeground { get; set; } = "Auto";
    public Dictionary<string, string> Colors { get; set; } = new();
}
