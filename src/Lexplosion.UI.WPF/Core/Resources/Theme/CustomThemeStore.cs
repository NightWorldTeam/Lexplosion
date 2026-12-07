using Lexplosion.UI.WPF.Core.Objects;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using ThemeModel = Lexplosion.UI.WPF.Core.Objects.Theme;

namespace Lexplosion.UI.WPF.Core.Resources.Theme;

/// <summary>
/// Loads and saves data-only themes without evaluating user-supplied XAML.
/// </summary>
public sealed class CustomThemeStore(string directory)
{
    private readonly string _directory = directory;

    private static readonly Dictionary<string, string> BaseThemes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Open Space"] = "DarkColorTheme.xaml",
        ["Light Punch"] = "LightColorTheme.xaml",
        ["Old Lexplosion"] = "BrownColorTheme.xaml"
    };

    internal static IReadOnlyList<string> PaletteKeys { get; } = Array.AsReadOnly(new[]
    {
        "Primary", "Secondary", "Separate", "Activity", "PrimaryForeground", "SecondaryForeground", "LatestForeground",
        "Error", "ScrollBarThumb", "CheckBoxMark", "ImportCancel", "ImportSuccess", "Online", "Offline", "DoNotDisturb"
    });

    internal static IEnumerable<string> BaseThemeNames => BaseThemes.Keys;

    public string DirectoryPath => _directory;

    /// <summary>
    /// Creates an independent draft from an installed theme without inheriting its file path
    /// or a local runtime accent override.
    /// </summary>
    public static CustomThemeDefinition CreatePaletteDraft(ThemeModel source)
    {
        var definition = source.CustomDefinition;
        return new CustomThemeDefinition
        {
            Name = "Preview",
            BaseTheme = definition?.BaseTheme ?? source.Name,
            AccentForeground = definition?.AccentForeground,
            Colors = definition == null ? new Dictionary<string, string>() : new Dictionary<string, string>(definition.Colors)
        };
    }

    /// <summary>
    /// Reuses an unchanged theme during a directory rescan.
    /// </summary>
    public ThemeModel Load(string path, ThemeModel previous = null)
    {
        if (new FileInfo(path).Length > 65536)
            throw new InvalidDataException("Theme file is too large.");

        var content = File.ReadAllText(path);
        var definition = content.TrimStart().StartsWith("{", StringComparison.Ordinal)
            ? JsonConvert.DeserializeObject<CustomThemeDefinition>(content)
            : ThemeToml.Parse(content);
        if (previous?.CustomThemePath != null && string.Equals(Path.GetFullPath(path), Path.GetFullPath(previous.CustomThemePath), StringComparison.OrdinalIgnoreCase) &&
            SameDefinition(previous.CustomDefinition, definition))
            return previous;

        var theme = Create(definition);
        theme.CustomThemePath = path;
        return theme;
    }

    private static bool SameDefinition(CustomThemeDefinition left, CustomThemeDefinition right)
    {
        if (left == null || right == null || left.Version != right.Version || left.Name != right.Name ||
            left.BaseTheme != right.BaseTheme || !SameAccentForeground(left.AccentForeground, right.AccentForeground) || right.Colors == null || left.Colors.Count != right.Colors.Count)
            return false;

        foreach (var entry in left.Colors)
        {
            if (!right.Colors.TryGetValue(entry.Key, out var value) || entry.Value != value)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Compares normalized preferences so shorthand HEX and legacy mode names
    /// do not make an unchanged imported file appear externally modified.
    /// </summary>
    private static bool SameAccentForeground(string left, string right)
    {
        return ThemeResources.TryParseAccentForeground(left, out var leftColor) &&
            ThemeResources.TryParseAccentForeground(right, out var rightColor) &&
            leftColor == rightColor;
    }

    /// <summary>
    /// Creates an independent dictionary and preserves resources not overridden by the theme.
    /// </summary>
    public ThemeModel Create(CustomThemeDefinition definition)
    {
        if (definition == null || definition.Version != 1 || string.IsNullOrWhiteSpace(definition.Name) ||
            definition.Name.Length > 80 || definition.Colors == null || definition.BaseTheme == null ||
            !BaseThemes.TryGetValue(definition.BaseTheme, out var file))
            throw new InvalidDataException("Invalid custom theme definition.");

        if (BaseThemes.ContainsKey(definition.Name) || definition.Name != definition.Name.Trim())
            throw new InvalidDataException("Invalid custom theme name.");

        var dictionary = new ResourceDictionary
        {
            Source = new Uri(ThemeModel.DefaultThemesResourcePath + file)
        };

        foreach (var entry in definition.Colors)
        {
            if (!PaletteKeys.Contains(entry.Key) || !ActivityColor.TryCreateColor(entry.Value, out var color))
                throw new InvalidDataException("Invalid theme color: " + entry.Key);

            dictionary[entry.Key + "Color"] = color.Brush.Color;
            dictionary[entry.Key + "SolidColorBrush"] = new SolidColorBrush(color.Brush.Color);
        }

        // Validate before constructing the theme so invalid overrides cannot reach live resources.
        if (!ThemeResources.TryParseAccentForeground(definition.AccentForeground, out var foreground))
            throw new InvalidDataException("Invalid accent foreground.");

        if (foreground.HasValue)
            dictionary["AccentForegroundPreference"] = foreground.Value;
        dictionary["__Name"] = definition.Name;
        var snapshot = new CustomThemeDefinition
        {
            Version = definition.Version,
            Name = definition.Name,
            BaseTheme = definition.BaseTheme,
            AccentForeground = foreground?.ToString(),
            Colors = new Dictionary<string, string>(definition.Colors, StringComparer.Ordinal)
        };

        return new ThemeModel(dictionary) { CustomDefinition = snapshot };
    }

    /// <summary>
    /// Exports the original theme definition as TOML without including local accent overrides.
    /// </summary>
    public void Export(ThemeModel theme, string path)
    {
        if (theme?.CustomDefinition == null)
            throw new InvalidDataException("Only custom themes can be exported.");

        File.WriteAllText(path, ThemeToml.Serialize(theme.CustomDefinition));
    }

    /// <summary>
    /// Replaces an installed theme only if its original definition is still present on disk.
    /// </summary>
    public ThemeModel Update(ThemeModel theme, CustomThemeDefinition definition)
    {
        var path = GetInstalledPath(theme);
        if (!ReferenceEquals(Load(path, theme), theme))
            throw new InvalidDataException("The theme file was changed outside the editor.");

        var updated = Create(definition);
        WriteTheme(updated, path, replace: true);
        return updated;
    }

    /// <summary>
    /// Removes only a custom theme file located directly in the managed directory.
    /// </summary>
    public void Delete(ThemeModel theme)
    {
        File.Delete(GetInstalledPath(theme));
    }

    private string GetInstalledPath(ThemeModel theme)
    {
        if (theme?.CustomDefinition == null || string.IsNullOrEmpty(theme.CustomThemePath))
            throw new InvalidDataException("Only installed custom themes can be deleted.");

        var path = Path.GetFullPath(theme.CustomThemePath);
        var directory = Path.GetFullPath(_directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!string.Equals(Path.GetDirectoryName(path), directory, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Path.GetExtension(path), ".lexTheme", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Theme file is outside the managed directory.");

        return path;
    }

    /// <summary>
    /// Creates a disabled watcher for theme files; the caller attaches handlers before enabling it.
    /// </summary>
    public FileSystemWatcher Watch()
    {
        Directory.CreateDirectory(_directory);
        return new FileSystemWatcher(_directory, "*.lexTheme")
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size
        };
    }

    public IEnumerable<string> EnumerateFiles()
    {
        return Directory.Exists(_directory) ? Directory.GetFiles(_directory, "*.lexTheme") : Array.Empty<string>();
    }

    /// <summary>
    /// Saves a validated theme using a generated filename rather than a user-controlled path.
    /// </summary>
    public ThemeModel Save(CustomThemeDefinition definition)
    {
        var theme = Create(definition);
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, Guid.NewGuid().ToString("N") + ".lexTheme");
        WriteTheme(theme, path, replace: false);
        return theme;
    }

    /// <summary>
    /// Publishes a complete theme file and removes temporary data on failure.
    /// New files must not overwrite an existing theme.
    /// </summary>
    private static void WriteTheme(ThemeModel theme, string path, bool replace)
    {
        var temporaryPath = replace ? path + "." + Guid.NewGuid().ToString("N") + ".tmp" : path + ".tmp";
        try
        {
            File.WriteAllText(temporaryPath, ThemeToml.Serialize(theme.CustomDefinition));
            if (replace)
                File.Replace(temporaryPath, path, null);
            else
                File.Move(temporaryPath, path);

            theme.CustomThemePath = path;
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }
}
