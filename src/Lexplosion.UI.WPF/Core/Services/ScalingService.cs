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
        private double _appliedScale;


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
        /// Applies a proportional resize in one layout pass. A short opacity transition
        /// avoids fractional transforms and repeated native window resizing.
        /// </summary>
        public void Rescale(Window target, FrameworkElement targetContainer)
        {
            var settings = _appCore.Settings.Core;
            double scale = settings.ZoomLevel >= 1 && !double.IsInfinity(settings.ZoomLevel) ? settings.ZoomLevel : 1;
            if (_appliedScale == scale)
                return;

            bool animate = _appliedScale > 0 && settings.IsScalingAnimationEnabled && AnimationPreferences.Enabled &&
                target.IsVisible && target.WindowState == WindowState.Normal;

            // Retain the logical size rather than deriving it from a transient layout.
            double width = Math.Max(_minWidth, _unscaledWidth) * scale;
            double height = Math.Max(_minHeight, _unscaledHeight) * scale;
            if (_appliedScale > 0 && target.WindowState == WindowState.Normal)
            {
                _unscaledWidth = Math.Max(_minWidth, target.Width / _appliedScale);
                _unscaledHeight = Math.Max(_minHeight, target.Height / _appliedScale);
                width = _unscaledWidth * scale;
                height = _unscaledHeight * scale;
            }

            _appliedScale = scale;
            targetContainer.LayoutTransform = new ScaleTransform(scale, scale);
            target.MinWidth = _minWidth * scale;
            target.MinHeight = _minHeight * scale;
            target.Width = width;
            target.Height = height;

            if (settings.IsCenterWindowAuto && target.WindowState == WindowState.Normal)
            {
                var area = SystemParameters.WorkArea;
                target.Left = area.Left + (area.Width - width) / 2;
                target.Top = area.Top + (area.Height - height) / 2;
            }

            targetContainer.BeginAnimation(UIElement.OpacityProperty, null);
            if (animate)
            {
                var fade = new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(160))
                {
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.Stop
                };
                targetContainer.BeginAnimation(UIElement.OpacityProperty, fade);
            }
        }
    }
}
