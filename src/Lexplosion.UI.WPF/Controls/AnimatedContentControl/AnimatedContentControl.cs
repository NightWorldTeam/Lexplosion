using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Animations;
#if DEBUG
using Lexplosion.QA;
#endif
using System.Diagnostics;

namespace Lexplosion.UI.WPF.Controls
{
    public enum ContentControlAnimation
    {
        None,
        Fade,
        SlideToLeft,
        SlideToRight,
        SlideToTop,
        SlideToBottom,
        SoftReveal
    }

    [TemplatePart(Name = "PART_FirstContent", Type = typeof(ContentPresenter))]
    [TemplatePart(Name = "PART_SecondContent", Type = typeof(ContentPresenter))]
    public class AnimatedContentControl : ContentControl
    {
        private ContentPresenter _current;
        private ContentPresenter _next;
        private bool _transitionPending;
        private int _transitionVersion;
        private bool _hasQueuedContent;
        private object _queuedContent;
#if DEBUG
        private long _preparationStartedTick;
#endif
        private readonly HashSet<ScrollBar> _hiddenScrollbars = new HashSet<ScrollBar>();
        private readonly WpfMotionTimeline _motionTimeline = new WpfMotionTimeline();

        // The transition state is exposed to the hosting TabControl, so tab input
        // can be locked for the actual animation lifetime (no hard-coded timers).
        private static readonly DependencyPropertyKey IsTransitioningPropertyKey =
            DependencyProperty.RegisterReadOnly(nameof(IsTransitioning), typeof(bool),
                typeof(AnimatedContentControl), new PropertyMetadata(false));

        public static readonly DependencyProperty IsTransitioningProperty =
            IsTransitioningPropertyKey.DependencyProperty;

        public bool IsTransitioning => (bool)GetValue(IsTransitioningProperty);

        public static readonly DependencyProperty AnimationTypeProperty =
            DependencyProperty.Register(nameof(AnimationType), typeof(ContentControlAnimation),
                typeof(AnimatedContentControl),
                new FrameworkPropertyMetadata(ContentControlAnimation.None));

        public ContentControlAnimation AnimationType
        {
            get => (ContentControlAnimation)GetValue(AnimationTypeProperty);
            set => SetValue(AnimationTypeProperty, value);
        }

        public static readonly DependencyProperty TransitionDurationProperty =
            DependencyProperty.Register(nameof(TransitionDuration), typeof(Duration),
                typeof(AnimatedContentControl),
                new FrameworkPropertyMetadata(new Duration(TimeSpan.FromMilliseconds(380))));

        public Duration TransitionDuration
        {
            get => (Duration)GetValue(TransitionDurationProperty);
            set => SetValue(TransitionDurationProperty, value);
        }

        public AnimatedContentControl()
        {
            Unloaded += (sender, args) =>
            {
                // No incoming visual tree is needed while the host is unloaded.
                _hasQueuedContent = false;
                _queuedContent = null;
                FinishTransition();

                if (_current != null)
                    Reset(_current);
            };
            Loaded += (sender, args) =>
            {
                if (_current != null && _next != null)
                    ShowContent(Content);
            };
        }

        public override void OnApplyTemplate()
        {
#if DEBUG
            using var trace = UiDebugTrace.Measure("page.apply-template", 3);
#endif
            _motionTimeline.Cancel();
            RestoreScrollbars();
            ++_transitionVersion;
            base.OnApplyTemplate();

            _current = GetTemplateChild("PART_FirstContent") as ContentPresenter;
            _next = GetTemplateChild("PART_SecondContent") as ContentPresenter;
            _transitionPending = false;
            _hasQueuedContent = false;
            _queuedContent = null;
            SetValue(IsTransitioningPropertyKey, false);

            if (_current == null || _next == null)
                return;

            Reset(_current);
            Reset(_next);
            _current.Content = Content;
            _current.Visibility = Visibility.Visible;
            _current.IsHitTestVisible = true;
            _next.Content = null;
            _next.Visibility = Visibility.Collapsed;
            _next.IsHitTestVisible = false;
        }

        protected override void OnContentChanged(object oldContent, object newContent)
        {
            base.OnContentChanged(oldContent, newContent);

            if (_current == null || _next == null)
                return;

            // Do not interrupt a running animation. Only the latest requested
            // destination is kept; intermediate navigation requests are discarded.
            if (_transitionPending)
            {
                _queuedContent = newContent;
                _hasQueuedContent = true;
                return;
            }

            ShowContent(newContent);
        }

        private void ShowContent(object newContent)
        {
            var oldContent = _current.Content;
            if (ReferenceEquals(oldContent, newContent))
                return;

            if (!IsLoaded || oldContent == null || newContent == null ||
                AnimationType == ContentControlAnimation.None ||
                !AnimationPreferences.Enabled ||
                !TransitionDuration.HasTimeSpan || TransitionDuration.TimeSpan <= TimeSpan.Zero ||
                HasNativeWindow(_current))
            {
                ShowImmediately(newContent);
                return;
            }

#if DEBUG
            UiDebugTrace.Navigate(newContent);
            if (PerformanceTelemetry.Enabled)
                PerformanceTelemetry.Record("navigation.page." + newContent.GetType().Name, 0);
            _preparationStartedTick = PerformanceTelemetry.Enabled ? Stopwatch.GetTimestamp() : 0;
#endif

            // Stage the incoming visual tree before starting the dissolve.
            // It must complete DataTemplate creation and layout while invisible.
            if (AnimationType == ContentControlAnimation.SoftReveal)
                _next.Opacity = 0;
#if DEBUG
            using (UiDebugTrace.Measure("page.stage-content", 3))
#endif
                _next.Content = newContent;
            _next.Visibility = Visibility.Hidden;
            _next.IsHitTestVisible = false;
            _transitionPending = true;
            SetValue(IsTransitioningPropertyKey, true);
            int version = ++_transitionVersion;

            // Let the new DataTemplate materialize and layout finish before moving it.
            Dispatcher.BeginInvoke(new Action(() => BeginTransition(version)), DispatcherPriority.Loaded);
        }

        private void BeginTransition(int version)
        {
            if (version != _transitionVersion || !_transitionPending ||
                !IsLoaded || _current == null || _next == null)
                return;

            if (ActualWidth <= 0 || ActualHeight <= 0 ||
                HasNativeWindow(_current) || HasNativeWindow(_next))
            {
                // A WebView2/HwndHost paints in its own HWND, outside WPF's compositor.
                // Never slide two native windows or attempt to capture them.
                FinishTransition();
                return;
            }

#if DEBUG
            if (_preparationStartedTick != 0)
            {
                PerformanceTelemetry.Record("navigation.page.prepare",
                    (Stopwatch.GetTimestamp() - _preparationStartedTick) * 1000.0 / Stopwatch.Frequency, 15);
                _preparationStartedTick = 0;
            }
            using var trace = UiDebugTrace.Measure("page.begin-transition", 3);
#endif

            var oldPresenter = _current;
            var newPresenter = _next;
            var duration = TransitionDuration;
            IEasingFunction easing = AnimationType == ContentControlAnimation.SoftReveal
                ? new SineEase { EasingMode = EasingMode.EaseInOut }
                : new CubicEase { EasingMode = EasingMode.EaseInOut };

            double distance = AnimationType == ContentControlAnimation.SlideToTop ||
                              AnimationType == ContentControlAnimation.SlideToBottom
                ? ActualHeight : ActualWidth;

            double sign = AnimationType == ContentControlAnimation.SlideToRight ||
                          AnimationType == ContentControlAnimation.SlideToBottom ? -1 : 1;

            bool vertical = AnimationType == ContentControlAnimation.SlideToTop ||
                            AnimationType == ContentControlAnimation.SlideToBottom;
            bool swipe = AnimationType != ContentControlAnimation.Fade &&
                         AnimationType != ContentControlAnimation.SoftReveal;

            // Both pages travel the same distance, with no overlapping regions.
            // Parallax kept the old page under the new one and leaked stale controls
            // through transparent views (e.g. Friends tabs).
            if (swipe)
            {
                // Hide scroll thumbs only while both tab pages are sliding.
                // Holding Opacity at zero preserves layout and scroll position.
                HidePageScrollbars(oldPresenter);
                HidePageScrollbars(newPresenter);

                var oldTransform = new TranslateTransform();
                var newTransform = new TranslateTransform();
                oldPresenter.RenderTransform = oldTransform;
                newPresenter.RenderTransform = newTransform;

                var property = vertical ? TranslateTransform.YProperty : TranslateTransform.XProperty;
                double incoming = sign * distance;
                double outgoing = -sign * distance;
                newTransform.SetValue(property, incoming);

                // TranslateTransform runs on the composition path. Avoid opacity
                // animations on two full-page surfaces during a slide.
                _motionTimeline.Add(oldTransform, property, Motion(0, outgoing, duration, easing));
                _motionTimeline.Add(newTransform, property, Motion(incoming, 0, duration, easing));
            }

            // Adjacent pages move as one strip: the outgoing page never paints
            // underneath the incoming page. No snapshots or layout animations.
            Panel.SetZIndex(oldPresenter, 0);
            Panel.SetZIndex(newPresenter, 1);
            newPresenter.Visibility = Visibility.Visible;
            oldPresenter.IsHitTestVisible = false;
            newPresenter.IsHitTestVisible = true;

            if (!swipe)
            {
                _motionTimeline.Add(oldPresenter, OpacityProperty, Motion(1, 0, duration, easing));
                _motionTimeline.Add(newPresenter, OpacityProperty, Motion(0, 1, duration, easing));
            }

            // One clock starts both presenters together and completes once.
            _motionTimeline.Begin(this, OnMotionCompleted);
        }

        private void OnMotionCompleted()
        {
            if (!_transitionPending)
                return;

            int version = _transitionVersion;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_transitionPending && version == _transitionVersion)
                    FinishTransition();
            }), DispatcherPriority.Background);
        }

        private static DoubleAnimation Motion(double from, double to, Duration duration, IEasingFunction easing)
        {
            return new DoubleAnimation(from, to, duration) { EasingFunction = easing };
        }

        private void FinishTransition()
        {
#if DEBUG
            using var trace = UiDebugTrace.Measure("page.finish-transition", 3);
#endif
            RestoreScrollbars();
            ++_transitionVersion;
            if (_current == null || _next == null || !_transitionPending)
            {
                _motionTimeline.Cancel();
                SetValue(IsTransitioningPropertyKey, false);
                return;
            }

            // Hide the outgoing page and establish the final state in the same
            // Dispatcher operation that releases the animation clocks.
            _current.Visibility = Visibility.Collapsed;
            _motionTimeline.Cancel();
            _transitionPending = false;
            SetValue(IsTransitioningPropertyKey, false);
            var previous = _current;
            _current = _next;
            _next = previous;

            // Clear the outgoing visual tree only once the transition has finished.
            Reset(_current);
            _current.Visibility = Visibility.Visible;
            _current.IsHitTestVisible = true;

            Reset(_next);
            _next.Visibility = Visibility.Collapsed;
            _next.IsHitTestVisible = false;
            _next.Content = null;

            if (_hasQueuedContent)
            {
                var queuedContent = _queuedContent;
                _hasQueuedContent = false;
                _queuedContent = null;
                ShowContent(queuedContent);
            }
        }

        private void ShowImmediately(object content)
        {
            _motionTimeline.Cancel();
#if DEBUG
            using var trace = UiDebugTrace.Measure("page.show-immediately", 3);
            UiDebugTrace.Navigate(content);
#endif
            RestoreScrollbars();
            ++_transitionVersion;
            SetValue(IsTransitioningPropertyKey, false);
            _current.Content = content;
            _current.Visibility = Visibility.Visible;
            _current.IsHitTestVisible = true;
            Reset(_current);
            _next.Content = null;
            _next.Visibility = Visibility.Collapsed;
            _next.IsHitTestVisible = false;
            Reset(_next);
        }

        private static bool HasNativeWindow(DependencyObject root)
        {
#if DEBUG
            using (UiDebugTrace.Measure("page.native-scan", 3))
#endif
                return ContainsNativeWindow(root);
        }

        private void HidePageScrollbars(DependencyObject root)
        {
#if DEBUG
            using (UiDebugTrace.Measure("page.scrollbar-scan", 3))
#endif
                HideScrollbars(root);
        }

        private void HideScrollbars(DependencyObject root)
        {
            if (root is ScrollBar scrollBar && _hiddenScrollbars.Add(scrollBar))
            {
                // An animation clock temporarily overrides the opacity source
                // without replacing a Style, binding, or local opacity value.
                scrollBar.BeginAnimation(OpacityProperty, new DoubleAnimation
                {
                    From = 0,
                    To = 0,
                    Duration = new Duration(TimeSpan.Zero),
                    FillBehavior = FillBehavior.HoldEnd
                });
            }

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                HideScrollbars(VisualTreeHelper.GetChild(root, i));
        }

        private void RestoreScrollbars()
        {
            foreach (var scrollBar in _hiddenScrollbars)
                scrollBar.BeginAnimation(OpacityProperty, null);
            _hiddenScrollbars.Clear();
        }

        private static void Reset(ContentPresenter presenter)
        {
            presenter.BeginAnimation(OpacityProperty, null);
            presenter.Opacity = 1;
            presenter.RenderTransform = null;
        }

        private static bool ContainsNativeWindow(DependencyObject element)
        {
            if (element is HwndHost)
                return true;

            int count = VisualTreeHelper.GetChildrenCount(element);
            for (int i = 0; i < count; i++)
            {
                if (ContainsNativeWindow(VisualTreeHelper.GetChild(element, i)))
                    return true;
            }
            return false;
        }
    }
}
