using System;
using System.IO;
using System.Threading;
using Lexplosion.Logic.FileSystem.Installers;
using Lexplosion.Logic.FileSystem;
using Lexplosion.Logic.Objects;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    public sealed class InstallerFileTests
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

        [Test]
        public void MissingDownloadDoesNotDeleteInstalledFile()
        {
            string destination = Path.Combine(_root, "mod.jar");
            File.WriteAllText(destination, "old");

            Assert.Throws<FileNotFoundException>(() => WithDirectory.ReplaceDownloadedFile(Path.Combine(_root, "missing.jar"), destination));
            Assert.That(File.ReadAllText(destination), Is.EqualTo("old"));
        }

        [Test]
        public void LockedDestinationPreservesInstalledFile()
        {
            string source = Path.Combine(_root, "download.jar");
            string destination = Path.Combine(_root, "mod.jar");
            File.WriteAllText(source, "new");
            File.WriteAllText(destination, "old");

            using (var stream = File.Open(destination, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.Throws<IOException>(() => WithDirectory.ReplaceDownloadedFile(source, destination));
            }

            Assert.That(File.ReadAllText(destination), Is.EqualTo("old"));
            Assert.That(File.ReadAllText(source), Is.EqualTo("new"));
        }

        [TestCase("saves/")]
        [TestCase("saves/world/..")]
        [TestCase("../other")]
        [TestCase("")]
        public void MapRemovalDoesNotDeleteAllWorlds(string path)
        {
            string instance = Path.Combine(_root, "instance");
            string world = Path.Combine(instance, "saves", "world");
            string other = Path.Combine(_root, "other");
            Directory.CreateDirectory(world);
            Directory.CreateDirectory(other);

            var addon = new InstalledAddonInfo { Type = AddonType.Maps, Path = path };
            addon.RemoveFromDir(instance + Path.DirectorySeparatorChar);

            Assert.That(Directory.Exists(world), Is.True);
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

        [Test]
        public void ArchiveCleanupKeepsCurrentFilesAndWorldSaves()
        {
            string instance = Path.Combine(_root, "instance");
            Directory.CreateDirectory(Path.Combine(instance, "mods"));
            Directory.CreateDirectory(Path.Combine(instance, "saves", "world"));
            string keep = Path.Combine(instance, "mods", "keep.jar");
            string obsolete = Path.Combine(instance, "mods", "old.jar");
            string world = Path.Combine(instance, "saves", "world", "level.dat");
            string outside = Path.Combine(_root, "other.jar");
            foreach (string file in new[] { keep, obsolete, world, outside })
            {
                File.WriteAllText(file, "data");
            }

            InstanceInstaller.RemoveObsoleteInstanceFiles(instance,
                new[] { "/mods/KEEP.jar", "/mods/old.jar", "/saves/world/level.dat", "/../other.jar" },
                new[] { @"\mods\keep.jar" }, CancellationToken.None);

            Assert.That(File.Exists(keep), Is.True);
            Assert.That(File.Exists(obsolete), Is.False);
            Assert.That(File.Exists(world), Is.True);
            Assert.That(File.Exists(outside), Is.True);
        }

        [Test]
        public void CancelledArchiveCleanupPreservesOldFiles()
        {
            string old = Path.Combine(_root, "old.jar");
            File.WriteAllText(old, "old");

            Assert.Throws<OperationCanceledException>(() => InstanceInstaller.RemoveObsoleteInstanceFiles(
                _root, new[] { "/old.jar" }, Array.Empty<string>(), new CancellationToken(true)));

            Assert.That(File.ReadAllText(old), Is.EqualTo("old"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SuccessfulDownloadReplacesInstalledFile(bool existing)
        {
            string source = Path.Combine(_root, "download.jar");
            string destination = Path.Combine(_root, "mod.jar");
            File.WriteAllText(source, "new");
            if (existing)
                File.WriteAllText(destination, "old");

            WithDirectory.ReplaceDownloadedFile(source, destination);

            Assert.That(File.ReadAllText(destination), Is.EqualTo("new"));
            Assert.That(File.Exists(source), Is.False);
        }
    }
}
