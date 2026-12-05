using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Lexplosion.UI.WPF.Core;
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
    [TemplatePart(Name = "PART_PaintArea", Type = typeof(Rectangle))]
    public class AnimatedContentControl : ContentControl
    {
        private const double RevealOpacity = 0.25;
        private ContentPresenter _presenter;
        private Rectangle _paintArea;
        private int _transitionVersion;

        private static readonly DependencyPropertyKey IsTransitioningPropertyKey =
            DependencyProperty.RegisterReadOnly(nameof(IsTransitioning), typeof(bool),
                typeof(AnimatedContentControl), new PropertyMetadata(false, OnTransitionStateChanged));

        public static readonly DependencyProperty IsTransitioningProperty =
            IsTransitioningPropertyKey.DependencyProperty;

        public bool IsTransitioning => (bool)GetValue(IsTransitioningProperty);

        internal event EventHandler TransitionCompleted;

        private static void OnTransitionStateChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            if (!(bool)e.NewValue && sender is AnimatedContentControl control)
                control.TransitionCompleted?.Invoke(control, EventArgs.Empty);
        }

        public static readonly DependencyProperty AnimationTypeProperty =
            DependencyProperty.Register(nameof(AnimationType), typeof(ContentControlAnimation),
                typeof(AnimatedContentControl),
                new FrameworkPropertyMetadata(ContentControlAnimation.None));

        public ContentControlAnimation AnimationType
        {
            get => (ContentControlAnimation)GetValue(AnimationTypeProperty);
            set => SetValue(AnimationTypeProperty, value);
        }

        public static readonly DependencyProperty RevealStartOpacityProperty =
            DependencyProperty.Register(nameof(RevealStartOpacity), typeof(double),
                typeof(AnimatedContentControl), new FrameworkPropertyMetadata(RevealOpacity),
                value => value is double opacity && opacity >= 0 && opacity <= 1);

        public double RevealStartOpacity
        {
            get => (double)GetValue(RevealStartOpacityProperty);
            set => SetValue(RevealStartOpacityProperty, value);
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
            _paintArea = GetTemplateChild("PART_PaintArea") as Rectangle;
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

            var animation = AnimationType;
            var duration = TransitionDuration;
            int version = _transitionVersion;

            if (animate && IsSlide(animation))
                animate = TryCaptureOutgoingPage();

            // Set the incoming visual state before publication so that the first
            // render cannot briefly show a fully revealed page.
            if (animate)
            {
                PrepareEntrance(animation);
                SetValue(IsTransitioningPropertyKey, true);
            }

            // Publish immediately; the page owns its independent data loading.
#if DEBUG
            UiDebugTrace.Navigate(newContent is FrameworkElement view ? view.DataContext : newContent);
            using (UiDebugTrace.Measure("page.stage-content", 3))
#endif
                _presenter.Content = newContent;

            if (!animate)
                return;

            Dispatcher.BeginInvoke(new Action(() => BeginEntrance(version, animation, duration)), DispatcherPriority.Loaded);
        }

        /// <summary>
        /// Sets the initial composition state without hiding or delaying page layout.
        /// </summary>
        private void PrepareEntrance(ContentControlAnimation animation)
        {
            if (animation == ContentControlAnimation.Fade || animation == ContentControlAnimation.SoftReveal)
            {
                _presenter.Opacity = RevealStartOpacity;
                return;
            }

            bool vertical = IsVertical(animation);
            var distance = vertical ? _presenter.ActualHeight : _presenter.ActualWidth;
            var offset = animation == ContentControlAnimation.SlideToRight ||
                animation == ContentControlAnimation.SlideToBottom ? -distance : distance;

            _presenter.RenderTransform = vertical
                ? new TranslateTransform(0, offset)
                : new TranslateTransform(offset, 0);
            _presenter.Opacity = 0;
            _paintArea.RenderTransform = new TranslateTransform();
            _paintArea.Visibility = Visibility.Visible;
        }

        /// <summary>
        /// Captures the outgoing page once, as in the production transition.
        /// The bitmap does not retain the old page or participate in layout.
        /// </summary>
        private bool TryCaptureOutgoingPage()
        {
            if (_paintArea == null || !_presenter.IsVisible || !_presenter.IsArrangeValid ||
                _presenter.ActualWidth <= 0 || _presenter.ActualHeight <= 0 ||
                ContainsNativeWindow(_presenter))
                return false;

            var dpi = VisualTreeHelper.GetDpi(_presenter);
            int width = (int)Math.Ceiling(_presenter.ActualWidth * dpi.DpiScaleX);
            int height = (int)Math.Ceiling(_presenter.ActualHeight * dpi.DpiScaleY);
            var bitmap = new RenderTargetBitmap(width, height, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            bitmap.Render(_presenter);
            bitmap.Freeze();

            var brush = new ImageBrush(bitmap);
            brush.Freeze();
            _paintArea.Fill = brush;
            return true;
        }

        private static bool IsSlide(ContentControlAnimation animation)
        {
            return animation == ContentControlAnimation.SlideToLeft ||
                animation == ContentControlAnimation.SlideToRight ||
                animation == ContentControlAnimation.SlideToTop ||
                animation == ContentControlAnimation.SlideToBottom;
        }

        private static bool IsVertical(ContentControlAnimation animation)
        {
            return animation == ContentControlAnimation.SlideToTop ||
                animation == ContentControlAnimation.SlideToBottom;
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

            var easing = new SineEase { EasingMode = EasingMode.EaseOut };
            if (animation == ContentControlAnimation.Fade || animation == ContentControlAnimation.SoftReveal)
            {
                var motion = Motion(_presenter.Opacity, 1, duration, easing, version);
                _presenter.Opacity = 1;
                _presenter.BeginAnimation(OpacityProperty, motion);
            }
            else
            {
                var transform = (TranslateTransform)_presenter.RenderTransform;
                var outgoing = (TranslateTransform)_paintArea.RenderTransform;
                var property = IsVertical(animation) ? TranslateTransform.YProperty : TranslateTransform.XProperty;
                var offset = (double)transform.GetValue(property);
                var slideEasing = new CircleEase { EasingMode = EasingMode.EaseInOut };
                var fadeDuration = new Duration(TimeSpan.FromMilliseconds(Math.Min(350, duration.TimeSpan.TotalMilliseconds)));

                var motion = Motion(offset, 0, duration, slideEasing, version);
                transform.SetValue(property, 0d);
                outgoing.SetValue(property, -offset);
                _presenter.Opacity = 1;
                _paintArea.Opacity = 0;

                outgoing.BeginAnimation(property, new DoubleAnimation(0, -offset, duration)
                {
                    EasingFunction = slideEasing,
                    FillBehavior = FillBehavior.Stop
                });
                _paintArea.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, fadeDuration) { FillBehavior = FillBehavior.Stop });
                _presenter.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, fadeDuration) { FillBehavior = FillBehavior.Stop });
                transform.BeginAnimation(property, motion);
            }
        }

        private void StopTransition()
        {
            ++_transitionVersion;

            if (_presenter != null)
            {
                _presenter.BeginAnimation(OpacityProperty, null);
                if (_presenter.RenderTransform is TranslateTransform transform)
                {
                    transform.BeginAnimation(TranslateTransform.XProperty, null);
                    transform.BeginAnimation(TranslateTransform.YProperty, null);
                }

                _presenter.Opacity = 1;
                _presenter.RenderTransform = null;
            }

            if (_paintArea != null)
            {
                _paintArea.Visibility = Visibility.Collapsed;
                _paintArea.BeginAnimation(OpacityProperty, null);
                if (_paintArea.RenderTransform is TranslateTransform outgoing)
                {
                    outgoing.BeginAnimation(TranslateTransform.XProperty, null);
                    outgoing.BeginAnimation(TranslateTransform.YProperty, null);
                }

                _paintArea.RenderTransform = null;
                _paintArea.Opacity = 1;
                _paintArea.Fill = null;
            }

            SetValue(IsTransitioningPropertyKey, false);
        }

        /// <summary>
        /// Animates a single composition property directly and leaves its final base value intact.
        /// </summary>
        private DoubleAnimation Motion(double from, double to, Duration duration, IEasingFunction easing, int version)
        {
            var motion = new DoubleAnimation(from, to, duration)
            {
                EasingFunction = easing,
                FillBehavior = FillBehavior.Stop
            };
            motion.Completed += (sender, args) =>
            {
                if (version == _transitionVersion)
                    StopTransition();
            };

            return motion;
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
