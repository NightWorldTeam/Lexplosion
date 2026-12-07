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
    /// Optional opaque HEX color for accent text and icons.
    /// Missing values preserve automatic contrast for older themes.
    /// </summary>
    public string AccentForeground { get; set; }
    public Dictionary<string, string> Colors { get; set; } = new();
}
