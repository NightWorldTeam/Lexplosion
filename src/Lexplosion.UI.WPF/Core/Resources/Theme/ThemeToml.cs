using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Lexplosion.UI.WPF.Core.Resources.Theme;

/// <summary>
/// Reads the small TOML subset used by theme files: root metadata, a Colors table,
/// single-line quoted strings, decimal versions and comments.
/// </summary>
internal static class ThemeToml
{
    private static readonly Regex Assignment = new(@"^([A-Za-z0-9_-]+)[ \t]*=[ \t]*(?:""((?:[^""\\\x00-\x08\x0A-\x1F\x7F]|\\(?:[""\\btnfr]|u[0-9A-Fa-f]{4}))*)""|'([^'\x00-\x08\x0A-\x1F\x7F]*)'|([0-9]+))[ \t]*(?:#.*)?$", RegexOptions.CultureInvariant);
    private static readonly Regex ColorsTable = new(@"^\[[ \t]*Colors[ \t]*\][ \t]*(?:#.*)?$", RegexOptions.CultureInvariant);

    public static CustomThemeDefinition Parse(string content)
    {
        var definition = new CustomThemeDefinition();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var inColors = false;
        var lineNumber = 0;

        using var reader = new StringReader(content);
        string line;
        while ((line = reader.ReadLine()) != null)
        {
            lineNumber++;
            line = line.Trim(' ', '\t');

            if (line.Length == 0 || line[0] == '#')
                continue;

            if (ColorsTable.IsMatch(line) && !inColors)
            {
                inColors = true;
                keys.Clear();
                continue;
            }

            var match = Assignment.Match(line);
            if (!match.Success || !keys.Add(match.Groups[1].Value))
                throw InvalidLine(lineNumber);

            var key = match.Groups[1].Value;
            if (!inColors && key == "Version" && match.Groups[4].Success)
            {
                if (!int.TryParse(match.Groups[4].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var version))
                    throw InvalidLine(lineNumber);

                definition.Version = version;
                continue;
            }

            if (match.Groups[4].Success)
                throw InvalidLine(lineNumber);

            var value = match.Groups[2].Success
                ? JsonConvert.DeserializeObject<string>("\"" + match.Groups[2].Value + "\"")
                : match.Groups[3].Value;

            if (inColors)
            {
                definition.Colors.Add(key, value);
            }
            else
            {
                switch (key)
                {
                    case "Name":
                        definition.Name = value;
                        break;
                    case "BaseTheme":
                        definition.BaseTheme = value;
                        break;
                    case "AccentForeground":
                        definition.AccentForeground = value;
                        break;
                    default:
                        throw InvalidLine(lineNumber);
                }
            }
        }

        return definition;
    }

    public static string Serialize(CustomThemeDefinition definition)
    {
        var builder = new StringBuilder();
        builder.AppendLine("Version = " + definition.Version.ToString(CultureInfo.InvariantCulture));
        builder.AppendLine("Name = " + Quote(definition.Name));
        builder.AppendLine("BaseTheme = " + Quote(definition.BaseTheme));
        if (!string.IsNullOrEmpty(definition.AccentForeground) && definition.AccentForeground != "Auto")
            builder.AppendLine("AccentForeground = " + Quote(definition.AccentForeground));
        builder.AppendLine();
        builder.AppendLine("[Colors]");

        foreach (var entry in definition.Colors)
        {
            builder.AppendLine(entry.Key + " = " + Quote(entry.Value));
        }

        return builder.ToString();
    }

    private static string Quote(string value)
    {
        return JsonConvert.ToString(value).Replace("\u007f", "\\u007f");
    }

    private static InvalidDataException InvalidLine(int lineNumber)
    {
        return new InvalidDataException("Invalid TOML theme at line " + lineNumber + ".");
    }
}
