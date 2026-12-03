using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Lexplosion.UI.WPF.Core.Services
{
    public sealed class ScalingService
    {
        private readonly AppCore _appCore;
        private readonly Window _target;
        private readonly FrameworkElement _targetContainer;
        private readonly double _minWidth;
        private readonly double _minHeight;
        private double _unscaledWidth;
        private double _unscaledHeight;

        public ScalingService(AppCore appCore, Window target, FrameworkElement targetContainer)
        {
            _appCore = appCore;
            _target = target;
            _targetContainer = targetContainer;
            _minWidth = target.MinWidth;
            _minHeight = target.MinHeight;
            _appCore.Settings.SettingsFieldChanged += OnSettingsChanged;
            _target.Closed += OnClosed;
        }

        public void ChangeNoFactorSizeValues(double width = 944, double height = 528)
        {
            _unscaledWidth = width;
            _unscaledHeight = height;
        }

        private void OnSettingsChanged(string property)
        {
            if (property != nameof(Lexplosion.Logic.Settings.ZoomLevel)) return;

            Rescale(_target, _targetContainer);
        }

        private void OnClosed(object sender, EventArgs e)
        {
            _appCore.Settings.SettingsFieldChanged -= OnSettingsChanged;
            _target.Closed -= OnClosed;
        }

        /// <summary>
        /// Applies layout scaling once, independently of navigation and data loading.
        /// Only optional window positioning is animated.
        /// </summary>
        public void Rescale(Window target, FrameworkElement targetContainer)
        {
            var settings = _appCore.Settings.Core;
            var scale = settings.ZoomLevel >= 1 && !double.IsInfinity(settings.ZoomLevel) ? settings.ZoomLevel : 1;
            targetContainer.LayoutTransform = new ScaleTransform(scale, scale);
            target.MinWidth = _minWidth * scale;
            target.MinHeight = _minHeight * scale;
            target.Width = Math.Max(target.MinWidth, _unscaledWidth * scale);
            target.Height = Math.Max(target.MinHeight, _unscaledHeight * scale);

            if (!settings.IsCenterWindowAuto || target.WindowState != WindowState.Normal) return;

            var area = SystemParameters.WorkArea;
            var left = area.Left + (area.Width - target.Width) / 2;
            var top = area.Top + (area.Height - target.Height) / 2;
            var previousLeft = target.Left;
            var previousTop = target.Top;

            target.BeginAnimation(Window.LeftProperty, null);
            target.BeginAnimation(Window.TopProperty, null);
            target.Left = left;
            target.Top = top;

            if (!settings.IsScalingAnimationEnabled || !AnimationPreferences.Enabled || !target.IsVisible) return;

            var duration = new Duration(TimeSpan.FromMilliseconds(200));
            target.BeginAnimation(Window.LeftProperty, new DoubleAnimation(previousLeft, left, duration) { FillBehavior = FillBehavior.Stop });
            target.BeginAnimation(Window.TopProperty, new DoubleAnimation(previousTop, top, duration) { FillBehavior = FillBehavior.Stop });
        }
    }
}
