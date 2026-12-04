using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Lexplosion.UI.WPF.Core
{
    /// <summary>
    /// Places a tooltip relative to its target, constrained to the client area
    /// of the owning window rather than the entire monitor.
    /// </summary>
    public static class WindowToolTipPlacement
    {
        public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
            "IsEnabled", typeof(bool), typeof(WindowToolTipPlacement), new PropertyMetadata(false, OnEnabledChanged));

        public static readonly DependencyProperty ArrowOffsetProperty = DependencyProperty.RegisterAttached(
            "ArrowOffset", typeof(Thickness), typeof(WindowToolTipPlacement), new PropertyMetadata(new Thickness()));

        public static Thickness GetArrowOffset(DependencyObject element) => (Thickness)element.GetValue(ArrowOffsetProperty);

        public static readonly DependencyProperty IsBelowProperty = DependencyProperty.RegisterAttached(
            "IsBelow", typeof(bool), typeof(WindowToolTipPlacement), new PropertyMetadata(false));

        public static bool GetIsBelow(DependencyObject element) => (bool)element.GetValue(IsBelowProperty);

        public static readonly DependencyProperty ConstrainDropDownProperty = DependencyProperty.RegisterAttached(
            "ConstrainDropDown", typeof(bool), typeof(WindowToolTipPlacement), new PropertyMetadata(false, OnConstrainDropDownChanged));

        public static bool GetConstrainDropDown(DependencyObject element) => (bool)element.GetValue(ConstrainDropDownProperty);

        public static void SetConstrainDropDown(DependencyObject element, bool value)
        {
            element.SetValue(ConstrainDropDownProperty, value);
        }

        private static void OnConstrainDropDownChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is not Popup popup)
                return;

            if ((bool)e.NewValue)
            {
                popup.Placement = PlacementMode.Custom;
                popup.CustomPopupPlacementCallback = (size, target, offset) =>
                {
                    if (!TryGetWindowBounds(popup.PlacementTarget, out var bounds, out var targetSize))
                        return new[] { new CustomPopupPlacement(new Point(0, target.Height + 4), PopupPrimaryAxis.None) };

                    return new[] { new CustomPopupPlacement(CalculateDropDown(bounds, size, targetSize), PopupPrimaryAxis.None) };
                };
                popup.Opened += OnDropDownOpened;
            }
            else
            {
                popup.Opened -= OnDropDownOpened;
                popup.CustomPopupPlacementCallback = null;
            }
        }

        private static void OnDropDownOpened(object sender, EventArgs e)
        {
            var popup = (Popup)sender;
            if (popup.Child is not FrameworkElement child || popup.PlacementTarget is not ComboBox combo ||
                !TryGetWindowBounds(combo, out var bounds, out var target))
                return;

            double available = Math.Max(bounds.Bottom - target.Height - 4, -bounds.Top - 4);
            child.SetCurrentValue(FrameworkElement.MaxHeightProperty, Math.Max(0, Math.Min(combo.MaxDropDownHeight, available)));
            child.SetCurrentValue(FrameworkElement.MaxWidthProperty, bounds.Width);
        }

        /// <summary>
        /// Aligns a dropdown with its owner and opens above if there is more room there.
        /// </summary>
        public static Point CalculateDropDown(Rect bounds, Size popup, Size target)
        {
            double below = bounds.Bottom - target.Height - 4;
            double above = -bounds.Top - 4;
            double y = popup.Height <= below || below >= above ? target.Height + 4 : -popup.Height - 4;
            return new Point(Math.Max(bounds.Left, Math.Min(0, bounds.Right - popup.Width)),
                Math.Max(bounds.Top, Math.Min(y, bounds.Bottom - popup.Height)));
        }

        private static readonly DependencyProperty OriginalSizeProperty = DependencyProperty.RegisterAttached(
            "OriginalSize", typeof(Size), typeof(WindowToolTipPlacement), new PropertyMetadata(Size.Empty));

        private static readonly DependencyProperty DetachOwnerProperty = DependencyProperty.RegisterAttached(
            "DetachOwner", typeof(Action), typeof(WindowToolTipPlacement), new PropertyMetadata(null));

        public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

        public static void SetIsEnabled(DependencyObject element, bool value)
        {
            element.SetValue(IsEnabledProperty, value);
        }

        private static void OnEnabledChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            if (!(sender is ToolTip tooltip))
                return;

            if ((bool)e.NewValue)
            {
                SetCustomPlacement(tooltip);
                tooltip.CustomPopupPlacementCallback = (popupSize, targetSize, offset) =>
                {
                    if (!TryGetWindowBounds(tooltip.PlacementTarget, out var bounds, out var renderedTarget))
                        return new[] { new CustomPopupPlacement(new Point(0, targetSize.Height + 6), PopupPrimaryAxis.None) };

                    var point = Calculate(bounds, popupSize, renderedTarget, new Point());
                    tooltip.SetValue(IsBelowProperty, point.Y >= renderedTarget.Height);
                    double arrow = Math.Max(8, Math.Min(popupSize.Width - 8, renderedTarget.Width / 2 - point.X));
                    tooltip.SetValue(ArrowOffsetProperty, new Thickness(arrow - 5, 0, 0, 0));
                    return new[] { new CustomPopupPlacement(point, PopupPrimaryAxis.None) };
                };
                tooltip.Opened += OnOpened;
                tooltip.Closed += OnClosed;
            }
            else
            {
                tooltip.Opened -= OnOpened;
                tooltip.Closed -= OnClosed;
                tooltip.CustomPopupPlacementCallback = null;
                RestoreSize(tooltip);
            }
        }

        private static void OnOpened(object sender, RoutedEventArgs e)
        {
            var tooltip = (ToolTip)sender;
            if (!TryGetWindowBounds(tooltip.PlacementTarget, out var bounds, out _))
                return;

            // Explicit placement on an individual tooltip must not bypass the constraint.
            SetCustomPlacement(tooltip);
            tooltip.SetValue(OriginalSizeProperty, new Size(tooltip.MaxWidth, tooltip.MaxHeight));
            tooltip.SetCurrentValue(FrameworkElement.MaxWidthProperty, Math.Min(tooltip.MaxWidth, bounds.Width));
            tooltip.SetCurrentValue(FrameworkElement.MaxHeightProperty, Math.Min(tooltip.MaxHeight, bounds.Height));

            // Popups are independent HWNDs. Close on owner movement or resizing
            // instead of leaving a tooltip at its old screen position.
            var owner = Window.GetWindow(tooltip.PlacementTarget);
            if (owner == null)
                return;

            EventHandler close = (s, args) => tooltip.IsOpen = false;
            SizeChangedEventHandler resize = (s, args) => tooltip.IsOpen = false;
            owner.LocationChanged += close;
            owner.Deactivated += close;
            owner.SizeChanged += resize;
            tooltip.SetValue(DetachOwnerProperty, (Action)(() =>
            {
                owner.LocationChanged -= close;
                owner.Deactivated -= close;
                owner.SizeChanged -= resize;
            }));
        }

        private static void OnClosed(object sender, RoutedEventArgs e)
        {
            RestoreSize((ToolTip)sender);
        }

        private static void RestoreSize(ToolTip tooltip)
        {
            (tooltip.GetValue(DetachOwnerProperty) as Action)?.Invoke();
            tooltip.ClearValue(DetachOwnerProperty);

            var size = (Size)tooltip.GetValue(OriginalSizeProperty);
            if (size.IsEmpty)
                return;

            tooltip.SetCurrentValue(FrameworkElement.MaxWidthProperty, size.Width);
            tooltip.SetCurrentValue(FrameworkElement.MaxHeightProperty, size.Height);
            tooltip.ClearValue(OriginalSizeProperty);
        }

        private static void SetCustomPlacement(ToolTip tooltip)
        {
            tooltip.SetCurrentValue(ToolTip.PlacementProperty, PlacementMode.Custom);
            tooltip.SetCurrentValue(ToolTip.PlacementRectangleProperty, Rect.Empty);
            tooltip.SetCurrentValue(ToolTip.HorizontalOffsetProperty, 0d);
            tooltip.SetCurrentValue(ToolTip.VerticalOffsetProperty, 0d);
        }

        /// <summary>
        /// Returns the owner's available client rectangle and target size in
        /// device-independent screen coordinates relative to the target origin.
        /// </summary>
        public static bool TryGetWindowBounds(UIElement target, out Rect bounds, out Size targetSize)
        {
            bounds = Rect.Empty;
            targetSize = Size.Empty;
            if (target == null || Window.GetWindow(target)?.Content is not FrameworkElement root)
                return false;

            var source = PresentationSource.FromVisual(target);
            if (source?.CompositionTarget == null || PresentationSource.FromVisual(root) == null ||
                root.ActualWidth <= 0 || root.ActualHeight <= 0)
                return false;

            // Screen coordinates are device pixels; popup placement is expressed in DIPs.
            var transform = source.CompositionTarget.TransformFromDevice;
            var origin = transform.Transform(target.PointToScreen(new Point()));
            var targetEnd = transform.Transform(target.PointToScreen(new Point(target.RenderSize.Width, target.RenderSize.Height)));
            targetSize = new Size(Math.Abs(targetEnd.X - origin.X), Math.Abs(targetEnd.Y - origin.Y));
            var topLeft = transform.Transform(root.PointToScreen(new Point()));
            var bottomRight = transform.Transform(root.PointToScreen(new Point(root.ActualWidth, root.ActualHeight)));

            bounds = new Rect(topLeft - (Vector)origin, bottomRight - (Vector)origin);
            if (bounds.Width <= 8 || bounds.Height <= 8)
                return false;

            bounds.Inflate(-4, -4);
            return true;
        }

        /// <summary>
        /// Centers above the target and flips below when necessary,
        /// and clamps both axes. Oversized content is constrained separately.
        /// </summary>
        public static Point Calculate(Rect bounds, Size popup, Size target, Point offset)
        {
            double x = (target.Width - popup.Width) / 2 + offset.X;
            double y = -popup.Height - 6 + offset.Y;
            if (y < bounds.Top)
                y = target.Height + 6 + offset.Y;

            x = Math.Max(bounds.Left, Math.Min(x, bounds.Right - popup.Width));
            y = Math.Max(bounds.Top, Math.Min(y, bounds.Bottom - popup.Height));
            return new Point(x, y);
        }
    }
}
