using System;
using System.IO;
using Lexplosion.Logic.Objects;
using Lexplosion.Logic.FileSystem.Installers;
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

        [TestCase("/saves/world/level.dat", true)]
        [TestCase(@"\SAVES\world\region\r.0.0.mca", true)]
        [TestCase("saves", true)]
        [TestCase("config/saves/world", false)]
        [TestCase("saves-backup/world", false)]
        public void CleanupRecognizesWorldPaths(string path, bool expected)
        {
            Assert.That(InstanceInstaller.IsWorldSavePath(path), Is.EqualTo(expected));
        }

        [Test]
        public void ArchiveUpdateProtectsExistingWorldsButAllowsNewOnes()
        {
            Directory.CreateDirectory(Path.Combine(_root, "saves", "My World"));
            var worlds = InstanceInstaller.GetExistingWorlds(_root);
            Directory.CreateDirectory(Path.Combine(_root, "saves", "New World"));

            Assert.That(InstanceInstaller.IsExistingWorldPath("saves/My World/level.dat", worlds), Is.True);
            Assert.That(InstanceInstaller.IsExistingWorldPath(@"\SAVES\my world\region\r.0.0.mca", worlds), Is.True);
            Assert.That(InstanceInstaller.IsExistingWorldPath("saves/My World/new-file.dat", worlds), Is.True);
            Assert.That(InstanceInstaller.IsExistingWorldPath("saves/New World/level.dat", worlds), Is.False);
            Assert.That(InstanceInstaller.IsExistingWorldPath("config/My World", worlds), Is.False);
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
