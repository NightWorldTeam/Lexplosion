using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Lexplosion.UI.WPF.Controls;
using Lexplosion.UI.WPF.Core.Tools;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public sealed class GalleryImageTests
    {
        [TestCase(200, true)]
        [TestCase(0, false)]
        public async Task OnlyThumbnailsAreCached(int decodeWidth, bool cached)
        {
            var bytes = CreateImage(400);
            var first = await GalleryImageLoader.LoadAsync(bytes, decodeWidth, CancellationToken.None);
            var second = await GalleryImageLoader.LoadAsync(bytes, decodeWidth, CancellationToken.None);

            Assert.That(first.IsFrozen, Is.True);
            Assert.That(first.PixelWidth, Is.EqualTo(decodeWidth == 0 ? 400 : decodeWidth));
            Assert.That(ReferenceEquals(first, second), Is.EqualTo(cached));
        }

        [TestCase(3840, 2160, 1920, 1080)]
        [TestCase(1080, 1920, 607, 1080)]
        [TestCase(640, 480, 640, 480)]
        public async Task PreviewIsBoundedWithoutUpscaling(int width, int height, int expectedWidth, int maximumHeight)
        {
            var image = await GalleryImageLoader.LoadAsync(CreateImage(width, height), 0, CancellationToken.None);

            Assert.That(image.PixelWidth, Is.EqualTo(expectedWidth));
            Assert.That(image.PixelHeight, Is.LessThanOrEqualTo(maximumHeight));
        }

        [Test]
        public void CancelledRequestDoesNotReturnCachedImage()
        {
            var bytes = CreateImage(400);
            GalleryImageLoader.LoadAsync(bytes, 200, CancellationToken.None).GetAwaiter().GetResult();

            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                Assert.CatchAsync<OperationCanceledException>(async () =>
                    await GalleryImageLoader.LoadAsync(bytes, 200, cancellation.Token));
            }
        }

        [TestCase("https://example.com/image.png", true)]
        [TestCase("http://example.com/image.png", true)]
        [TestCase("file:///C:/image.png", false)]
        [TestCase("https://user:password@example.com/image.png", false)]
        [TestCase("not a URL", false)]
        public void OnlySupportedRemoteUrlsAreAccepted(string url, bool accepted)
        {
            Assert.That(GalleryImageLoader.IsSupportedUrl(url), Is.EqualTo(accepted));
        }

        [Test]
        public void RecycledImagePublishesOnlyTheLatestSourceAndReleasesItWhenHidden()
        {
            var control = new GalleryImage();
            var window = new Window
            {
                Content = control,
                Width = 320,
                Height = 200,
                ShowActivated = false,
                ShowInTaskbar = false
            };

            try
            {
                window.Show();
                window.UpdateLayout();
                var image = (Image)control.FindName("PreviewImage");

                control.ImageData = CreateImage(100);
                control.ImageData = CreateImage(300);

                var frame = new DispatcherFrame();
                var deadline = DateTime.UtcNow.AddSeconds(5);
                var timer = new DispatcherTimer(DispatcherPriority.Background)
                {
                    Interval = TimeSpan.FromMilliseconds(10)
                };
                timer.Tick += (sender, args) =>
                {
                    if (image.Source != null || DateTime.UtcNow >= deadline)
                        frame.Continue = false;
                };

                try
                {
                    timer.Start();
                    Dispatcher.PushFrame(frame);
                }
                finally
                {
                    timer.Stop();
                }

                Assert.That(image.Source, Is.InstanceOf<BitmapSource>());
                Assert.That(((BitmapSource)image.Source).PixelWidth, Is.EqualTo(300));

                control.Visibility = Visibility.Collapsed;
                Assert.That(image.Source, Is.Null);
            }
            finally
            {
                window.Close();
            }
        }

        [TestCase(Stretch.Uniform)]
        [TestCase(Stretch.UniformToFill)]
        public void BothTransitionLayersUseTheRequestedImageStretch(Stretch stretch)
        {
            var control = new GalleryImage { ImageStretch = stretch };
            var current = (Image)control.FindName("PreviewImage");
            var previous = (Image)control.FindName("PreviousImage");
            control.UpdateLayout();

            Assert.That(current.Stretch, Is.EqualTo(stretch));
            Assert.That(previous.Stretch, Is.EqualTo(stretch));
            Assert.That(control.ClipToBounds, Is.True);
        }

        [Test]
        public void AnimatedPreviewKeepsPreviousFrameUntilReplacementAndClearsOnHide()
        {
            var control = new GalleryImage { AnimateChanges = true };
            var window = new Window
            {
                Content = control,
                Width = 320,
                Height = 200,
                ShowActivated = false,
                ShowInTaskbar = false
            };

            try
            {
                window.Show();
                window.UpdateLayout();
                var image = (Image)control.FindName("PreviewImage");
                var previous = (Image)control.FindName("PreviousImage");
                var loadingPanel = (FrameworkElement)control.FindName("LoadingPanel");
                var spinner = (FrameworkElement)control.FindName("Spinner");

                control.ImageData = CreateImage(100);
                Assert.That(loadingPanel.Visibility, Is.EqualTo(Visibility.Visible));
                Assert.That(spinner.Visibility, Is.EqualTo(Visibility.Visible));
                WaitUntil(() => image.Source is BitmapSource bitmap && bitmap.PixelWidth == 100);
                var original = image.Source;

                control.ImageData = CreateImage(200);
                Assert.That(image.Source, Is.SameAs(original));
                Assert.That(loadingPanel.Visibility, Is.EqualTo(Visibility.Collapsed));
                Assert.That(spinner.Visibility, Is.EqualTo(Visibility.Collapsed));

                control.ImageData = CreateImage(300);
                Assert.That(image.Source, Is.SameAs(original));
                Assert.That(loadingPanel.Visibility, Is.EqualTo(Visibility.Collapsed));

                WaitUntil(() => image.Source is BitmapSource bitmap && bitmap.PixelWidth == 300);

                control.Visibility = Visibility.Collapsed;
                Assert.That(image.Source, Is.Null);
                Assert.That(previous.Source, Is.Null);
            }
            finally
            {
                window.Close();
            }
        }

        private static void WaitUntil(Func<bool> condition)
        {
            var frame = new DispatcherFrame();
            var deadline = DateTime.UtcNow.AddSeconds(5);
            var timer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(10)
            };
            timer.Tick += (sender, args) =>
            {
                if (condition() || DateTime.UtcNow >= deadline)
                    frame.Continue = false;
            };

            try
            {
                timer.Start();
                Dispatcher.PushFrame(frame);
            }
            finally
            {
                timer.Stop();
            }

            Assert.That(condition(), Is.True, "Image did not load.");
        }

        private static byte[] CreateImage(int width, int height = 1)
        {
            var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, new byte[width * height * 4], width * 4);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));

            using (var stream = new MemoryStream())
            {
                encoder.Save(stream);
                return stream.ToArray();
            }
        }
    }
}
