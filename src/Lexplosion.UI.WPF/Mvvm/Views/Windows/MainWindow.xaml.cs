using Lexplosion.Global;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Services;
using Lexplosion.UI.WPF.WindowComponents.Header;
using System;
using System.Windows;
using System.Windows.Controls;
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
            themeService.BeforeAnimations.Add(() => CaptureTheme(new Point(101, 22)));
            themeService.Animations.Add(() => AnimateTheme(TimeSpan.FromSeconds(1.05), null));
            themeService.BeforeAnimationsList["welcome-page"] = () => CaptureTheme(new Point(309, 261));
            themeService.AnimationsList["welcome-page"] = complete => AnimateTheme(TimeSpan.FromSeconds(1.4), complete);
        }

        /// <summary>
        /// Captures the visible state before the dictionary swap, including the header.
        /// Repeated changes replace the previous snapshot instead of accumulating brushes.
        /// </summary>
        private void CaptureTheme(Point center)
        {
            bool interrupted = PaintArea.Background != null;
            ClearThemeTransition();

            // Do not capture another full-window bitmap while a transition is
            // already running. The most recent requested theme wins immediately.
            if (interrupted || !IsLoaded || ContainerGrid.ActualWidth <= 0 || ContainerGrid.ActualHeight <= 0)
                return;

            var snapshot = CreateBrushFromVisual(ContainerGrid);
            CircleReveal.Center = center;
            double x = Math.Max(center.X, ContainerGrid.ActualWidth - center.X);
            double y = Math.Max(center.Y, ContainerGrid.ActualHeight - center.Y);
            double radius = Math.Sqrt(x * x + y * y);
            CircleReveal.RadiusX = radius;
            CircleReveal.RadiusY = radius;
            PaintArea.Background = snapshot;
            PaintArea.Visibility = Visibility.Visible;
        }

        private void AnimateTheme(TimeSpan duration, Action complete)
        {
            if (PaintArea.Background == null)
            {
                complete?.Invoke();
                return;
            }

            int version = _themeTransitionVersion;
            var animation = new DoubleAnimation(CircleReveal.RadiusX, 0, new Duration(duration))
            {
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                FillBehavior = FillBehavior.HoldEnd
            };
            var verticalAnimation = animation.Clone();
            animation.Completed += (sender, args) =>
            {
                if (version != _themeTransitionVersion)
                    return;

                ClearThemeTransition();
                complete?.Invoke();
            };

            CircleReveal.BeginAnimation(EllipseGeometry.RadiusXProperty, animation);
            CircleReveal.BeginAnimation(EllipseGeometry.RadiusYProperty, verticalAnimation);
        }

        private void ClearThemeTransition()
        {
            _themeTransitionVersion++;
            PaintArea.Visibility = Visibility.Hidden;
            PaintArea.Background = null;
            CircleReveal.BeginAnimation(EllipseGeometry.RadiusXProperty, null);
            CircleReveal.BeginAnimation(EllipseGeometry.RadiusYProperty, null);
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

        private void Dba_Completed(object sender, EventArgs e, Border border)
        {
            PaintArea.Visibility = Visibility.Hidden;
            border.IsEnabled = true;
            // TODO: !IMPORTANT! Придумать как от этого избавиться. 
            //GC.Collect();
        }
    }
}
