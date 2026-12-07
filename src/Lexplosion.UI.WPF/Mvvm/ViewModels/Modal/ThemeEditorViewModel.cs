using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Data;
using System.IO;
using System.Linq;
using System.Windows.Input;
using System.Windows.Media;
using Lexplosion.UI.WPF.Commands;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Objects;
using Lexplosion.UI.WPF.Core.Resources.Theme;
using Lexplosion.UI.WPF.Core.Services;
using Newtonsoft.Json;

namespace Lexplosion.UI.WPF.Mvvm.ViewModels.Modal;

/// <summary>
/// Holds a private draft palette. Neither the installed definition nor the selected theme
/// is mutated until the user explicitly saves the draft.
/// </summary>
public sealed class ThemeEditorViewModel : ViewModelBase
{
    private readonly AppCore _appCore;
    private readonly AppColorThemeService _themeService;
    private readonly CustomThemeStore _store;
    private readonly Theme _original;
    private readonly Action<bool> _close;
    private readonly Action<Theme> _preview;
    private bool _loadingPalette;
    private readonly Dictionary<string, CustomThemeDefinition> _baseThemes;

    public IEnumerable<string> BaseThemes => _baseThemes.Keys;
    public BulkObservableCollection<ThemeColorEntry> Colors { get; } = new();
    public ICollectionView GroupedColors { get; }
    public IEnumerable<ActivityColor> PaletteColors => _themeService.Colors;

    private string _themeName;
    public string ThemeName
    {
        get => _themeName; set
        {
            if (RaiseAndSetIfChanged(ref _themeName, value))
            {
                Error = null;
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    private string _baseTheme;
    public string BaseTheme
    {
        get => _baseTheme; set
        {
            if (value != null && _baseThemes.ContainsKey(value) && RaiseAndSetIfChanged(ref _baseTheme, value))
                LoadPalette();
        }
    }

    private bool _automaticAccentForeground = true;
    public bool AutomaticAccentForeground
    {
        get => _automaticAccentForeground;
        set
        {
            if (!RaiseAndSetIfChanged(ref _automaticAccentForeground, value))
                return;

            // Seed the manual picker from the current automatic result on first use.
            if (!value && !_loadingPalette && !_hasManualAccentForeground && PreviewTheme != null)
                AccentForegroundColor = (Color)PreviewTheme.ResourceDictionary["BrandColorForegroundColor"];

            OnPropertyChanged(nameof(IsCustomAccentForeground));
            if (!_loadingPalette)
                RefreshPreview();
        }
    }

    public bool IsCustomAccentForeground => !AutomaticAccentForeground;

    private bool _hasManualAccentForeground;
    private Color _accentForegroundColor = System.Windows.Media.Colors.White;
    public Color AccentForegroundColor
    {
        get => _accentForegroundColor;
        set
        {
            // The preference is an opaque text/icon color, not an overlay.
            value.A = 255;
            if (!_loadingPalette)
                _hasManualAccentForeground = true;

            if (RaiseAndSetIfChanged(ref _accentForegroundColor, value) && !_loadingPalette && !AutomaticAccentForeground)
                RefreshPreview();
        }
    }

    private Theme _previewTheme;
    public Theme PreviewTheme
    {
        get => _previewTheme;
        private set => RaiseAndSetIfChanged(ref _previewTheme, value);
    }

    private string _error;
    public string Error
    {
        get => _error;
        private set => RaiseAndSetIfChanged(ref _error, value);
    }

    private RelayCommand _saveCommand;
    public ICommand SaveCommand => RelayCommand.GetCommand(ref _saveCommand, Save, _ => CanSave());

    private RelayCommand _cancelCommand;
    public ICommand CancelCommand => RelayCommand.GetCommand(ref _cancelCommand, () => _close(false));

    private RelayCommand _previewCommand;
    public ICommand PreviewCommand => RelayCommand.GetCommand(ref _previewCommand, () => _preview(_store.Create(BuildDefinition(true))), _ => !_themeService.IsPreviewActive);

    public ThemeEditorViewModel(AppCore appCore, Theme source, bool duplicate, Action<bool> close, Action<Theme> preview)
    {
        _appCore = appCore;
        _themeService = appCore.Settings.ThemeService;
        _store = new CustomThemeStore(_themeService.ThemesDirectory);
        _original = duplicate ? null : source;
        _close = close;
        _preview = preview;

        _baseThemes = _themeService.Themes
            .Where(theme => theme.CustomDefinition != null || CustomThemeStore.BaseThemeNames.Contains(theme.Name))
            .ToDictionary(theme => theme.Name, CustomThemeStore.CreatePaletteDraft, StringComparer.OrdinalIgnoreCase);
        _baseTheme = source != null && _baseThemes.ContainsKey(source.Name) ? source.Name : "Open Space";

        _themeName = _original?.Name ?? GetAvailableName(source == null
            ? (string)_appCore.Resources["ThemeNewName"]
            : source.Name + " (" + _appCore.Resources["ThemeCopySuffix"] + ")");

        GroupedColors = CollectionViewSource.GetDefaultView(Colors);
        GroupedColors.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ThemeColorEntry.Group)));
        LoadPalette();
    }

    private string GetAvailableName(string name)
    {
        if (name.Length > 70)
            name = name.Substring(0, 70).TrimEnd();

        var candidate = name;
        int index = 2;

        while (_themeService.Themes.Any(theme => string.Equals(theme.Name, candidate, StringComparison.OrdinalIgnoreCase)))
        {
            candidate = name + " (" + index++ + ")";
        }

        return candidate;
    }

    private bool CanSave()
    {
        var name = ThemeName?.Trim();
        return !string.IsNullOrWhiteSpace(name) && name.Length <= 80 &&
            !_themeService.Themes.Any(theme => !ReferenceEquals(theme, _original) && string.Equals(theme.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Copies the selected base palette into the draft and uses it as the per-color reset source.
    /// </summary>
    private void LoadPalette()
    {
        var theme = _store.Create(_baseThemes[BaseTheme]);

        _loadingPalette = true;
        try
        {
            string preference = _baseThemes[BaseTheme].AccentForeground;
            ThemeResources.TryParseAccentForeground(preference, out var foreground);
            _hasManualAccentForeground = foreground.HasValue;
            AutomaticAccentForeground = !foreground.HasValue;
            AccentForegroundColor = foreground ?? (Color)theme.ResourceDictionary["BrandColorForegroundColor"];

            var entries = new List<ThemeColorEntry>();
            foreach (var entry in Colors)
            {
                entry.PropertyChanged -= OnColorChanged;
            }

            foreach (var key in CustomThemeStore.PaletteKeys)
            {
                var groupKey = key switch
                {
                    "Primary" or "Secondary" or "Separate" or "Activity" => "ThemeGroupSurfaces",
                    "PrimaryForeground" or "SecondaryForeground" or "LatestForeground" => "ThemeGroupText",
                    "ScrollBarThumb" or "CheckBoxMark" => "ThemeGroupControls",
                    _ => "ThemeGroupStatuses"
                };

                var resourceKey = key + "Color";
                var color = (Color)theme.ResourceDictionary[resourceKey];
                var entry = new ThemeColorEntry(key, (string)_appCore.Resources["ThemeColor" + key], (string)_appCore.Resources[groupKey], color, color);
                entry.PropertyChanged += OnColorChanged;
                entries.Add(entry);
            }

            Colors.ReplaceAll(entries);
        }
        finally
        {
            _loadingPalette = false;
        }

        RefreshPreview();
    }

    private void OnColorChanged(object sender, PropertyChangedEventArgs e)
    {
        if (!_loadingPalette && e.PropertyName == nameof(ThemeColorEntry.Value))
            RefreshPreview();
    }

    private CustomThemeDefinition BuildDefinition(bool preview = false)
    {
        return new CustomThemeDefinition
        {
            Name = preview ? "Preview" : ThemeName.Trim(),
            BaseTheme = _baseThemes[BaseTheme].BaseTheme,
            AccentForeground = AutomaticAccentForeground ? null : AccentForegroundColor.ToString(),
            Colors = Colors.ToDictionary(entry => entry.Key, entry => entry.Value.ToString(), StringComparer.Ordinal)
        };
    }

    private void RefreshPreview()
    {
        PreviewTheme = _store.Create(BuildDefinition(true));
    }

    private void Save()
    {
        if (!CanSave())
            return;

        try
        {
            var definition = BuildDefinition();
            if (_original == null)
                _themeService.CreateCustomTheme(definition);
            else
                _themeService.UpdateCustomTheme(_original, definition);

            _appCore.MessageService.Success("ThemeSaveSuccess", true, definition.Name);
            _close(true);
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is InvalidDataException || exception is JsonException)
        {
            Error = (string)_appCore.Resources["ThemeSaveFailed"];
            Runtime.DebugWrite("Unable to save theme: " + exception.Message);
        }
    }
}

/// <summary>
/// A single editable color from the supported theme palette.
/// </summary>
public sealed class ThemeColorEntry(string key, string label, string group, Color color, Color baseColor) : ViewModelBase
{
    public string Key { get; } = key;
    public string Label { get; } = label;
    public string Group { get; } = group;

    private Color _value = color;
    public Color Value
    {
        get => _value; set
        {
            if (RaiseAndSetIfChanged(ref _value, value))
                OnPropertyChanged(nameof(HexValue));
        }
    }

    /// <summary>
    /// Displays RGB for opaque colors and ARGB when transparency is present.
    /// </summary>
    public string HexValue
    {
        get => Value.A == 255 ? $"#{Value.R:X2}{Value.G:X2}{Value.B:X2}" : Value.ToString(); set
        {
            if (!ActivityColor.TryCreateColor(value, out var parsed))
                throw new FormatException();

            Value = parsed.Brush.Color;
        }
    }

    private RelayCommand _resetCommand;
    public ICommand ResetCommand => RelayCommand.GetCommand(ref _resetCommand, Reset);

    private void Reset()
    {
        if (Value == baseColor)
        {
            OnPropertyChanged(nameof(HexValue));
            return;
        }

        Value = baseColor;
    }
}
