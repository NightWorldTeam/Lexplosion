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
    [TemplatePart(Name = PART_LINE_NAME, Type = typeof(Border))]
    [TemplatePart(Name = PART_HEADER_NAME, Type = typeof(Border))]
    public class UIUnderlineTabControl : TabControl
    {
        private const string PART_LINE_NAME = "PART_Line";
        private const string PART_HEADER_NAME = "PART_Header";

        private Grid _cachedContentHost;
        private readonly System.Collections.Generic.Dictionary<object, ContentPresenter> _cachedContent = new();

        public static readonly DependencyProperty KeepContentAliveProperty = DependencyProperty.Register(
            nameof(KeepContentAlive), typeof(bool), typeof(UIUnderlineTabControl), new PropertyMetadata(false));

        public bool KeepContentAlive
        {
            get => (bool)GetValue(KeepContentAliveProperty);
            set => SetValue(KeepContentAliveProperty, value);
        }

        private Border _line;
        private Border _header;
        private TranslateTransform _linePosition;
        private bool _contentUpdatePending;
        private ScaleTransform _lineScale;
        private bool _lineInitialized;

        private TabItem _selectedTabItem;
        private bool _underlineUpdatePending;
        private int _displayedIndex = -1;
        private AnimatedContentControl _animatedContent;

        #region Dependency Properties

        // Set to false for pages hosting HWND controls (for example WebView2).
        // Existing uses retain their animated underline and content by default.
        public static readonly DependencyProperty EnableAnimationsProperty =
            DependencyProperty.Register(nameof(EnableAnimations), typeof(bool), typeof(UIUnderlineTabControl),
                new FrameworkPropertyMetadata(true));

        public bool EnableAnimations
        {
            get => (bool)GetValue(EnableAnimationsProperty);
            set => SetValue(EnableAnimationsProperty, value);
        }

        // Allows disabling only the content slide while preserving the underline motion.
        public static readonly DependencyProperty ContentAnimationProperty =
            DependencyProperty.Register(nameof(ContentAnimation), typeof(ContentControlAnimation),
                typeof(UIUnderlineTabControl),
                new FrameworkPropertyMetadata(ContentControlAnimation.SlideToLeft,
                    (d, e) => ((UIUnderlineTabControl)d).UpdateContentDirection(false)));

        public ContentControlAnimation ContentAnimation
        {
            get => (ContentControlAnimation)GetValue(ContentAnimationProperty);
            set => SetValue(ContentAnimationProperty, value);
        }

        // The XAML template uses the resolved direction, leaving ContentAnimation
        // as the caller's preferred forward direction.
        private static readonly DependencyPropertyKey EffectiveContentAnimationPropertyKey =
            DependencyProperty.RegisterReadOnly(nameof(EffectiveContentAnimation),
                typeof(ContentControlAnimation), typeof(UIUnderlineTabControl),
                new FrameworkPropertyMetadata(ContentControlAnimation.SlideToLeft));

        public static readonly DependencyProperty EffectiveContentAnimationProperty =
            EffectiveContentAnimationPropertyKey.DependencyProperty;

        public ContentControlAnimation EffectiveContentAnimation =>
            (ContentControlAnimation)GetValue(EffectiveContentAnimationProperty);

        // SelectedContent is updated by TabControl during selection. Keep the
        // displayed page separate to coalesce selection and binding updates.
        private static readonly DependencyPropertyKey DisplayedContentPropertyKey =
            DependencyProperty.RegisterReadOnly(nameof(DisplayedContent), typeof(object),
                typeof(UIUnderlineTabControl), new FrameworkPropertyMetadata(null));

        public static readonly DependencyProperty DisplayedContentProperty =
            DisplayedContentPropertyKey.DependencyProperty;

        public object DisplayedContent => GetValue(DisplayedContentProperty);

        public static readonly DependencyProperty TabPanelPaddingProperty
            = DependencyProperty.Register("TabPanelPadding", typeof(Thickness), typeof(UIUnderlineTabControl),
                new FrameworkPropertyMetadata(
                    defaultValue: new Thickness(),
                    FrameworkPropertyMetadataOptions.AffectsParentMeasure,
                    propertyChangedCallback: OnTabPanelPadding));

        public Thickness TabPanelPadding
        {
            get => (Thickness)GetValue(TabPanelPaddingProperty);
            set => SetValue(TabPanelPaddingProperty, value);
        }


        #endregion Dependency Properties


        #region Constructors


        static UIUnderlineTabControl()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(UIUnderlineTabControl), new FrameworkPropertyMetadata(typeof(UIUnderlineTabControl)));
        }

        public UIUnderlineTabControl()
        {
            Loaded += (sender, e) =>
            {
                // A preselected item may have received its content after
                // OnApplyTemplate without raising another selection event.
                QueueContentNavigation();
                QueueUnderlineUpdate();
            };
            ItemContainerGenerator.StatusChanged += (sender, e) =>
            {
                if (ItemContainerGenerator.Status == GeneratorStatus.ContainersGenerated)
                    QueueUnderlineUpdate();
            };
            Unloaded += OnUnloaded;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            CancelUnderlineMotion();
            _lineInitialized = false;
            _cachedContentHost?.Children.Clear();
            _cachedContent.Clear();
            if (_selectedTabItem != null)
                _selectedTabItem.SizeChanged -= OnTabItemSizeChanged;
        }


        #endregion Constructors


        #region Public & Protected Methods


        protected override void OnInitialized(EventArgs e)
        {
            //Runtime.DebugWrite(nameof(OnInitialized));
            base.OnInitialized(e);
        }

        public override void OnApplyTemplate()
        {
#if DEBUG
            using var trace = UiDebugTrace.Measure("tabs.apply-template", 3);
#endif
            CancelUnderlineMotion();
            _lineInitialized = false;
            if (_selectedTabItem != null)
                _selectedTabItem.SizeChanged -= OnTabItemSizeChanged;

            _cachedContentHost?.Children.Clear();
            _cachedContent.Clear();
            if (_animatedContent != null)
                _animatedContent.TransitionCompleted -= OnContentTransitionCompleted;

            base.OnApplyTemplate();
            _animatedContent = GetTemplateChild("PART_AnimatedContent") as AnimatedContentControl;
            if (_animatedContent != null)
                _animatedContent.TransitionCompleted += OnContentTransitionCompleted;
            _cachedContentHost = Template.FindName("PART_CachedContent", this) as Grid;

            _line = Template.FindName(PART_LINE_NAME, this) as Border;
            var transform = _line?.RenderTransform as TransformGroup;
            if (transform?.IsFrozen == true)
            {
                transform = transform.CloneCurrentValue();
                _line.RenderTransform = transform;
            }

            _lineScale = transform?.Children.Count == 2 ? transform.Children[0] as ScaleTransform : null;
            _linePosition = transform?.Children.Count == 2 ? transform.Children[1] as TranslateTransform : null;
            _header = Template.FindName(PART_HEADER_NAME, this) as Border;
            if (_header != null)
                _header.Padding = TabPanelPadding;

            // TabItem widths become valid after the template's initial layout pass.
            QueueContentNavigation();
            QueueUnderlineUpdate();
        }

        protected override void OnSelectionChanged(SelectionChangedEventArgs e)
        {
#if DEBUG
            using (UiDebugTrace.Measure("tabs.selection", 3))
#endif
                base.OnSelectionChanged(e);

            if (ReferenceEquals(e.OriginalSource, this))
            {
                QueueContentNavigation();
                QueueUnderlineUpdate();
            }
        }

        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);

            // The old template bound directly to SelectedContent. Since the
            // delayed-content refactor, a change after OnSelectionChanged
            // (e.g. late item content or template realization) could be lost.
            // Observe the actual DP as well as the tab selection.
            if (e.Property == SelectedContentProperty &&
                !ReferenceEquals(e.OldValue, e.NewValue))
            {
                QueueContentNavigation();
                QueueUnderlineUpdate();
            }
        }

        private void UpdateContentDirection(bool backwards)
        {
            var direction = ContentAnimation;
            if (backwards)
            {
                switch (direction)
                {
                    case ContentControlAnimation.LiveSlideToLeft:
                        direction = ContentControlAnimation.LiveSlideToRight;
                        break;
                    case ContentControlAnimation.LiveSlideToRight:
                        direction = ContentControlAnimation.LiveSlideToLeft;
                        break;
                    case ContentControlAnimation.SlideToLeft:
                        direction = ContentControlAnimation.SlideToRight;
                        break;
                    case ContentControlAnimation.SlideToRight:
                        direction = ContentControlAnimation.SlideToLeft;
                        break;
                    case ContentControlAnimation.SlideToTop:
                        direction = ContentControlAnimation.SlideToBottom;
                        break;
                    case ContentControlAnimation.SlideToBottom:
                        direction = ContentControlAnimation.SlideToTop;
                        break;
                }
            }

            SetValue(EffectiveContentAnimationPropertyKey, direction);
        }

        private void QueueContentNavigation()
        {
            if (!IsLoaded || DisplayedContent == null || (KeepContentAlive && _cachedContent.Count == 0))
            {
                ApplyDisplayedContent(SelectedContent);
                return;
            }

            bool liveSlide = AnimatedContentControl.IsLiveSlide(ContentAnimation);
            if (_contentUpdatePending || ReferenceEquals(DisplayedContent, SelectedContent) ||
                (!liveSlide && IsContentTransitionActive()))
                return;

            _contentUpdatePending = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _contentUpdatePending = false;
                if (IsLoaded && (AnimatedContentControl.IsLiveSlide(ContentAnimation) || !IsContentTransitionActive()))
                    ApplyDisplayedContent(SelectedContent);
            }), liveSlide ? DispatcherPriority.DataBind : DispatcherPriority.Background);
        }

        /// <summary>
        /// Lets a visible transition finish before publishing the latest requested tab.
        /// The header selection remains responsive, and intermediate requests are discarded.
        /// </summary>
        private bool IsContentTransitionActive()
        {
            return !KeepContentAlive && EnableAnimations && AnimationPreferences.Enabled &&
                _animatedContent?.IsTransitioning == true;
        }

        private void OnContentTransitionCompleted(object sender, EventArgs e)
        {
            if (IsLoaded)
                QueueContentNavigation();
        }

        private void ApplyDisplayedContent(object content)
        {
            if (KeepContentAlive && _cachedContentHost != null)
                ShowCachedContent(content);

            if (ReferenceEquals(DisplayedContent, content))
                return;

            bool backwards = _displayedIndex >= 0 && SelectedIndex >= 0 && SelectedIndex < _displayedIndex;
            UpdateContentDirection(backwards);
            _displayedIndex = SelectedIndex;

#if DEBUG
            UiDebugTrace.Navigate(content);
            if (PerformanceTelemetry.Enabled && content != null)
                PerformanceTelemetry.Record("navigation.tabs." + content.GetType().Name, 0);
            using (UiDebugTrace.Measure("tabs.commit", 3))
#endif
                SetValue(DisplayedContentPropertyKey, content);

#if DEBUG
            if (PerformanceTelemetry.Enabled && !ReferenceEquals(DisplayedContent, SelectedContent))
                PerformanceTelemetry.Record("navigation.tabs.content-mismatch", 0);
#endif
        }

        /// <summary>
        /// Keeps visited native-host tabs attached until the owning page is unloaded.
        /// </summary>
        private void ShowCachedContent(object content)
        {
            foreach (var pair in _cachedContent)
            {
                if (!ReferenceEquals(pair.Key, content))
                    pair.Value.Visibility = Visibility.Collapsed;
            }

            if (content == null)
                return;

            if (!_cachedContent.TryGetValue(content, out var selected))
            {
                selected = new ContentPresenter { Content = content };
                _cachedContent.Add(content, selected);
                _cachedContentHost.Children.Add(selected);
            }

            selected.Visibility = Visibility.Visible;
        }

        private void QueueUnderlineUpdate()
        {
            if (_underlineUpdatePending) return;
            _underlineUpdatePending = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _underlineUpdatePending = false;
                if (IsLoaded && ItemContainerGenerator.Status == GeneratorStatus.ContainersGenerated)
                {
                    if (SelectedIndex < 0 && Items.Count > 0)
                        SelectedIndex = 0;

                    UpdateUnderline();
                }
            }), DispatcherPriority.Loaded);
        }

        private void UpdateUnderline()
        {
#if DEBUG
            using (UiDebugTrace.Measure("tabs.underline", 3))
#endif
            {
            if (_selectedTabItem != null)
                _selectedTabItem.SizeChanged -= OnTabItemSizeChanged;

            // During initialization or a collection reset there may be no selected tab.
            // ContainerFromIndex(-1) can throw inside WPF's RealizedItemBlock.ContainerAt.
            if (SelectedIndex < 0 || SelectedIndex >= Items.Count)
            {
                return;
            }

            _selectedTabItem = ItemContainerGenerator.ContainerFromIndex(SelectedIndex) as TabItem
                               ?? SelectedItem as TabItem;
            if (_selectedTabItem == null || _line == null)
            {
                return;
            }

            _selectedTabItem.SizeChanged += OnTabItemSizeChanged;
            var padding = GetTemplateBorderPadding(_selectedTabItem);
            var width = Math.Max(0, _selectedTabItem.ActualWidth - padding.Left - padding.Right);
            MoveLine(padding.Left, width);
            }
        }

        #endregion Public & Protected Methods


        #region Private Methods


        /// <summary>
        /// Вызывается при изменении размера TabItem.
        /// </summary>
        private void OnTabItemSizeChanged(object sender, SizeChangedEventArgs e)
        {
            QueueUnderlineUpdate();
        }


        /// <summary>
        /// Перемещает линию позиционируя её центрально относительно выбранной вкладки
        /// </summary>
        private void MoveLine(double tabPaddingLeft, double width)
        {
            var sumWidth = tabPaddingLeft;
            var iterCount = 0;
            foreach (var obj in ItemContainerGenerator.Items)
            {
                FrameworkElement element;
                if (!(obj is FrameworkElement))
                {
                    element = ItemContainerGenerator.ContainerFromItem(obj) as FrameworkElement;
                }
                else
                {
                    element = obj as FrameworkElement;
                }

                if (iterCount == SelectedIndex)
                {
                    break;
                }

                if (element != null) sumWidth += element.ActualWidth;
                iterCount++;
            }

            UpdateUnderlineGeometry(sumWidth, width);
        }

        private static void OnTabPanelPadding(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (e.NewValue == e.OldValue) return;

            var instance = (UIUnderlineTabControl)d;
            if (instance._header != null)
                instance._header.Padding = (Thickness)e.NewValue;

            instance.QueueUnderlineUpdate();
        }

        private static Thickness GetTemplateBorderPadding(FrameworkElement element)
        {
            if (element is TabItem)
            {
                var tabItem = element as TabItem;
                var border = tabItem.Template?.FindName("Border", tabItem) as Border;

                if (border != null)
                {
                    return border.Padding;
                }
                else
                {
                    Runtime.DebugWrite("Border for tabitem not found");
                }
            }
            return new Thickness(0);
        }

        /// <summary>
        /// Animates position and visual width without invalidating layout on every frame.
        /// The base values always describe the selected tab.
        /// </summary>
        private void UpdateUnderlineGeometry(double left, double width)
        {
            if (_linePosition == null || _lineScale == null || width <= 0)
                return;

            bool animate = _lineInitialized && IsLoaded && EnableAnimations && AnimationPreferences.Enabled;
            var destination = (double)_linePosition.GetAnimationBaseValue(TranslateTransform.XProperty);
            if (animate && Math.Abs(destination - left) < 0.5 && Math.Abs(_line.Width - width) < 0.5)
                return;

            var currentLeft = _linePosition.X;
            var currentWidth = _line.Width * _lineScale.ScaleX;
            CancelUnderlineMotion();

            _line.Width = width;
            _lineScale.ScaleX = 1;
            _linePosition.X = left;
            _lineInitialized = true;

            if (!animate)
                return;

            var duration = TimeSpan.FromMilliseconds(200);
            var easing = new CubicEase { EasingMode = EasingMode.EaseInOut };
            var positionMotion = new DoubleAnimation(currentLeft, left, duration)
            {
                EasingFunction = easing,
                FillBehavior = FillBehavior.Stop
            };
#if DEBUG
            positionMotion.Completed += (sender, args) =>
            {
                if (PerformanceTelemetry.Enabled)
                    PerformanceTelemetry.Record("navigation.tabs.motion.completed", 0);
            };
#endif
            var widthMotion = new DoubleAnimation(currentWidth / width, 1, duration)
            {
                EasingFunction = easing,
                FillBehavior = FillBehavior.Stop
            };

            _linePosition.BeginAnimation(TranslateTransform.XProperty, positionMotion, HandoffBehavior.SnapshotAndReplace);
            _lineScale.BeginAnimation(ScaleTransform.ScaleXProperty, widthMotion, HandoffBehavior.SnapshotAndReplace);
        }

        private void CancelUnderlineMotion()
        {
            _linePosition?.BeginAnimation(TranslateTransform.XProperty, null);
            _lineScale?.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        }

        #endregion Private Methods
    }
}
