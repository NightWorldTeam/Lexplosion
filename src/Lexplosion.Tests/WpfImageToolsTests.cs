using System.IO;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lexplosion.UI.WPF.Core.Tools;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public sealed class WpfImageToolsTests
    {
        [TestCase(32, true)]
        [TestCase(300, false)]
        public void OnlySmallImagesAreCached(int width, bool cached)
        {
            var bytes = CreateImage(width);

            var first = ImageTools.ToImage(bytes);
            var second = ImageTools.ToImage(bytes);

            Assert.That(first.IsFrozen, Is.True);
            Assert.That(first.PixelWidth, Is.EqualTo(width));
            Assert.That(ReferenceEquals(first, second), Is.EqualTo(cached));
        }

        [Test]
        public void WorkerPreparationCanBeReusedOnTheUiThread()
        {
            var bytes = CreateImage(32);

            ImageTools.PrepareImagesAsync(new[] { bytes }, CancellationToken.None).GetAwaiter().GetResult();

            var image = ImageTools.ToImage(bytes);
            Assert.That(image.IsFrozen, Is.True);
            Assert.That(image.PixelWidth, Is.EqualTo(32));
            Assert.That(ImageTools.ToImage(bytes), Is.SameAs(image));
        }

        private static byte[] CreateImage(int width)
        {
            var bitmap = BitmapSource.Create(width, 1, 96, 96, PixelFormats.Bgra32, null, new byte[width * 4], width * 4);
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
