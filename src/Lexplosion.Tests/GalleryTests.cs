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
        public void EquivalentByteArraysSelectTheOriginalImage()
        {
            var original = new byte[] { 1, 2, 3 };
            var gallery = new Gallery();
            gallery.ChangeContext(new List<object> { original }, new byte[] { 1, 2, 3 });

            Assert.That(gallery.SelectedImageSource, Is.SameAs(original));
        }
    }
}
