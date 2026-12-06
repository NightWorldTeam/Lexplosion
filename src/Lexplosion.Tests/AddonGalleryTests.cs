using System;
using System.Linq;
using System.Collections.Generic;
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

        [TestCase("https://example.com/original.png", "https://example.com/preview.webp", "https://example.com/original.png")]
        [TestCase(null, "https://example.com/preview.webp", "https://example.com/preview.webp")]
        [TestCase("http://example.com/original.png", "https://example.com/preview.webp", "https://example.com/preview.webp")]
        [TestCase("https://user:password@example.com/original.png", "https://example.com/preview.webp", "https://example.com/preview.webp")]
        [TestCase(null, "file:///C:/image.png", null)]
        public void ModrinthGalleryPrefersValidOriginalImage(string? original, string? preview, string? expected)
        {
            var image = new Dictionary<string, string>();
            if (original != null)
                image.Add("raw_url", original);

            if (preview != null)
                image.Add("url", preview);

            Assert.That(AddonPageData.GetModrinthGalleryImageUrl(image), Is.EqualTo(expected));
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
