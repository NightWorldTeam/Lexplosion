using System;
using System.Linq;
using Lexplosion.Logic.Objects.Curseforge;
using Lexplosion.UI.WPF.Mvvm.Models.AddonsRepositories;
using Newtonsoft.Json;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    public sealed class AddonGalleryTests
    {
        [Test]
        public void CurseforgeProjectIncludesScreenshotUrls()
        {
            const string json = "{\"id\":123,\"screenshots\":[{\"id\":1,\"thumbnailUrl\":\"https://example.com/thumb.png\",\"url\":\"https://example.com/full.png\"}]}";
            var project = JsonConvert.DeserializeObject<CurseforgeAddonInfo>(json)!;

            Assert.That(project.screenshots, Has.Count.EqualTo(1));
            Assert.That(project.screenshots[0].url, Is.EqualTo("https://example.com/full.png"));

            var page = new AddonPageData("", project.screenshots.Select(screenshot => screenshot.url),
                Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>());

            Assert.That(page.Images, Is.EqualTo(new[] { "https://example.com/full.png" }));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("not a URL")]
        [TestCase("http://example.com/image.png")]
        [TestCase("file:///C:/image.png")]
        [TestCase("https://user:password@example.com/image.png")]
        public void InvalidGalleryUrlsAreExcluded(string? url)
        {
            var page = new AddonPageData("", new[] { url! }, Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>());

            Assert.That(page.Images, Is.Empty);
        }

        [Test]
        public void DuplicateGalleryUrlsAreRemovedWithoutChangingOrderOrPathCase()
        {
            const string first = "https://example.com/Image.png";
            const string second = "https://example.com/image.png";
            var page = new AddonPageData("", new[] { first, second, first }, Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>());

            Assert.That(page.Images, Is.EqualTo(new[] { first, second }));
        }
    }
}
