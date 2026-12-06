using System;
using System.Globalization;
using Lexplosion.Logic.Objects.Modrinth;
using Lexplosion.UI.WPF.Core.Converters;
using Lexplosion.UI.WPF.Extensions;
using Newtonsoft.Json;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    public sealed class AddonCatalogMetadataTests
    {
        [TestCase(0, "0")]
        [TestCase(9999, "9999")]
        [TestCase(10000, "10k")]
        [TestCase(125000, "125k")]
        [TestCase(750000, "750k")]
        [TestCase(1000000, "1M")]
        [TestCase(294900000, "294.9M")]
        [TestCase(259400000, "259.4M")]
        [TestCase(141800000, "141.8M")]
        [TestCase(1000000000, "1B")]
        public void DownloadCountsUseCorrectMagnitude(int count, string expected)
        {
            var culture = CultureInfo.InvariantCulture;
            var converter = new PositiveIntToShortStringConverter();

            Assert.That(converter.Convert(count, typeof(string), null!, culture), Is.EqualTo(expected));
            Assert.That(((long)count).LongToString(culture), Is.EqualTo(expected));
        }

        [Test]
        public void ModrinthSearchMetadataSurvivesProjectConversion()
        {
            const string json = "{\"project_id\":\"example\",\"versions\":[\"1.21\",\"1.21.5\"],\"categories\":[\"fabric\",\"quilt\",\"library\"],\"date_created\":\"2025-01-01T00:00:00Z\"}";
            var hit = JsonConvert.DeserializeObject<ModrinthCtalogUnit>(json)!;
            var project = new ModrinthProjectInfo(hit);

            Assert.That(project.GameVersions, Is.EqualTo(new[] { "1.21", "1.21.5" }));
            Assert.That(project.Loaders, Is.EqualTo(new[] { "fabric", "quilt" }));
            Assert.That(project.DateCreated, Is.EqualTo("2025-01-01T00:00:00Z"));
        }
    }
}
