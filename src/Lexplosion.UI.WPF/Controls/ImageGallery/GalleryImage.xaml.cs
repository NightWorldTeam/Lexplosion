using Lexplosion.UI.WPF.Core.Tools;
using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
            CancelLoad();
            StartLoad();
        }

        private async void StartLoad()
        {
            if (!IsLoaded || !IsVisible || ImageData == null || _request != null || PreviewImage.Source != null)
                return;

            var request = new CancellationTokenSource();
            _request = request;
            var source = ImageData;
            var width = DecodeWidth;

            ErrorText.Visibility = Visibility.Collapsed;
            LoadingPanel.Visibility = Visibility.Visible;
            Spinner.Visibility = width == 0 ? Visibility.Visible : Visibility.Collapsed;
            Spinner.IsActive = width == 0;

            try
            {
                await Dispatcher.Yield(DispatcherPriority.Background);
                var image = await GalleryImageLoader.LoadAsync(source, width, request.Token);

                if (ReferenceEquals(_request, request))
                    PreviewImage.Source = image;
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested)
            {
            }
            catch (Exception error)
            {
                if (ReferenceEquals(_request, request))
                {
                    ErrorText.Visibility = Visibility.Visible;
                    Runtime.DebugWrite("Gallery image load failed: " + error.GetType().Name);
                }
            }
            finally
            {
                if (ReferenceEquals(_request, request))
                {
                    _request = null;
                    LoadingPanel.Visibility = Visibility.Collapsed;
                    Spinner.IsActive = false;
                }

                request.Dispose();
            }
        }

        private void CancelLoad()
        {
            var request = _request;
            _request = null;
            request?.Cancel();

            if (PreviewImage == null)
                return;

            PreviewImage.Source = null;
            LoadingPanel.Visibility = Visibility.Collapsed;
            Spinner.IsActive = false;
            ErrorText.Visibility = Visibility.Collapsed;
        }
    }
}
