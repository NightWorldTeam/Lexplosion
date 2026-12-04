using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Objects;
using Lexplosion.UI.WPF.Core.Services;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using Lexplosion.UI.WPF.Commands;
using Lexplosion.Global;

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
            PropertyChangedEventManager.AddHandler(_themeService, OnAccentColorChanged, nameof(AppColorThemeService.SelectedActivityColor));
            _isSidebarBannerEnabled = GlobalData.GeneralSettings.DisplayPremiumBanner;
        }


        private void OnAccentColorChanged(object sender, PropertyChangedEventArgs e)
        {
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
