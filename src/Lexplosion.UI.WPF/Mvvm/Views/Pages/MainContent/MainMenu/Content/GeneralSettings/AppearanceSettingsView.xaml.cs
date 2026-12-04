using System.Windows;
using System.Windows.Controls;
using System;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Animations;
using Lexplosion.UI.WPF.Extensions;
using Lexplosion.UI.WPF.Mvvm.ViewModels.MainContent.MainMenu;

namespace Lexplosion.UI.WPF.Mvvm.Views.Pages.MainContent.MainMenu
{
    /// <summary>
    /// Логика взаимодействия для AppearanceSettingsView.xaml
    /// </summary>
    public partial class AppearanceSettingsView : UserControl
    {
        private readonly WpfMotionTimeline _favoriteExpansion = new();

        public AppearanceSettingsView()
        {
            InitializeComponent();
            ThemeDragDrop.Attach(this, DragDropField, files =>
            {
                if (DataContext is AppearanceSettingsViewModel viewModel)
                    viewModel.Model.ImportThemes(files);
            });
        }

        /// <summary>
        /// Reveals unscaled cards and starts a separate render-only chevron animation.
        /// Reversing the transition starts from the current animated values.
        /// </summary>
        private void OnFavoriteThemesExpansionChanged(object sender, RoutedEventArgs e)
        {
            if (!ReferenceEquals(sender, e.Source) || FavoriteThemesHost == null)
                return;

            var expander = (Expander)sender;
            var expanded = expander.IsExpanded;
            var animate = IsLoaded && AnimationPreferences.Enabled && expander.ActualWidth > 0;
            AnimateExpansionArrow(expanded, animate);

            var fromHeight = FavoriteThemesHost.Visibility == Visibility.Collapsed ? 0 : FavoriteThemesHost.ActualHeight;
            _favoriteExpansion.Cancel();

            if (!animate)
            {
                CompleteFavoriteThemesExpansion(expanded);
                return;
            }

            FavoriteThemesHost.Visibility = Visibility.Visible;
            FavoriteThemesContent.Height = double.NaN;
            FavoriteThemesContent.Measure(new Size(expander.ActualWidth, double.PositiveInfinity));
            var contentHeight = FavoriteThemesContent.DesiredSize.Height;
            FavoriteThemesContent.Height = contentHeight;
            FavoriteThemesHost.Height = fromHeight;

            var duration = TimeSpan.FromMilliseconds(200);
            var heightAnimation = new DoubleAnimation(fromHeight, expanded ? contentHeight : 0, duration)
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
            };

            _favoriteExpansion.Add(FavoriteThemesHost, HeightProperty, heightAnimation);
            _favoriteExpansion.Begin(this, () => CompleteFavoriteThemesExpansion(expanded));
        }

        /// <summary>
        /// Rotates the named header transform independently of content layout and height completion.
        /// </summary>
        private void AnimateExpansionArrow(bool expanded, bool animate)
        {
            if (FavoriteThemesArrow == null)
                return;

            var from = FavoriteThemesArrow.Angle;
            var to = expanded ? 180.0 : 0.0;
            FavoriteThemesArrow.BeginAnimation(RotateTransform.AngleProperty, null);
            FavoriteThemesArrow.Angle = to;

            if (!animate || Math.Abs(from - to) < 0.01)
                return;

            var animation = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(300))
            {
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                FillBehavior = FillBehavior.Stop
            };

            FavoriteThemesArrow.BeginAnimation(RotateTransform.AngleProperty, animation);
        }

        private void CompleteFavoriteThemesExpansion(bool expanded)
        {
            _favoriteExpansion.Cancel();
            FavoriteThemesContent.Height = double.NaN;
            FavoriteThemesHost.Height = expanded ? double.NaN : 0;
            FavoriteThemesHost.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
