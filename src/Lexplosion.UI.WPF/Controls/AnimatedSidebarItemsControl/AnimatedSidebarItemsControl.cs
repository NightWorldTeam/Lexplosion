using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lexplosion.UI.WPF.Core;
#if DEBUG
using Lexplosion.QA;
#endif

namespace Lexplosion.UI.WPF.Controls
{
    [TemplatePart(Name = "PART_SelectionCaret", Type = typeof(Border))]
    public class AnimatedSidebarItemsControl : ItemsControl
    {
        private Border _caret;
        private TranslateTransform _position;
        private bool _positionInitialized;
        private bool _updatePending;
        private DefaultMainMenuTabItem _selectedItem;

        static AnimatedSidebarItemsControl()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(AnimatedSidebarItemsControl),
                new FrameworkPropertyMetadata(typeof(AnimatedSidebarItemsControl)));
        }

        public AnimatedSidebarItemsControl()
        {
            AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(OnItemChecked), true);
            AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler(OnItemUnchecked), true);
            Loaded += OnLoaded;
            SizeChanged += (sender, args) => QueuePositionUpdate();
            IsVisibleChanged += (sender, args) =>
            {
                if (IsVisible)
                    QueuePositionUpdate();
            };
            Unloaded += OnUnloaded;
            ItemContainerGenerator.StatusChanged += (sender, args) =>
            {
                if (ItemContainerGenerator.Status == GeneratorStatus.ContainersGenerated)
                    QueuePositionUpdate();
            };
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            LayoutUpdated += OnLayoutUpdated;
            QueuePositionUpdate();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            LayoutUpdated -= OnLayoutUpdated;
            CancelMotion();
            _positionInitialized = false;
            _selectedItem = null;
        }

        public override void OnApplyTemplate()
        {
            CancelMotion();
            base.OnApplyTemplate();
            _caret = GetTemplateChild("PART_SelectionCaret") as Border;
            _position = _caret?.RenderTransform as TranslateTransform;
            if (_position?.IsFrozen == true)
            {
                // Templates may freeze their inline transforms when sealed.
                _position = (TranslateTransform)_position.CloneCurrentValue();
                _caret.RenderTransform = _position;
            }
            _positionInitialized = false;
            _selectedItem = null;
            QueuePositionUpdate();
        }

        private void OnItemChecked(object sender, RoutedEventArgs e)
        {
            if (!(e.OriginalSource is DefaultMainMenuTabItem selected) ||
                selected.IsChecked != true)
                return;

            // RadioButton.Checked is raised before its TwoWay binding finishes
            // updating the selected ViewModel. Start the caret on this input
            // event instead of queuing it behind page layout and DataTemplates.
            _selectedItem = selected;
#if DEBUG
            UiDebugTrace.Navigate(selected.DataContext is Lexplosion.UI.WPF.Core.Objects.LeftPanelMenuItem item ? item.Content : selected.DataContext);
            PerformanceTelemetry.Record("navigation.sidebar.checked", 0);
#endif
            if (IsLoaded)
                MoveCaret(selected, true);

            QueuePositionUpdate();
        }

        private void OnItemUnchecked(object sender, RoutedEventArgs e)
        {
            if (ReferenceEquals(e.OriginalSource, _selectedItem))
                QueuePositionUpdate();
        }

        private void QueuePositionUpdate()
        {
            if (_updatePending)
                return;

            _updatePending = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _updatePending = false;
                UpdatePosition();
            }), DispatcherPriority.Loaded);
        }

        /// <summary>
        /// Reconciles the caret with the final layout, including deferred item
        /// templates and item movement that does not resize the sidebar itself.
        /// </summary>
        private void OnLayoutUpdated(object sender, EventArgs e)
        {
            UpdatePosition();
        }

        private void UpdatePosition()
        {
            if (!IsLoaded || !IsVisible || _caret == null || _position == null)
                return;

            if (_selectedItem == null || _selectedItem.IsChecked != true || !IsAncestorOf(_selectedItem))
            {
                _selectedItem = null;
                foreach (var item in Items)
                {
                    var container = ItemContainerGenerator.ContainerFromItem(item);
                    if (container == null)
                        continue;

                    var selected = FindSelectedItem(container);
                    if (selected == null)
                        continue;

                    _selectedItem = selected;
                    break;
                }
            }

            if (_selectedItem != null)
            {
                MoveCaret(_selectedItem, false);
                return;
            }

            if (_positionInitialized)
                CancelMotion();

            _caret.Visibility = Visibility.Collapsed;
            _positionInitialized = false;
        }

        private static DefaultMainMenuTabItem FindSelectedItem(DependencyObject root)
        {
            if (root is DefaultMainMenuTabItem tab && tab.IsChecked == true)
                return tab;

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var found = FindSelectedItem(VisualTreeHelper.GetChild(root, i));
                if (found != null) return found;
            }

            return null;
        }

        private void MoveCaret(DefaultMainMenuTabItem selected, bool animate)
        {
            if (_caret == null || _position == null || !IsLoaded || !IsVisible ||
                !selected.IsVisible || selected.ActualHeight <= 0 || !IsAncestorOf(selected) ||
                VisualTreeHelper.GetParent(_caret) is not UIElement host)
                return;

            // The caret and the selected item must use the same layout coordinates,
            // regardless of the window scale or padding applied to the template.
            double target = selected.TranslatePoint(new Point(), host).Y;
            if (double.IsNaN(target) || double.IsInfinity(target))
                return;

            var current = _position.Y;
            var destination = (double)_position.GetAnimationBaseValue(TranslateTransform.YProperty);
            _caret.Visibility = Visibility.Visible;

            // Layout notifications must not restart or interrupt an existing motion.
            if (_positionInitialized && Math.Abs(destination - target) < 0.5 &&
                (AnimationPreferences.Enabled || Math.Abs(current - target) < 0.5))
                return;

#if DEBUG
            using var trace = UiDebugTrace.Measure("sidebar.caret", 3);
#endif

            var animation = Template.Resources["SelectionMotion"] as DoubleAnimation;
            if (!_positionInitialized || !animate || !AnimationPreferences.Enabled ||
                animation == null || Math.Abs(current - target) < 0.5)
            {
                CancelMotion();
                _position.Y = target;
                _positionInitialized = true;

                return;
            }

            var motion = (DoubleAnimation)animation.Clone();
            motion.From = current;
            motion.To = target;
            motion.FillBehavior = FillBehavior.Stop;

            // The destination is the base value, so no completion callback
            // is needed to settle the caret. Retarget from the current position.
            _position.Y = target;
#if DEBUG
            motion.Completed += (sender, args) =>
            {
                if (PerformanceTelemetry.Enabled)
                    PerformanceTelemetry.Record("navigation.sidebar.motion.completed", 0);
            };
#endif
            _position.BeginAnimation(TranslateTransform.YProperty, motion, HandoffBehavior.SnapshotAndReplace);
        }

        private void CancelMotion()
        {
            _position?.BeginAnimation(TranslateTransform.YProperty, null);
        }
    }
}
