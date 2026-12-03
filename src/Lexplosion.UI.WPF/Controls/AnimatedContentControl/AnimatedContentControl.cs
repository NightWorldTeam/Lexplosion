using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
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
    public class AnimatedContentControl : ContentControl
    {
        private const double EntranceOffset = 24;
        private ContentPresenter _presenter;
        private readonly WpfMotionTimeline _motionTimeline = new();
        private int _transitionVersion;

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
            Unloaded += (sender, args) => StopTransition();
        }

        public override void OnApplyTemplate()
        {
            StopTransition();
            base.OnApplyTemplate();

            _presenter = GetTemplateChild("PART_FirstContent") as ContentPresenter;
            if (_presenter != null)
                _presenter.Content = Content;
        }

        protected override void OnContentChanged(object oldContent, object newContent)
        {
            base.OnContentChanged(oldContent, newContent);

            if (_presenter == null)
                return;

            StopTransition();
            bool animate = IsLoaded && oldContent != null && newContent != null &&
                AnimationType != ContentControlAnimation.None && AnimationPreferences.Enabled &&
                TransitionDuration.HasTimeSpan && TransitionDuration.TimeSpan > TimeSpan.Zero;

            // Publish the selected page before starting any visual transition.
            // There is no hidden incoming page or outgoing visual tree to retain.
#if DEBUG
            UiDebugTrace.Navigate(newContent is FrameworkElement view ? view.DataContext : newContent);
            using (UiDebugTrace.Measure("page.stage-content", 3))
#endif
                _presenter.Content = newContent;

            if (!animate)
                return;

            var animation = AnimationType;
            var duration = TransitionDuration;
            int version = _transitionVersion;

            // Prepare only the visual entrance. Loading is owned by the page and
            // starts independently after its initial layout/rendering.
            SetValue(IsTransitioningPropertyKey, true);
            Dispatcher.BeginInvoke(new Action(() => BeginEntrance(version, animation, duration)), DispatcherPriority.Loaded);
        }

        private void BeginEntrance(int version, ContentControlAnimation animation, Duration duration)
        {
            if (version != _transitionVersion || !IsLoaded || _presenter == null)
                return;

            if (!AnimationPreferences.Enabled || ContainsNativeWindow(_presenter))
            {
                StopTransition();
                return;
            }

            IEasingFunction easing = new CubicEase { EasingMode = EasingMode.EaseOut };
            if (animation == ContentControlAnimation.Fade || animation == ContentControlAnimation.SoftReveal)
            {
                _motionTimeline.Add(_presenter, OpacityProperty, Motion(0.85, 1, duration, easing));
            }
            else
            {
                var transform = new TranslateTransform();
                _presenter.RenderTransform = transform;
                var property = animation == ContentControlAnimation.SlideToTop ||
                    animation == ContentControlAnimation.SlideToBottom
                    ? TranslateTransform.YProperty : TranslateTransform.XProperty;
                var offset = animation == ContentControlAnimation.SlideToRight ||
                    animation == ContentControlAnimation.SlideToBottom
                    ? -EntranceOffset : EntranceOffset;

                _motionTimeline.Add(transform, property, Motion(offset, 0, duration, easing));
            }

            _motionTimeline.Begin(this, () =>
            {
                if (version == _transitionVersion)
                    StopTransition();
            });
        }

        private void StopTransition()
        {
            ++_transitionVersion;
            _motionTimeline.Cancel();

            if (_presenter != null)
                _presenter.RenderTransform = null;

            SetValue(IsTransitioningPropertyKey, false);
        }

        private static DoubleAnimation Motion(double from, double to, Duration duration, IEasingFunction easing)
        {
            return new DoubleAnimation(from, to, duration) { EasingFunction = easing };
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
