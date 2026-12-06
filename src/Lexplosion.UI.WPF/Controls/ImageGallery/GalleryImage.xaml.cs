using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Tools;
using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Lexplosion.UI.WPF.Controls
{
    /// <summary>
    /// Displays one gallery image and owns the lifetime of its asynchronous request.
    /// Recycled or hidden views cannot publish an outdated image.
    /// </summary>
    public partial class GalleryImage : UserControl
    {
        private CancellationTokenSource _request;
        private int _transitionVersion;

        public static readonly DependencyProperty AnimateChangesProperty =
            DependencyProperty.Register(nameof(AnimateChanges), typeof(bool), typeof(GalleryImage),
                new PropertyMetadata(false));

        public bool AnimateChanges
        {
            get => (bool)GetValue(AnimateChangesProperty);
            set => SetValue(AnimateChangesProperty, value);
        }

        public static readonly DependencyProperty ImageDataProperty =
            DependencyProperty.Register(nameof(ImageData), typeof(object), typeof(GalleryImage),
                new PropertyMetadata(null, OnRequestChanged));

        public static readonly DependencyProperty DecodeWidthProperty =
            DependencyProperty.Register(nameof(DecodeWidth), typeof(int), typeof(GalleryImage),
                new PropertyMetadata(0, OnRequestChanged));

        public static readonly DependencyProperty ImageStretchProperty =
            DependencyProperty.Register(nameof(ImageStretch), typeof(Stretch), typeof(GalleryImage),
                new PropertyMetadata(Stretch.Uniform));

        public object ImageData
        {
            get => GetValue(ImageDataProperty);
            set => SetValue(ImageDataProperty, value);
        }

        public int DecodeWidth
        {
            get => (int)GetValue(DecodeWidthProperty);
            set => SetValue(DecodeWidthProperty, value);
        }

        public Stretch ImageStretch
        {
            get => (Stretch)GetValue(ImageStretchProperty);
            set => SetValue(ImageStretchProperty, value);
        }

        public GalleryImage()
        {
            InitializeComponent();
            Loaded += (sender, args) => StartLoad();
            Unloaded += (sender, args) => CancelLoad();
            IsVisibleChanged += (sender, args) =>
            {
                if (IsVisible)
                    StartLoad();
                else
                    CancelLoad();
            };
        }

        private static void OnRequestChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            ((GalleryImage)sender).Reload();
        }

        public void Reload()
        {
            bool keepImage = AnimateChanges && DecodeWidth == 0 && ImageData != null && IsLoaded && IsVisible;
            CancelLoad(!keepImage);
            StartLoad(keepImage);
        }

        private async void StartLoad(bool replace = false)
        {
            if (!IsLoaded || !IsVisible || ImageData == null || _request != null || (!replace && PreviewImage.Source != null))
                return;

            var request = new CancellationTokenSource();
            _request = request;
            var source = ImageData;
            var width = DecodeWidth;

            ErrorText.Visibility = Visibility.Collapsed;
            bool showLoading = PreviewImage.Source == null;
            LoadingPanel.Visibility = showLoading ? Visibility.Visible : Visibility.Collapsed;
            bool showSpinner = showLoading && width == 0;
            Spinner.Visibility = showSpinner ? Visibility.Visible : Visibility.Collapsed;
            Spinner.IsActive = showSpinner;

            try
            {
                await Dispatcher.Yield(DispatcherPriority.Background);
                var image = await GalleryImageLoader.LoadAsync(source, width, request.Token);

                if (ReferenceEquals(_request, request))
                    PresentImage(image);
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested)
            {
            }
            catch (Exception error)
            {
                if (ReferenceEquals(_request, request))
                {
                    StopTransition();
                    PreviewImage.Source = null;
                    ErrorText.Visibility = Visibility.Visible;
                    Runtime.DebugWrite("Gallery image load failed: " + error.GetType().Name);
                }
            }
            finally
            {
                if (ReferenceEquals(_request, request))
                {
                    _request = null;
                    HideLoading();
                }

                request.Dispose();
            }
        }

        /// <summary>
        /// Retains only the last displayed frame while a replacement is decoded.
        /// The outgoing frame is released when the fade ends or the view is hidden.
        /// </summary>
        private void PresentImage(ImageSource image)
        {
            StopTransition();

            if (!AnimateChanges || DecodeWidth != 0 || !AnimationPreferences.Enabled || PreviewImage.Source == null)
            {
                PreviewImage.Source = image;
                return;
            }

            PreviousImage.Source = PreviewImage.Source;
            PreviewImage.Source = image;

            int version = _transitionVersion;
            var fade = new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(180)))
            {
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
                FillBehavior = FillBehavior.Stop
            };

            fade.Completed += (sender, args) =>
            {
                if (version == _transitionVersion)
                    StopTransition();
            };

            PreviewImage.BeginAnimation(OpacityProperty, fade, HandoffBehavior.SnapshotAndReplace);
        }

        private void StopTransition()
        {
            _transitionVersion++;
            PreviewImage.BeginAnimation(OpacityProperty, null);
            PreviousImage.Source = null;
        }

        private void CancelLoad(bool clearImage = true)
        {
            var request = _request;
            _request = null;
            request?.Cancel();

            if (PreviewImage == null)
                return;

            StopTransition();

            if (clearImage)
                PreviewImage.Source = null;

            HideLoading();
            ErrorText.Visibility = Visibility.Collapsed;
        }

        private void HideLoading()
        {
            LoadingPanel.Visibility = Visibility.Collapsed;
            Spinner.IsActive = false;
        }
    }
}
