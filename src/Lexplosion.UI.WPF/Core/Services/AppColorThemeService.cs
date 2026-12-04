using Lexplosion.Logic;
using Lexplosion.Logic.Management;
using Lexplosion.UI.WPF.Core.Objects;
using Lexplosion.UI.WPF.Core.ViewModel;
using Lexplosion.UI.WPF.Extensions;
using Lexplosion.UI.WPF.NWColorTools;
using Lexplosion.UI.WPF.Tools;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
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

        private ResourceDictionary _selectedThemeResourceDictionary;
        private Color _selectedActivityColor;
        private bool _updatingColorSelection;


        public Dictionary<string, Action<Action>> AnimationsList = [];
        public Dictionary<string, Action> BeforeAnimationsList = [];


        #region Properties


        public List<Action> Animations { get; } = new List<Action>();
        public List<Action> BeforeAnimations { get; } = new List<Action>();

        private ObservableCollection<Theme> _themes = [];
        public IEnumerable<Theme> Themes { get => _themes; set => _themes = new ObservableCollection<Theme>(value); }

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
            _settingsCore = settings;
            _serviceContainer = serviceContainer;
            LoadDefaultTheme();
            LoadActivityColors();
            LoadHeaderTemplates();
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
            var brush = new SolidColorBrush(color);
            _selectedThemeResourceDictionary["ActivityColor"] = color;
            _selectedThemeResourceDictionary["ActivitySolidColorBrush"] = brush;
            ChangeDefaultAdvancedButtonColors(color);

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
            foreach (var theme in _themes)
                theme.ChangeActivityBrush(previewBrush);

            OnPropertyChanged(nameof(SelectedActivityColor));
        }

        public void AddTheme(ResourceDictionary resourceDictionary)
        {
            var theme = new Theme(resourceDictionary);
            _themes.Add(theme);
        }

        public void AddAndActiveTheme(ResourceDictionary resourceDictionary)
        {
            AddTheme(resourceDictionary);
            ChangeTheme(_themes[_themes.Count - 1]);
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
                if (ReferenceEquals(md, _selectedThemeResourceDictionary) ||
                    md.TryGetValue<string, string>("__Type", out var result) && result == "_ColorTheme")
                {
                    resourceDictionaries.Add(md);
                }
            }

            _selectedThemeResourceDictionary = theme.ResourceDictionary;
            var color = SelectedActivityColor == null
                ? (Color)_selectedThemeResourceDictionary["ActivityColor"]
                : _selectedActivityColor;

            _selectedThemeResourceDictionary["ActivityColor"] = color;
            _selectedThemeResourceDictionary["ActivitySolidColorBrush"] = new SolidColorBrush(color);
            ChangeDefaultAdvancedButtonColors(color);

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
            if (!isSelected || color?.Brush == null || _updatingColorSelection)
                return;

            var value = color.Brush.Color;
            if (SelectedActivityColor == null || _selectedActivityColor != value)
                ChangeActivityColor(value);
            else
                UpdateSelectedColor(value);

            string hex = value.ToString();
            if (_settingsCore.AccentColor != hex)
            {
                _settingsCore.AccentColor = hex;
                _serviceContainer.DataFilesService.SaveSettings(_settingsCore);
            }
        }

        public void SelectedThemeChanged(Theme theme, bool isSelected)
        {
            if (!isSelected || ReferenceEquals(SelectedTheme, theme))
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

            var savedTheme = _themes.FirstOrDefault(t => t.Name == _settingsCore.ThemeName);

            if (savedTheme == null)
                _themes[0].IsSelected = true;
            else
                savedTheme.IsSelected = true;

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

            if (ActivityColor.TryCreateColor(_settingsCore.AccentColor, out var savedColor))
                SelectedColorChanged(savedColor, true);
            else
                SelectedColorChanged(_colors[0], true);

        }


        /// <summary>
        /// Изменяет цвет у всех advanced button со стандартным стилем.
        /// </summary>
        /// <param name="color">Фон кнопки</param>
        private void ChangeDefaultAdvancedButtonColors(Color color)
        {
            var hoverColor = Color.FromRgb(51, 51, 51);
            var pressedColor = Color.FromRgb(77, 77, 77);
            var disabledColor = Color.FromRgb(179, 179, 179);

            if (color != System.Windows.Media.Colors.Black)
            {
                var luminance = ColorTools.CalculateLuminance(color);
                Func<Color, float, Color> colorSelectorByLuminance = luminance < 140 ? ColorTools.GetLighterColor : ColorTools.GetDarkerColor;

                hoverColor = colorSelectorByLuminance(color, 10);
                pressedColor = colorSelectorByLuminance(color, 20);
                disabledColor = colorSelectorByLuminance(color, -70);
            }

            ////*** Default Button Background ***//

            _selectedThemeResourceDictionary["DefaultButtonBackgroundColor"] = color;
            _selectedThemeResourceDictionary["DefaultButtonBackgroundColorBrush"] = new SolidColorBrush(color);

            ////*** Default Button Hover Background ***//
            _selectedThemeResourceDictionary["DefaultButtonHoverBackgroundColor"] = hoverColor;
            _selectedThemeResourceDictionary["DefaultButtonHoverBackgroundColorBrush"] = new SolidColorBrush(hoverColor);

            //*** Default Button Pressed Background ***//
            _selectedThemeResourceDictionary["DefaultButtonPressedBackgroundColor"] = pressedColor;
            _selectedThemeResourceDictionary["DefaultButtonPressedBackgroundColorBrush"] = new SolidColorBrush(pressedColor);

            ////*** Default Button Disable Background ***//
            _selectedThemeResourceDictionary["DefaultButtonDisableBackgroundColor"] = disabledColor;
            _selectedThemeResourceDictionary["DefaultButtonDisableBackgroundColorBrush"] = new SolidColorBrush(disabledColor);

            ///*** Default Button Foreground Color ***/
            var foregroundColor = ColorTools.ForegroundByColor(color);
            _selectedThemeResourceDictionary["DefaultButtonForegroundColor"] = foregroundColor;
            _selectedThemeResourceDictionary["DefaultButtonForegroundColorBrush"] = new SolidColorBrush(foregroundColor);

            _selectedThemeResourceDictionary["BrandColorForegroundColor"] = foregroundColor;
            _selectedThemeResourceDictionary["BrandColorForegroundSolidColorBrush"] = new SolidColorBrush(foregroundColor);
        }
    }
}
