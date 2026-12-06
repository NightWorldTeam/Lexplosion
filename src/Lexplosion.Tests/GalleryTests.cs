using System.Collections.Generic;
using Lexplosion.UI.WPF.Core;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    public sealed class GalleryTests
    {
        [Test]
        public void GalleryMovesBetweenImagesAndStopsAtBounds()
        {
            var gallery = new Gallery();
            gallery.ChangeContext(new object[] { "first", "second" }, "first");

            gallery.Prev();
            Assert.That(gallery.SelectedImageSource, Is.EqualTo("first"));
            Assert.That(gallery.HasPrev, Is.False);

            gallery.Next();
            gallery.Next();
            Assert.That(gallery.SelectedImageSource, Is.EqualTo("second"));
            Assert.That(gallery.HasNext, Is.False);

            gallery.Prev();
            Assert.That(gallery.SelectedImageSource, Is.EqualTo("first"));
        }

        [Test]
        public void OpeningAndClosingGalleryPublishesOneStateChangeEach()
        {
            var gallery = new Gallery();
            int changes = 0;
            gallery.StateChanged += () => changes++;

            gallery.ChangeContext(new object[] { "first", "second" }, "second");
            Assert.That(changes, Is.EqualTo(1));

            gallery.CloseImage();
            Assert.That(changes, Is.EqualTo(2));
            Assert.That(gallery.HasSelectedImage, Is.False);
            Assert.That(gallery.HasNext, Is.False);
            Assert.That(gallery.HasPrev, Is.False);
            Assert.That(gallery.ImageSources, Is.Empty);
        }

        [Test]
        public void DuplicateImagesSelectTheExactClickedSource()
        {
            var first = new byte[] { 1, 2, 3 };
            var second = new byte[] { 1, 2, 3 };
            var gallery = new Gallery();

            gallery.ChangeContext(new object[] { first, second }, second);

            Assert.That(gallery.SelectedImageSource, Is.SameAs(second));
            Assert.That(gallery.SelectedImageNumber, Is.EqualTo(2));
            Assert.That(gallery.ImageCount, Is.EqualTo(2));
            Assert.That(gallery.HasNext, Is.False);
        }

        [Test]
        public void ClosingGalleryResetsPositionAndReleasesSources()
        {
            var gallery = new Gallery();
            gallery.ChangeContext(new object[] { null, "first", "second" }, "first");

            Assert.That(gallery.ImageCount, Is.EqualTo(2));
            gallery.Next();
            Assert.That(gallery.SelectedImageNumber, Is.EqualTo(2));

            gallery.CloseImage();

            Assert.That(gallery.SelectedImageNumber, Is.Zero);
            Assert.That(gallery.ImageCount, Is.Zero);
            Assert.That(gallery.ImageSources, Is.Empty);
        }

        [Test]
        public void NavigationSkipsMissingImages()
        {
            var gallery = new Gallery();
            gallery.ChangeContext(new object[] { "first", null, "second", null }, "first");

            Assert.That(gallery.ImageCount, Is.EqualTo(2));
            Assert.That(gallery.SelectedImageNumber, Is.EqualTo(1));

            gallery.Next();

            Assert.That(gallery.SelectedImageSource, Is.EqualTo("second"));
            Assert.That(gallery.SelectedImageNumber, Is.EqualTo(2));
            Assert.That(gallery.HasNext, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MissingContextResetsTheSelection(bool selectInitialImage)
        {
            var gallery = new Gallery();
            gallery.ChangeContext(new object[] { "first" }, "first");

            if (selectInitialImage)
                gallery.ChangeContext(null, null);
            else
                gallery.ChangeContext(null);

            Assert.That(gallery.ImageSources, Is.Empty);
            Assert.That(gallery.SelectedImageSource, Is.Null);
            Assert.That(gallery.ImageCount, Is.Zero);
            Assert.That(gallery.SelectedImageNumber, Is.Zero);
            Assert.That(gallery.HasNext, Is.False);
            Assert.That(gallery.HasPrev, Is.False);
        }

        [Test]
        public void EquivalentByteArraysSelectTheOriginalImage()
        {
            var original = new byte[] { 1, 2, 3 };
            var gallery = new Gallery();
            gallery.ChangeContext(new List<object> { original }, new byte[] { 1, 2, 3 });

            Assert.That(gallery.SelectedImageSource, Is.SameAs(original));
        }
    }
}
