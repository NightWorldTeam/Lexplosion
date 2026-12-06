using Lexplosion.Global;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Services;
using Lexplosion.UI.WPF.WindowComponents.Header;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Lexplosion.UI.WPF.Mvvm.ViewModels.Modal;
using Lexplosion.UI.WPF.Mvvm.Views.Pages.AddonDetails;
using Lexplosion.UI.WPF.Mvvm.ViewModels.AddonsRepositories;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Lexplosion.UI.WPF.Mvvm.Views.Windows
{
    /// <summary>
    /// Логика взаимодействия для MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private int _themeTransitionVersion;

        private readonly AppCore _appCore;
        private ScalingService _scalingService;

        public MainWindow(AppCore appCore)
        {
            _appCore = appCore;
            _appCore.Resources["ScalingFactorValue"] = _appCore.Settings.Core.ZoomLevel;

            InitializeComponent();
            MouseDown += delegate { try { DragMove(); } catch { } };
            this.Closing += OmWindowClosing;

            PrepareAnimationForThemeService();

            HeaderContainer.DataContext = new WindowHeaderArgs(GlobalData.GeneralSettings.AppHeaderTemplateName, Close, Maximized, Minimized);
            _appCore.Settings.ThemeService.AppHeaderTemplateNameChanged += () =>
            {
                HeaderContainer.DataContext = new WindowHeaderArgs(_appCore.Settings.ThemeService.SelectedAppHeaderTemplateName, Close, Maximized, Minimized);
            };

            ImageViewer.DataContext = appCore.GalleryManager;

            Loaded += MainWindow_Loaded;
            PreviewKeyDown += OnEscapeKeyDown;
        }

        private void OnEscapeKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape || _appCore.ModalNavigationStore.CurrentViewModel != null || _appCore.GalleryManager.HasSelectedImage)
                return;

            if (_appCore.ModalNavigationStore.SuspendedViewModel is ThemeManagerViewModel manager)
            {
                e.Handled = true;
                manager.ReturnFromPreview();
                return;
            }

            if (_appCore.NavigationStore.CurrentViewModel is not LexplosionAddonsRepositoryViewModel repository || !repository.IsAddonDetailsOpen)
                return;

            var details = FindVisibleAddonDetails(ContainerGrid);
            if (details?.TryCloseFromEscape() == true)
                e.Handled = true;
        }

        /// <summary>
        /// Searches only realized, visible visuals without applying control templates.
        /// </summary>
        private static AddonDetailsView FindVisibleAddonDetails(DependencyObject element)
        {
            if (element is UIElement uiElement && !uiElement.IsVisible)
                return null;

            if (element is AddonDetailsView details)
                return details;

            int count = VisualTreeHelper.GetChildrenCount(element);
            for (int i = 0; i < count; i++)
            {
                var child = FindVisibleAddonDetails(VisualTreeHelper.GetChild(element, i));
                if (child != null)
                    return child;
            }

            return null;
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            if (_scalingService != null) return;

            _scalingService = new ScalingService(_appCore, this, ContainerGrid);
            _scalingService.ChangeNoFactorSizeValues(Width, Height);
            _scalingService.Rescale(this, ContainerGrid);
        }

        private void PrepareAnimationForThemeService()
        {
            var themeService = _appCore.Settings.ThemeService;
            themeService.BeforeAnimations.Add(CaptureTheme);
            themeService.Animations.Add(() => AnimateTheme(TimeSpan.FromMilliseconds(350), null));
            themeService.BeforeAnimationsList["welcome-page"] = CaptureTheme;
            themeService.AnimationsList["welcome-page"] = complete => AnimateTheme(TimeSpan.FromMilliseconds(350), complete);
        }

        /// <summary>
        /// Captures the current theme before the dictionary swap, excluding the previous transition.
        /// </summary>
        private void CaptureTheme()
        {
            ClearThemeTransition();

            if (!IsLoaded || ContainerGrid.ActualWidth <= 0 || ContainerGrid.ActualHeight <= 0)
                return;

            PaintArea.Background = CreateBrushFromVisual(ContainerGrid);
            PaintArea.Opacity = 1;
            PaintArea.Visibility = Visibility.Visible;
        }

        /// <summary>
        /// Fades the old snapshot out over the live new theme without capturing a second bitmap.
        /// </summary>
        private void AnimateTheme(TimeSpan duration, Action complete)
        {
            if (PaintArea.Background == null)
            {
                complete?.Invoke();
                return;
            }

            int version = _themeTransitionVersion;
            var animation = new DoubleAnimation(1, 0, duration)
            {
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                FillBehavior = FillBehavior.HoldEnd
            };
            animation.Completed += (sender, args) =>
            {
                if (version != _themeTransitionVersion)
                    return;

                ClearThemeTransition();
                complete?.Invoke();
            };

            PaintArea.BeginAnimation(OpacityProperty, animation);
        }

        private void ClearThemeTransition()
        {
            _themeTransitionVersion++;
            PaintArea.Visibility = Visibility.Hidden;
            PaintArea.Background = null;
            PaintArea.BeginAnimation(OpacityProperty, null);
            PaintArea.Opacity = 1;
        }

        private void OmWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            Runtime.Exit();
        }


        #region Window State Buttons


        private void Close()
        {
            App.Current.MainWindow.Close();
        }

        private void Maximized()
        {
            if (this.WindowState == WindowState.Maximized)
            {
                this.WindowState = WindowState.Normal;
                Runtime.DebugWrite(this.ActualWidth.ToString() + " x " + this.ActualHeight.ToString());
            }
            else
            {
                this.WindowState = WindowState.Maximized;
            }
        }

        private void Minimized()
        {
            this.WindowState = WindowState.Minimized;
        }


        #endregion Window State


        // TODO : Сделать для подобных махинаций отдельный класс
        /// <summary>
        /// Creates a brush based on the current appearance of a visual element. 
        /// The brush is an ImageBrush and once created, won't update its look
        /// </summary>
        /// <param name="v">The visual element to take a snapshot of</param>
        private Brush CreateBrushFromVisual(Visual v)
        {
            if (v == null)
                throw new ArgumentNullException("v");

            var dpi = VisualTreeHelper.GetDpi(v);
            var size = ((FrameworkElement)v).RenderSize;
            var target = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(size.Width * dpi.DpiScaleX)),
                Math.Max(1, (int)Math.Ceiling(size.Height * dpi.DpiScaleY)),
                dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            target.Render(v);
            var brush = new ImageBrush(target);
            brush.Freeze();
            return brush;
        }

    }
}
