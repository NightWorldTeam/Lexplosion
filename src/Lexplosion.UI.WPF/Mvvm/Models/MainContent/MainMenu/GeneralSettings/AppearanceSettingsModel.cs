using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Objects;
using Lexplosion.UI.WPF.Core.Services;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Data;
using System.Windows.Threading;
using Lexplosion.UI.WPF.Commands;
using Lexplosion.UI.WPF.Mvvm.ViewModels.Modal;
using Lexplosion.Global;
using System;
using System.IO;
using System.Diagnostics;
using Newtonsoft.Json;

namespace Lexplosion.UI.WPF.Mvvm.Models.MainContent.Content.GeneralSettings
{
    public sealed class AppearanceSettingsModel : ViewModelBase
    {
        private readonly AppCore _appCore;
        private readonly AppColorThemeService _themeService;


        public Theme SelectedTheme { get => _themeService.SelectedTheme; }
        public ActivityColor SelectedColor { get => _themeService.SelectedActivityColor; }
        public string SelectedAppHeaderTemplateName
        {
            get => _themeService.SelectedAppHeaderTemplateName; set
            {
                if (!string.IsNullOrEmpty(value))
                {
                    _themeService.ChangeWindowHeaderTemplate(value);
                    OnPropertyChanged();
                }
            }
        }

        private bool _isSidebarBannerEnabled;
        public bool IsSidebarBannerEnabled
        {
            get => _isSidebarBannerEnabled; set
            {
                _isSidebarBannerEnabled = value;
                _appCore.Settings.ThemeService.ChangeSidebarBannerActivity(value);
                OnPropertyChanged();
            }
        }

        public IEnumerable<ActivityColor> Colors { get => _themeService.Colors; }
        public IEnumerable<Theme> Themes { get => _themeService.Themes; }
        public ICollectionView BuiltInThemes { get; }
        public ReadOnlyObservableCollection<Theme> FavoriteThemes => _themeService.FavoriteThemes;

        public bool CanCollapseFavoriteThemes => FavoriteThemes.Count >= 9;

        private bool _favoriteThemesExpanded = true;
        public bool FavoriteThemesExpanded
        {
            get => !CanCollapseFavoriteThemes || _favoriteThemesExpanded; set
            {
                if (CanCollapseFavoriteThemes && _favoriteThemesExpanded != value)
                {
                    _favoriteThemesExpanded = value;
                    OnPropertyChanged();
                }
            }
        }

        private RelayCommand _openThemeManagerCommand;
        public ICommand OpenThemeManagerCommand => RelayCommand.GetCommand(ref _openThemeManagerCommand, OpenThemeManager, _ => !_themeService.IsPreviewActive);

        private void OpenThemeManager()
        {
            _appCore.ModalNavigationStore.Open(new ThemeManagerViewModel(_appCore, this));
        }

        private RelayCommand _selectThemeCommand;
        public ICommand SelectThemeCommand => RelayCommand.GetCommand<Theme>(ref _selectThemeCommand, SelectTheme, value => value is Theme && !_themeService.IsPreviewActive);

        /// <summary>
        /// Applies selection after the current input event, outside the control's toggle and binding updates.
        /// </summary>
        private void SelectTheme(Theme theme)
        {
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Normal,
                new Action(() => _themeService.SelectedThemeChanged(theme, true)));
        }

        /// <summary>
        /// Shows the built-in themes independently of the user's pinned themes.
        /// </summary>
        private ICollectionView CreateBuiltInThemeView()
        {
            var source = new CollectionViewSource { Source = _themeService.Themes };
            var view = source.View;
            view.Filter = item => item is Theme theme && theme.CustomDefinition == null;

            return view;
        }

        private RelayCommand _openThemesFolderCommand;
        public ICommand OpenThemesFolderCommand => RelayCommand.GetCommand(ref _openThemesFolderCommand, OpenThemesFolder);

        private RelayCommand _importThemesCommand;
        public ICommand ImportThemesCommand => RelayCommand.GetCommand(ref _importThemesCommand, SelectThemeFiles);

        public event Action ThemesImported;

        public void ImportThemes(IEnumerable<string> paths)
        {
            bool imported = false;
            foreach (var path in paths)
            {
                try
                {
                    _themeService.ImportCustomTheme(path);
                    imported = true;
                    _appCore.MessageService.Success("ThemeImportSuccess", true, Path.GetFileName(path));
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is JsonException || exception is InvalidDataException)
                {
                    _appCore.MessageService.Error("ThemeImportFailed", true, Path.GetFileName(path));
                    Runtime.DebugWrite("Unable to import theme: " + exception.Message);
                }
            }

            if (imported)
                ThemesImported?.Invoke();
        }

        private void SelectThemeFiles()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Lexplosion themes (*.lexTheme)|*.lexTheme",
                Multiselect = true
            };

            if (dialog.ShowDialog() == true)
                ImportThemes(dialog.FileNames);
        }

        private void OpenThemesFolder()
        {
            try
            {
                Directory.CreateDirectory(_themeService.ThemesDirectory);
                Process.Start(new ProcessStartInfo(_themeService.ThemesDirectory) { UseShellExecute = true });
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is Win32Exception)
            {
                _appCore.MessageService.Error("ThemeFolderOpenFailed", true);
                Runtime.DebugWrite("Unable to open themes folder: " + exception.Message);
            }
        }

        public IEnumerable<string> HeaderTemplates { get => _themeService.HeaderTemplateNames; }


        public Color SelectedAccentColor
        {
            get => SelectedColor.Brush.Color; set
            {
                if (SelectedAccentColor != value)
                    _themeService.SelectedColorChanged(new ActivityColor(value, false), true);
            }
        }

        private RelayCommand _savePaletteColorCommand;
        public ICommand SavePaletteColorCommand => RelayCommand.GetCommand<Color>(ref _savePaletteColorCommand,
            _themeService.SavePaletteColor, value => value is Color color && _themeService.CanSavePaletteColor(color));

        public string NewHexActivityColor
        {
            get => SelectedAccentColor.A == 255
                ? $"#{SelectedAccentColor.R:X2}{SelectedAccentColor.G:X2}{SelectedAccentColor.B:X2}"
                : SelectedAccentColor.ToString(); set
            {
                if (ActivityColor.TryCreateColor(value, out var color))
                    SelectedAccentColor = color.Brush.Color;
            }
        }


        private double _scalingFactor;
        public double ScalingFactor
        {
            get => _scalingFactor; set
            {
                if (_scalingFactor != value)
                {
                    _scalingFactor = value;
                    _appCore.Settings.Core.ZoomLevel = value / 100;
                    _appCore.Settings.SaveCore();
                    _appCore.Resources["ScalingFactorValue"] = value / 100;
                    OnPropertyChanged();
                }
            }
        }


        private bool _isCenterWindowAuto;
        public bool IsCenterWindowAuto
        {
            get => _isCenterWindowAuto; set
            {
                if (_isCenterWindowAuto != value)
                {
                    _isCenterWindowAuto = value;
                    _appCore.Settings.Core.IsCenterWindowAuto = value;
                    _appCore.Settings.SaveCore();
                    OnPropertyChanged();
                }
            }
        }

        public bool EnableAnimations
        {
            get => Properties.Settings.Default.EnableAnimations; set
            {
                if (Properties.Settings.Default.EnableAnimations == value)
                    return;

                Properties.Settings.Default.EnableAnimations = value;
                Properties.Settings.Default.Save();
                OnPropertyChanged();
            }
        }

        private bool _isScalingAnimationEnabled;
        public bool IsScalingAnimationEnabled
        {
            get => _isScalingAnimationEnabled; set
            {
                if (_isScalingAnimationEnabled != value)
                {
                    _isScalingAnimationEnabled = value;
                    _appCore.Settings.Core.IsScalingAnimationEnabled = value;
                    _appCore.Settings.SaveCore();
                    OnPropertyChanged();
                }
            }
        }


        #region Tooltip


        private bool _isToolTipsEnabled;
        public bool IsToolTipsEnabled
        {
            get => _isToolTipsEnabled; set
            {
                _isToolTipsEnabled = value;
                OnPropertyChanged();
                OnToolTipStateChanged();
            }
        }


        private int _initialShowDelay;
        public int InitialShowDelay
        {
            get => _initialShowDelay; set
            {
                _initialShowDelay = value;
                OnPropertyChanged();
                OnInitialShowDelayChanged();
            }
        }

        private int _betweenShowDelay;
        public int BetweenShowDelay
        {
            get => _betweenShowDelay; set
            {
                _betweenShowDelay = value;
                OnPropertyChanged();
                OnBetweenShowDelayChanged();
            }
        }


        #endregion Tooltip


        public AppearanceSettingsModel(AppCore appCore)
        {
            _appCore = appCore;
            _scalingFactor = _appCore.Settings.Core.ZoomLevel * 100;
            _isScalingAnimationEnabled = _appCore.Settings.Core.IsScalingAnimationEnabled;
            _isCenterWindowAuto = _appCore.Settings.Core.IsCenterWindowAuto;
            _themeService = _appCore.Settings.ThemeService;
            BuiltInThemes = CreateBuiltInThemeView();
            CollectionChangedEventManager.AddHandler(FavoriteThemes, OnFavoriteThemesChanged);
            PropertyChangedEventManager.AddHandler(_themeService, OnAccentColorChanged, nameof(AppColorThemeService.SelectedActivityColor));
            _isSidebarBannerEnabled = GlobalData.GeneralSettings.DisplayPremiumBanner;
        }


        /// <summary>
        /// Small favorite collections remain expanded even after dropping below the collapse threshold.
        /// </summary>
        private void OnFavoriteThemesChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (!CanCollapseFavoriteThemes)
                _favoriteThemesExpanded = true;

            OnPropertyChanged(nameof(CanCollapseFavoriteThemes));
            OnPropertyChanged(nameof(FavoriteThemesExpanded));
        }

        private void OnAccentColorChanged(object sender, PropertyChangedEventArgs e)
        {
            OnPropertyChanged(nameof(SelectedTheme));
            OnPropertyChanged(nameof(SelectedColor));
            OnPropertyChanged(nameof(SelectedAccentColor));
            OnPropertyChanged(nameof(NewHexActivityColor));
        }

        #region Private Methods


        /// <summary>
        /// Изменяет состояние всплывающих подсказок
        /// </summary>
        private void OnToolTipStateChanged()
        {
            RuntimeApp.ChangeToolTipState(IsToolTipsEnabled);
        }

        private void OnInitialShowDelayChanged()
        {
            RuntimeApp.ChangeSettingInitialShowDelay(InitialShowDelay);
        }

        private void OnBetweenShowDelayChanged()
        {
            RuntimeApp.ChangeSettingBetweenShowDelay(BetweenShowDelay);
        }


        #endregion Private Methods
    }
}
