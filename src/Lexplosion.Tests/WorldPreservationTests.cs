using System;
using System.IO;
using Lexplosion.Logic.Objects;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    public sealed class WorldPreservationTests
    {
        private string _root;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(_root, true);
        }

        [TestCase("saves/")]
        [TestCase("saves/world/..")]
        [TestCase("../other")]
        [TestCase("saves/world/region")]
        [TestCase("")]
        public void MapRemovalPreservesWorldsWhenPathIsNotAWorld(string path)
        {
            string world = Path.Combine(_root, "saves", "world");
            string region = Path.Combine(world, "region");
            string other = Path.Combine(_root, "other");
            Directory.CreateDirectory(region);
            Directory.CreateDirectory(other);

            var addon = new InstalledAddonInfo { Type = AddonType.Maps, Path = path };
            addon.RemoveFromDir(_root + Path.DirectorySeparatorChar);

            Assert.That(Directory.Exists(region), Is.True);
            Assert.That(Directory.Exists(other), Is.True);
        }

        [Test]
        public void MapRemovalDeletesOnlySpecifiedWorld()
        {
            string first = Path.Combine(_root, "saves", "first");
            string second = Path.Combine(_root, "saves", "second");
            Directory.CreateDirectory(first);
            Directory.CreateDirectory(second);

            var addon = new InstalledAddonInfo { Type = AddonType.Maps, Path = "saves/first" };
            addon.RemoveFromDir(_root + Path.DirectorySeparatorChar);

            Assert.That(Directory.Exists(first), Is.False);
            Assert.That(Directory.Exists(second), Is.True);
        }
    }
}
