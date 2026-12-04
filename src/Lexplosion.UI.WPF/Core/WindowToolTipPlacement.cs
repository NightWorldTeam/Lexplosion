using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;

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
                tooltip.SetCurrentValue(ToolTip.PlacementProperty, PlacementMode.Custom);
                tooltip.CustomPopupPlacementCallback = (popupSize, targetSize, offset) =>
                {
                    if (!TryGetWindowBounds(tooltip, out var bounds))
                        return new[] { new CustomPopupPlacement(new Point(0, targetSize.Height + 6), PopupPrimaryAxis.None) };

                    var target = tooltip.PlacementTarget;
                    var source = PresentationSource.FromVisual(target);
                    var transform = source.CompositionTarget.TransformFromDevice;
                    var placement = tooltip.PlacementRectangle;
                    var origin = transform.Transform(target.PointToScreen(placement.IsEmpty ? new Point() : placement.Location));
                    var pointer = target.IsMouseOver ? Mouse.GetPosition(target) : new Point(target.RenderSize.Width / 2, target.RenderSize.Height);
                    var anchor = transform.Transform(target.PointToScreen(pointer)) - (Vector)origin;
                    var point = CalculateNearPointer(bounds, popupSize, anchor);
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
            if (!TryGetWindowBounds(tooltip, out var bounds))
                return;

            // Explicit placement on an individual tooltip must not bypass the constraint.
            tooltip.SetCurrentValue(ToolTip.PlacementProperty, PlacementMode.Custom);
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

        private static bool TryGetWindowBounds(ToolTip tooltip, out Rect bounds)
        {
            bounds = Rect.Empty;
            var target = tooltip.PlacementTarget;
            if (target == null || Window.GetWindow(target)?.Content is not FrameworkElement root)
                return false;

            var source = PresentationSource.FromVisual(target);
            if (source?.CompositionTarget == null || PresentationSource.FromVisual(root) == null ||
                root.ActualWidth <= 0 || root.ActualHeight <= 0)
                return false;

            // Screen coordinates are device pixels; popup placement is expressed in DIPs.
            var transform = source.CompositionTarget.TransformFromDevice;
            var placement = tooltip.PlacementRectangle;
            var origin = transform.Transform(target.PointToScreen(placement.IsEmpty ? new Point() : placement.Location));
            var topLeft = transform.Transform(root.PointToScreen(new Point()));
            var bottomRight = transform.Transform(root.PointToScreen(new Point(root.ActualWidth, root.ActualHeight)));

            bounds = new Rect(topLeft - (Vector)origin, bottomRight - (Vector)origin);
            if (bounds.Width <= 8 || bounds.Height <= 8)
                return false;

            bounds.Inflate(-4, -4);
            return true;
        }

        /// <summary>
        /// Anchors the tooltip to the hovered point, independent of legacy
        /// placement offsets and the size of the hovered control.
        /// </summary>
        public static Point CalculateNearPointer(Rect bounds, Size popup, Point anchor)
        {
            const double gap = 8;
            double x = anchor.X + gap;
            double y = anchor.Y + gap;

            if (x + popup.Width > bounds.Right)
                x = anchor.X - popup.Width - gap;

            if (y + popup.Height > bounds.Bottom)
                y = anchor.Y - popup.Height - gap;

            x = Math.Max(bounds.Left, Math.Min(x, bounds.Right - popup.Width));
            y = Math.Max(bounds.Top, Math.Min(y, bounds.Bottom - popup.Height));
            return new Point(x, y);
        }

        /// <summary>
        /// Prefers a position below the target, flips above when necessary,
        /// and clamps both axes. Oversized content is constrained separately.
        /// </summary>
        public static Point Calculate(Rect bounds, Size popup, Size target, Point offset)
        {
            double x = (target.Width - popup.Width) / 2 + offset.X;
            double y = target.Height + 6 + offset.Y;
            if (y + popup.Height > bounds.Bottom)
                y = -popup.Height - 6 + offset.Y;

            x = Math.Max(bounds.Left, Math.Min(x, bounds.Right - popup.Width));
            y = Math.Max(bounds.Top, Math.Min(y, bounds.Bottom - popup.Height));
            return new Point(x, y);
        }
    }
}
