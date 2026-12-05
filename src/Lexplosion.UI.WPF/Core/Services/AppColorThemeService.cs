using Lexplosion.Logic;
using Lexplosion.Logic.Management;
using Lexplosion.UI.WPF.Core.Objects;
using Lexplosion.UI.WPF.Core.Resources.Theme;
using Lexplosion.UI.WPF.Core.ViewModel;
using Lexplosion.UI.WPF.Extensions;
using Lexplosion.UI.WPF.NWColorTools;
using Lexplosion.UI.WPF.Tools;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.IO;
using Newtonsoft.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lexplosion.Global;

namespace Lexplosion.UI.WPF.Core.Services
{
    public class AppColorThemeService : ObservableObject
    {
        public event Action ColorThemeChanged;
        public event Action ActivityColorChanged;
        public event Action AppHeaderTemplateNameChanged;
        public event Action<bool> SidebarBannerActivityChanged;

        private readonly Settings _settingsCore;
        private readonly AppServiceContainer _serviceContainer;
        private readonly CustomThemeStore _customThemes;
        private FileSystemWatcher _themeWatcher;
        private readonly DispatcherTimer _themeReloadTimer;
        private readonly Dispatcher _dispatcher;

        private ResourceDictionary _selectedThemeResourceDictionary;
        private ResourceDictionary _previewResources;
        public bool IsPreviewActive => _previewResources != null;
        private Color _selectedActivityColor;
        private bool _updatingColorSelection;


        public Dictionary<string, Action<Action>> AnimationsList = [];
        public Dictionary<string, Action> BeforeAnimationsList = [];


        #region Properties


        public List<Action> Animations { get; } = new List<Action>();
        public List<Action> BeforeAnimations { get; } = new List<Action>();

        private ObservableCollection<Theme> _themes = [];
        public IEnumerable<Theme> Themes { get => _themes; set => _themes = new ObservableCollection<Theme>(value); }

        private readonly ObservableCollection<Theme> _favoriteThemes = [];
        public ReadOnlyObservableCollection<Theme> FavoriteThemes { get; }

        private ObservableCollection<ActivityColor> _colors = new ObservableCollection<ActivityColor>();
        public IEnumerable<ActivityColor> Colors { get => _colors; }
        private ObservableCollection<string> _headerTemplateNames = new ObservableCollection<string>();
        public IEnumerable<string> HeaderTemplateNames { get => _headerTemplateNames; }

        public Theme SelectedTheme { get; private set; }
        public ActivityColor SelectedActivityColor { get; private set; }
        public string SelectedAppHeaderTemplateName { get; private set; }


        #endregion Properties


        public AppColorThemeService(AppServiceContainer serviceContainer, Settings settings)
        {
            FavoriteThemes = new ReadOnlyObservableCollection<Theme>(_favoriteThemes);
            _settingsCore = settings;
            _serviceContainer = serviceContainer;
            _dispatcher = App.Current.Dispatcher;
            _customThemes = new CustomThemeStore(Path.Combine(serviceContainer.DirectoryService.DirectoryPath, "themes"));
            _themeReloadTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(350)
            };
            _themeReloadTimer.Tick += OnThemeReload;
            LoadDefaultTheme();
            LoadActivityColors();
            LoadHeaderTemplates();
            StartThemeWatcher();
            App.Current.Exit += OnApplicationExit;
        }


        #region Public Methods

        /// TODO: Move to another common class for all apperance settings
        public void ChangeWindowHeaderTemplate(string templateName)
        {
            if (templateName != _settingsCore.AppHeaderTemplateName)
            {
                SelectedAppHeaderTemplateName = templateName;
                _settingsCore.AppHeaderTemplateName = templateName;
                _serviceContainer.DataFilesService.SaveSettings(_settingsCore);
                AppHeaderTemplateNameChanged?.Invoke();
            }
        }

        /// TODO: Move to another common class for all apperance settings
        public void ChangeSidebarBannerActivity(bool value) 
        {
            if (value != GlobalData.GeneralSettings.DisplayPremiumBanner) 
            {
                GlobalData.GeneralSettings.DisplayPremiumBanner = value;
                Runtime.ServicesContainer.DataFilesService.SaveSettings(GlobalData.GeneralSettings);
                SidebarBannerActivityChanged?.Invoke(value);
            }
        }

        public void ChangeActivityColor(Color color, bool animatedChanging = false)
        {
            if (_selectedThemeResourceDictionary == null)
                return;

            var previous = ((SolidColorBrush)_selectedThemeResourceDictionary["ActivitySolidColorBrush"]).Color;
            ThemeResources.ApplyAccent(_selectedThemeResourceDictionary, color);
            var brush = (SolidColorBrush)_selectedThemeResourceDictionary["ActivitySolidColorBrush"];

            if (animatedChanging && AnimationPreferences.Enabled && previous != color)
            {
                var duration = new Duration(TimeSpan.FromMilliseconds(180));
                brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(previous, color, duration)
                {
                    FillBehavior = FillBehavior.Stop
                });
            }

            UpdateSelectedColor(color);
            ActivityColorChanged?.Invoke();
        }

        /// <summary>
        /// Keeps saved color, preset selection and every theme preview in sync.
        /// </summary>
        private void UpdateSelectedColor(Color color)
        {
            _selectedActivityColor = color;
            _updatingColorSelection = true;
            try
            {
                foreach (var preset in _colors)
                    preset.IsSelected = preset.Brush.Color == color;
            }
            finally
            {
                _updatingColorSelection = false;
            }

            SelectedActivityColor = _colors.FirstOrDefault(preset => preset.Brush.Color == color)
                ?? new ActivityColor(color, true);

            var previewBrush = new SolidColorBrush(color);
            previewBrush.Freeze();
            var builtInBrush = previewBrush;
            if (SelectedTheme?.CustomDefinition != null)
            {
                builtInBrush = ActivityColor.TryCreateColor(_settingsCore.AccentColor, out var savedColor)
                    ? savedColor.Brush : null;
            }

            foreach (var theme in _themes)
            {
                if (ReferenceEquals(theme, SelectedTheme))
                    theme.ChangeActivityBrush(previewBrush);
                else if (theme.CustomDefinition == null && builtInBrush != null)
                    theme.ChangeActivityBrush(builtInBrush);
            }

            OnPropertyChanged(nameof(SelectedActivityColor));
        }

        public void AddTheme(ResourceDictionary resourceDictionary)
        {
            RegisterTheme(new Theme(resourceDictionary));
        }

        public void AddAndActiveTheme(ResourceDictionary resourceDictionary)
        {
            AddTheme(resourceDictionary);
            SelectedThemeChanged(_themes[_themes.Count - 1], true);
        }

        /// <summary>
        /// Saves a new user theme and registers it for immediate selection.
        /// </summary>
        public Theme CreateCustomTheme(CustomThemeDefinition definition)
        {
            return CreateCustomTheme(definition, true);
        }

        private Theme CreateCustomTheme(CustomThemeDefinition definition, bool authored)
        {
            if (definition != null && _themes.Any(theme => string.Equals(theme.Name, definition.Name, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("A theme with this name already exists.");

            var theme = _customThemes.Save(definition);
            if (authored && _settingsCore.SetAuthoredTheme(Path.GetFileName(theme.CustomThemePath), true))
                _serviceContainer.DataFilesService.SaveSettings(_settingsCore);

            RegisterTheme(theme);
            return theme;
        }

        /// <summary>
        /// Updates a registered custom theme while retaining its filename and favorite membership.
        /// An explicit change to its accent replaces the previous local override.
        /// </summary>
        internal void UpdateCustomTheme(Theme theme, CustomThemeDefinition definition)
        {
            if (!IsInstalledCustomTheme(theme))
                throw new InvalidDataException("Theme is no longer installed.");

            if (_themes.Any(item => !ReferenceEquals(item, theme) && string.Equals(item.Name, definition.Name, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("A theme with this name already exists.");

            var updated = _customThemes.Update(theme, definition);

            UpdateThemePreferences(new[] { (theme, updated) });

            var selected = ReferenceEquals(SelectedTheme, theme);
            ReplaceTheme(theme, updated);
            if (selected)
            {
                ChangeTheme(updated);
                _settingsCore.ThemeName = updated.Name;
            }

            _serviceContainer.DataFilesService.SaveSettings(_settingsCore);
        }

        /// <summary>
        /// Temporarily overrides dynamic resources without changing the selected theme or settings.
        /// </summary>
        internal void BeginPreview(Theme theme)
        {
            if (IsPreviewActive)
                throw new InvalidOperationException("A theme preview is already active.");

            _previewResources = theme.ResourceDictionary;
            App.Current.Resources.MergedDictionaries.Add(_previewResources);
            OnPropertyChanged(nameof(IsPreviewActive));
        }

        internal void EndPreview()
        {
            if (!IsPreviewActive)
                return;

            App.Current.Resources.MergedDictionaries.Remove(_previewResources);
            _previewResources = null;
            OnPropertyChanged(nameof(IsPreviewActive));
        }

        /// <summary>
        /// Imports a validated theme through the same persistence path as newly created themes.
        /// </summary>
        public Theme ImportCustomTheme(string path)
        {
            if (!string.Equals(Path.GetExtension(path), ".lexTheme", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Invalid theme file extension.");

            var theme = _customThemes.Load(path);
            return CreateCustomTheme(theme.CustomDefinition, false);
        }

        public string ThemesDirectory => _customThemes.DirectoryPath;

        /// <summary>
        /// Returns local authorship independently of the theme name and imported metadata.
        /// </summary>
        internal bool IsAuthoredTheme(Theme theme)
        {
            return theme?.CustomDefinition != null && _settingsCore.IsAuthoredTheme(Path.GetFileName(theme.CustomThemePath));
        }

        /// <summary>
        /// Determines whether a theme is a currently registered user theme.
        /// </summary>
        public bool IsInstalledCustomTheme(Theme theme)
        {
            return theme?.CustomDefinition != null && _themes.Contains(theme);
        }

        /// <summary>
        /// Exports a registered theme without modifying its installed file or saved accent.
        /// </summary>
        public void ExportCustomTheme(Theme theme, string path)
        {
            if (!IsInstalledCustomTheme(theme))
                throw new InvalidDataException("Theme is no longer installed.");

            var directory = Path.GetFullPath(ThemesDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (Path.GetFullPath(path).StartsWith(directory, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Export outside the installed themes directory.");

            _customThemes.Export(theme, path);
        }

        /// <summary>
        /// Deletes the installed file before removing its collection entries and saved preferences.
        /// An active theme falls back to Open Space.
        /// </summary>
        public void DeleteCustomTheme(Theme theme)
        {
            if (!IsInstalledCustomTheme(theme))
                throw new InvalidDataException("Theme is no longer installed.");

            _customThemes.Delete(theme);
            var settingsChanged = _settingsCore.SetFavoriteTheme(theme.Name, false);
            settingsChanged |= _settingsCore.SetAuthoredTheme(Path.GetFileName(theme.CustomThemePath), false);
            settingsChanged |= _settingsCore.SetCustomThemeAccentColor(theme.Name, null);

            if (ReferenceEquals(SelectedTheme, theme))
            {
                var fallback = _themes.First(item => item.CustomDefinition == null && item.Name == "Open Space");
                ChangeTheme(fallback);
                _settingsCore.ThemeName = fallback.Name;
                settingsChanged = true;
            }

            theme.IsFavorite = false;
            UnregisterTheme(theme);

            if (settingsChanged)
                _serviceContainer.DataFilesService.SaveSettings(_settingsCore);
        }

        /// <summary>
        /// Restores a custom theme's file-defined accent without selecting an inactive theme.
        /// </summary>
        public void ResetCustomThemeAccent(Theme theme)
        {
            if (!IsInstalledCustomTheme(theme))
                return;

            if (ReferenceEquals(SelectedTheme, theme))
            {
                SelectedColorChanged(new ActivityColor(theme.DefaultActivityColor, false), true);
                return;
            }

            if (_settingsCore.SetCustomThemeAccentColor(theme.Name, null))
                _serviceContainer.DataFilesService.SaveSettings(_settingsCore);

            theme.ChangeActivityBrush(new SolidColorBrush(theme.DefaultActivityColor));
        }

        /// <summary>
        /// Pins or unpins a registered custom theme and persists the change.
        /// </summary>
        public void ToggleFavoriteTheme(Theme theme)
        {
            if (!IsInstalledCustomTheme(theme))
                return;

            var favorite = !theme.IsFavorite;
            if (_settingsCore.SetFavoriteTheme(theme.Name, favorite))
                _serviceContainer.DataFilesService.SaveSettings(_settingsCore);

            theme.IsFavorite = favorite;
            if (favorite)
                _favoriteThemes.Add(theme);
            else
                _favoriteThemes.Remove(theme);
        }

        private void RegisterTheme(Theme theme)
        {
            if (theme.CustomDefinition != null)
            {
                theme.ChangeActivityBrush(new SolidColorBrush(GetThemeAccent(theme)));
                theme.IsFavorite = _settingsCore.IsFavoriteTheme(theme.Name);
            }

            theme.SelectedEvent += SelectedThemeChanged;
            _themes.Add(theme);
            if (theme.IsFavorite)
                _favoriteThemes.Add(theme);
        }

        /// <summary>
        /// Transfers name-based preferences when a managed theme changes.
        /// Reads every previous value before changing keys, so simultaneous renames cannot overwrite one another.
        /// A changed file-defined accent invalidates the local override.
        /// </summary>
        private bool UpdateThemePreferences(IEnumerable<(Theme Previous, Theme Updated)> replacements)
        {
            var preferences = replacements
                .Where(pair => !string.Equals(pair.Previous.Name, pair.Updated.Name, StringComparison.OrdinalIgnoreCase) ||
                    pair.Previous.DefaultActivityColor != pair.Updated.DefaultActivityColor)
                .Select(pair => (
                    OldName: pair.Previous.Name,
                    NewName: pair.Updated.Name,
                    Favorite: _settingsCore.IsFavoriteTheme(pair.Previous.Name),
                    Accent: pair.Previous.DefaultActivityColor == pair.Updated.DefaultActivityColor
                        ? _settingsCore.GetCustomThemeAccentColor(pair.Previous.Name)
                        : null))
                .ToArray();

            bool changed = false;
            foreach (var preference in preferences)
            {
                changed |= _settingsCore.SetFavoriteTheme(preference.OldName, false);
                changed |= _settingsCore.SetCustomThemeAccentColor(preference.OldName, null);
            }

            foreach (var preference in preferences)
            {
                changed |= _settingsCore.SetFavoriteTheme(preference.NewName, preference.Favorite);
                changed |= _settingsCore.SetCustomThemeAccentColor(preference.NewName, preference.Accent);
            }

            return changed;
        }

        /// <summary>
        /// Replaces an installed theme without temporarily removing it from the visible collection.
        /// Preserves the position of the theme and its favorite entry.
        /// </summary>
        private void ReplaceTheme(Theme previous, Theme updated)
        {
            updated.ChangeActivityBrush(new SolidColorBrush(GetThemeAccent(updated)));
            updated.IsFavorite = _settingsCore.IsFavoriteTheme(updated.Name);

            previous.SelectedEvent -= SelectedThemeChanged;
            previous.IsSelected = false;
            updated.SelectedEvent += SelectedThemeChanged;

            var favoriteIndex = _favoriteThemes.IndexOf(previous);
            if (favoriteIndex >= 0)
            {
                if (updated.IsFavorite)
                    _favoriteThemes[favoriteIndex] = updated;
                else
                    _favoriteThemes.RemoveAt(favoriteIndex);
            }
            else if (updated.IsFavorite)
            {
                _favoriteThemes.Add(updated);
            }

            _themes[_themes.IndexOf(previous)] = updated;
        }

        /// <summary>
        /// Detaches a removed theme from the service's observable collections.
        /// </summary>
        private void UnregisterTheme(Theme theme)
        {
            theme.SelectedEvent -= SelectedThemeChanged;
            theme.IsSelected = false;
            _favoriteThemes.Remove(theme);
            _themes.Remove(theme);
        }

        /// <summary>
        /// Uses the shared built-in accent or a custom theme's independent override.
        /// </summary>
        private Color GetThemeAccent(Theme theme)
        {
            var savedColor = theme.CustomDefinition == null
                ? _settingsCore.AccentColor
                : _settingsCore.GetCustomThemeAccentColor(theme.Name);

            return ActivityColor.TryCreateColor(savedColor, out var color) ? color.Brush.Color : theme.DefaultActivityColor;
        }

        public void ChangeTheme(Theme theme, bool playAnimations = false, string[] animationsKeys = null, Action afterAnimation = null)
        {
            if (ReferenceEquals(SelectedTheme, theme))
            {
                afterAnimation?.Invoke();
                return;
            }

            playAnimations = playAnimations && AnimationPreferences.Enabled;
            var resourceDictionaries = new List<ResourceDictionary>();

            if (playAnimations)
            {
                if (animationsKeys == null)
                    BeforeAnimations.ForEach(item => item?.Invoke());
                else
                {
                    foreach (var key in animationsKeys)
                    {
                        if (BeforeAnimationsList.TryGetValue(key, out var action))
                        {
                            action();
                        }
                    }
                }
            }

            foreach (var md in App.Current.Resources.MergedDictionaries)
            {
                if (ReferenceEquals(md, _previewResources))
                    continue;

                if (ReferenceEquals(md, _selectedThemeResourceDictionary) ||
                    md.TryGetValue<string, string>("__Type", out var result) && result == "_ColorTheme")
                {
                    resourceDictionaries.Add(md);
                }
            }

            _selectedThemeResourceDictionary = theme.ResourceDictionary;
            var color = GetThemeAccent(theme);

            ThemeResources.ApplyAccent(_selectedThemeResourceDictionary, color);

            var dictionaries = App.Current.Resources.MergedDictionaries;
            if (resourceDictionaries.Count == 0)
            {
                dictionaries.Add(_selectedThemeResourceDictionary);
            }
            else
            {
                int index = dictionaries.IndexOf(resourceDictionaries[0]);
                if (!ReferenceEquals(dictionaries[index], _selectedThemeResourceDictionary))
                    dictionaries[index] = _selectedThemeResourceDictionary;

                foreach (var dictionary in resourceDictionaries.Skip(1))
                {
                    if (!ReferenceEquals(dictionary, _selectedThemeResourceDictionary))
                        dictionaries.Remove(dictionary);
                }
            }

            SelectedTheme = theme;
            foreach (var availableTheme in _themes)
                availableTheme.IsSelected = ReferenceEquals(availableTheme, theme);

            UpdateSelectedColor(color);
            ColorThemeChanged?.Invoke();

            if (playAnimations)
            {
                if (animationsKeys == null)
                {
                    Animations.ForEach(item => item?.Invoke());
                    return;
                }

                // вызываем кастомные анимации
                foreach (var key in animationsKeys)
                {
                    if (AnimationsList.TryGetValue(key, out var startAnimation))
                        startAnimation(afterAnimation);
                }
            }
            else
            {
                afterAnimation?.Invoke();
            }
        }


        /// <summary>
        /// Adds a custom swatch to the persisted palette, without applying it.
        /// Duplicate colors are ignored and the palette is bounded.
        /// </summary>
        public bool CanSavePaletteColor(Color color)
        {
            return _colors.Count < 41 && !_colors.Any(item => item.Brush.Color == color);
        }

        public void SavePaletteColor(Color color)
        {
            if (!CanSavePaletteColor(color))
                return;

            var swatch = new ActivityColor(color, false);
            swatch.SelectedEvent += SelectedColorChanged;
            _colors.Add(swatch);
            var saved = _settingsCore.CustomAccentColors ?? Array.Empty<string>();
            _settingsCore.CustomAccentColors = saved.Concat(new[] { color.ToString() }).ToArray();
            _serviceContainer.DataFilesService.SaveSettings(_settingsCore);
            UpdateSelectedColor(_selectedActivityColor);
        }

        public void SelectedColorChanged(ActivityColor color, bool isSelected)
        {
            if (IsPreviewActive || !isSelected || color?.Brush == null || _updatingColorSelection)
                return;

            var value = color.Brush.Color;
            if (SelectedActivityColor == null || _selectedActivityColor != value)
                ChangeActivityColor(value);
            else
                UpdateSelectedColor(value);

            string hex = value.ToString();
            if (SelectedTheme?.CustomDefinition != null)
            {
                var customAccent = value == SelectedTheme.DefaultActivityColor ? null : hex;
                if (_settingsCore.SetCustomThemeAccentColor(SelectedTheme.Name, customAccent))
                    _serviceContainer.DataFilesService.SaveSettings(_settingsCore);

                return;
            }

            if (_settingsCore.AccentColor != hex)
            {
                _settingsCore.AccentColor = hex;
                _serviceContainer.DataFilesService.SaveSettings(_settingsCore);
            }
        }

        public void SelectedThemeChanged(Theme theme, bool isSelected)
        {
            if (IsPreviewActive || !isSelected || theme == null || !_themes.Contains(theme) || ReferenceEquals(SelectedTheme, theme))
                return;

            ChangeTheme(theme, theme.HasChangeAnimation);
            if (_settingsCore.ThemeName != theme.Name)
            {
                _settingsCore.ThemeName = theme.Name;
                _serviceContainer.DataFilesService.SaveSettings(_settingsCore);
            }
        }


        #endregion Public Methods


        protected virtual void LoadHeaderTemplates()
        {
            SelectedAppHeaderTemplateName = _settingsCore.AppHeaderTemplateName;
            _headerTemplateNames = ["WindowsOS", "MacOS"];
        }

        protected virtual void LoadDefaultTheme()
        {
            _themes.Add(new Theme("Light Punch", "LightColorTheme.xaml"));
            _themes.Add(new Theme("Open Space", "DarkColorTheme.xaml"));
            _themes.Add(new Theme("Old Lexplosion", "BrownColorTheme.xaml"));

            foreach (var theme in _themes)
            {
                theme.SelectedEvent += SelectedThemeChanged;
                //Runtime.DebugWrite(theme.Name + " >>> " + GlobalData.GeneralSettings.ThemeName, color: System.ConsoleColor.Red);
            }

            LoadCustomThemes();

            var savedTheme = _themes.FirstOrDefault(t => string.Equals(t.Name, _settingsCore.ThemeName, StringComparison.OrdinalIgnoreCase));

            if (savedTheme == null)
                _themes[0].IsSelected = true;
            else
                savedTheme.IsSelected = true;

        }

        /// <summary>
        /// Watches the launcher data directory for added, changed and removed theme files.
        /// A debounced rescan also handles file copies and atomic renames.
        /// </summary>
        private void StartThemeWatcher()
        {
            try
            {
                _themeWatcher = _customThemes.Watch();
                _themeWatcher.Created += OnThemeFileChanged;
                _themeWatcher.Changed += OnThemeFileChanged;
                _themeWatcher.Deleted += OnThemeFileChanged;
                _themeWatcher.Renamed += OnThemeFileChanged;
                _themeWatcher.Error += OnThemeWatcherError;
                _themeWatcher.EnableRaisingEvents = true;

                // Cover files added between the initial scan and enabling the watcher.
                QueueThemeReload();
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is ArgumentException)
            {
                Runtime.DebugWrite("Unable to watch themes: " + exception.Message);
            }
        }

        private void OnThemeFileChanged(object sender, FileSystemEventArgs e)
        {
            QueueThemeReload();
        }

        private void OnThemeWatcherError(object sender, ErrorEventArgs e)
        {
            QueueThemeReload();
        }

        private void QueueThemeReload()
        {
            if (_dispatcher.HasShutdownStarted)
                return;

            _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (_themeWatcher == null)
                    return;

                _themeReloadTimer.Stop();
                _themeReloadTimer.Start();
            }));
        }

        private void OnThemeReload(object sender, EventArgs e)
        {
            _themeReloadTimer.Stop();
            LoadCustomThemes();
        }

        private void OnApplicationExit(object sender, ExitEventArgs e)
        {
            EndPreview();
            _themeReloadTimer.Stop();
            _themeReloadTimer.Tick -= OnThemeReload;
            _themeWatcher?.Dispose();
            _themeWatcher = null;
            App.Current.Exit -= OnApplicationExit;
        }

        /// <summary>
        /// Reconciles the available themes with the directory while retaining unchanged instances.
        /// A file that cannot be read keeps its last valid version until corrected or removed.
        /// </summary>
        private void LoadCustomThemes()
        {
            var previous = _themes.Where(theme => theme.CustomThemePath != null)
                .ToDictionary(theme => theme.CustomThemePath, StringComparer.OrdinalIgnoreCase);
            var loaded = new List<Theme>();
            var names = new HashSet<string>(_themes.Where(theme => theme.CustomThemePath == null).Select(theme => theme.Name),
                StringComparer.OrdinalIgnoreCase);

            try
            {
                foreach (var path in _customThemes.EnumerateFiles().OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
                {
                    previous.TryGetValue(path, out var existing);
                    Theme theme;
                    try
                    {
                        theme = _customThemes.Load(path, existing);
                    }
                    catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is JsonException || exception is InvalidDataException)
                    {
                        Runtime.DebugWrite("Unable to load custom theme: " + exception.Message);
                        theme = existing;
                    }

                    if (theme != null && names.Add(theme.Name))
                        loaded.Add(theme);
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                Runtime.DebugWrite("Unable to enumerate custom themes: " + exception.Message);
                return;
            }

            var selected = SelectedTheme;
            var loadedByPath = loaded.ToDictionary(theme => theme.CustomThemePath, StringComparer.OrdinalIgnoreCase);
            var replacements = previous.Values
                .Where(theme => loadedByPath.ContainsKey(theme.CustomThemePath) && !ReferenceEquals(theme, loadedByPath[theme.CustomThemePath]))
                .Select(theme => (theme, loadedByPath[theme.CustomThemePath]));
            bool settingsChanged = UpdateThemePreferences(replacements);

            foreach (var theme in previous.Values)
            {
                if (loaded.Contains(theme))
                    continue;

                if (loadedByPath.TryGetValue(theme.CustomThemePath, out var updated))
                {
                    ReplaceTheme(theme, updated);
                }
                else
                {
                    UnregisterTheme(theme);
                }
            }

            foreach (var theme in loaded)
            {
                if (!_themes.Contains(theme))
                    RegisterTheme(theme);
            }

            if (selected?.CustomThemePath != null && !loaded.Contains(selected))
            {
                var replacement = loaded.FirstOrDefault(theme => string.Equals(theme.CustomThemePath, selected.CustomThemePath, StringComparison.OrdinalIgnoreCase))
                    ?? loaded.FirstOrDefault(theme => string.Equals(theme.Name, selected.Name, StringComparison.OrdinalIgnoreCase))
                    ?? _themes.First(theme => theme.Name == "Open Space");

                ChangeTheme(replacement);
                if (_settingsCore.ThemeName != replacement.Name)
                {
                    _settingsCore.ThemeName = replacement.Name;
                    settingsChanged = true;
                }
            }

            if (settingsChanged)
                _serviceContainer.DataFilesService.SaveSettings(_settingsCore);
        }

        protected virtual void LoadActivityColors()
        {
            _colors.Add(new ActivityColor("#167ffc"));
            _colors.Add(new ActivityColor("#A020F0"));
            _colors.Add(new ActivityColor("#ff7601"));
            _colors.Add(new ActivityColor("#CD0074"));
            _colors.Add(new ActivityColor("#1bd96a"));
            _colors.Add(new ActivityColor("#5a10ea"));
            _colors.Add(new ActivityColor("#ebbe11"));
            _colors.Add(new ActivityColor("#547d96"));
            _colors.Add(new ActivityColor("#f066db"));

            foreach (var value in _settingsCore.CustomAccentColors ?? Array.Empty<string>())
            {
                if (ActivityColor.TryCreateColor(value, out var custom) && CanSavePaletteColor(custom.Brush.Color))
                    _colors.Add(custom);
            }

            foreach (var color in _colors)
            {
                color.SelectedEvent += SelectedColorChanged;
            }

            if (SelectedTheme?.CustomDefinition != null)
                UpdateSelectedColor((Color)SelectedTheme.ResourceDictionary["ActivityColor"]);
            else if (ActivityColor.TryCreateColor(_settingsCore.AccentColor, out var savedColor))
                SelectedColorChanged(savedColor, true);
            else
                SelectedColorChanged(_colors[0], true);

        }


    }
}
