using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Animations;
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
        private int _animationVersion;
        private readonly WpfMotionTimeline _caretMotion = new WpfMotionTimeline();
        private int _pendingCaretVersion;
        private double _pendingCaretTarget;
        private TranslateTransform _pendingCaretTransform;

        static AnimatedSidebarItemsControl()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(AnimatedSidebarItemsControl),
                new FrameworkPropertyMetadata(typeof(AnimatedSidebarItemsControl)));
        }

        public AnimatedSidebarItemsControl()
        {
            AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(OnItemChecked));
            Loaded += (sender, args) => QueuePositionUpdate();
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

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            CancelMotion();
            _positionInitialized = false;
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
            bool canMoveNow = IsLoaded && selected.ActualHeight > 0 && _position != null;
            if (canMoveNow)
                MoveCaret(selected, true);
            else
                QueuePositionUpdate();
        }

        private void QueuePositionUpdate()
        {
            if (_updatePending) return;
            _updatePending = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _updatePending = false;
                if (!IsLoaded) return;

                foreach (var item in Items)
                {
                    var container = ItemContainerGenerator.ContainerFromItem(item);
                    if (container == null) continue;
                    var selected = FindSelectedItem(container);
                    if (selected == null) continue;

                    if (selected.ActualHeight > 0)
                        MoveCaret(selected, false);
                    return;
                }

                CancelMotion();
                if (_caret != null)
                    _caret.Visibility = Visibility.Collapsed;
                _positionInitialized = false;
            }), DispatcherPriority.Loaded);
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
#if DEBUG
            using var trace = UiDebugTrace.Measure("sidebar.caret", 3);
#endif
            if (_caret == null || _position == null || !IsLoaded)
                return;

            double target;
            try
            {
                target = selected.TranslatePoint(new Point(0, 0), this).Y;
            }
            catch (InvalidOperationException)
            {
                return;
            }

            _caret.Visibility = Visibility.Visible;
            var coordinator = NavigationTransitionCoordinator.GetCurrent(this);

            // A layout refresh must not interrupt an animation to the same item.
            if (!animate && _positionInitialized && _pendingCaretTransform != null &&
                Math.Abs(_pendingCaretTarget - target) < 0.5 && AnimationPreferences.Enabled)
                return;

            var current = _position.Y;
            CancelMotion();

            var animation = Template.Resources["SelectionMotion"] as DoubleAnimation;
            if (!_positionInitialized || !animate || !AnimationPreferences.Enabled ||
                animation == null || Math.Abs(current - target) < 0.5)
            {
                _position.Y = target;
                _positionInitialized = true;
                if (animate)
                    coordinator?.DeferPublication(TimeSpan.Zero);

                return;
            }

            _position.Y = current;
            var motion = (DoubleAnimation)animation.Clone();
            motion.From = current;
            motion.To = target;

            // Page construction can occupy the UI thread for multiple frames.
            // Defer only visual publication, with a bounded dispatcher deadline.
            if (motion.Duration.HasTimeSpan)
                coordinator?.DeferPublication(motion.Duration.TimeSpan);

            _pendingCaretTransform = _position;
            _pendingCaretTarget = target;
            _pendingCaretVersion = _animationVersion;
            _caretMotion.Add(_position, TranslateTransform.YProperty, motion);
            _caretMotion.Begin(this, OnCaretMotionCompleted);
        }

        private void CancelMotion()
        {
            ++_animationVersion;
            _caretMotion.Cancel();
            _pendingCaretTransform = null;
        }

        private void OnCaretMotionCompleted()
        {
            if (_position == null || !ReferenceEquals(_position, _pendingCaretTransform) ||
                _pendingCaretVersion != _animationVersion)
                return;

            _position.Y = _pendingCaretTarget;
            _pendingCaretTransform = null;
#if DEBUG
            if (PerformanceTelemetry.Enabled)
                PerformanceTelemetry.Record("navigation.sidebar.motion.completed", 0);
#endif
        }
    }
}
