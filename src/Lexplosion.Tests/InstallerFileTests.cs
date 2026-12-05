using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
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
        public void ParallelOperationsGetSeparateTemporaryDirectories()
        {
            var directories = new WithDirectory(null);
            directories.Create(_root);
            var paths = new string[64];

            Parallel.For(0, paths.Length, index =>
            {
                paths[index] = directories.CreateTempDir();
            });

            Assert.That(paths.Distinct(StringComparer.OrdinalIgnoreCase).Count(), Is.EqualTo(paths.Length));
            Assert.That(paths.All(Directory.Exists), Is.True);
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

        [TestCase("mods/old.jar", false)]
        [TestCase("mods/new.jar", true)]
        [TestCase("MODS/NEW.JAR", true)]
        public void ReplacedAddonDoesNotDeleteNewFile(string previousPath, bool samePath)
        {
            Directory.CreateDirectory(Path.Combine(_root, "mods"));
            string old = Path.Combine(_root, previousPath);
            string current = Path.Combine(_root, "mods", "new.jar");
            File.WriteAllText(old, "old");
            File.WriteAllText(current, "new");

            var previous = new InstalledAddonInfo { Type = AddonType.Mods, Path = previousPath };
            var replacement = new InstalledAddonInfo { Type = AddonType.Mods, Path = "mods/new.jar" };
            previous.RemoveReplacedFile(_root + Path.DirectorySeparatorChar, replacement);

            Assert.That(File.Exists(old), Is.EqualTo(samePath));
            Assert.That(File.ReadAllText(current), Is.EqualTo("new"));
        }

        [Test]
        public void MissingReplacementPreservesOldAddon()
        {
            Directory.CreateDirectory(Path.Combine(_root, "mods"));
            string old = Path.Combine(_root, "mods", "old.jar");
            File.WriteAllText(old, "old");

            var previous = new InstalledAddonInfo { Type = AddonType.Mods, Path = "mods/old.jar" };
            var replacement = new InstalledAddonInfo { Type = AddonType.Mods, Path = "mods/new.jar" };
            previous.RemoveReplacedFile(_root + Path.DirectorySeparatorChar, replacement);

            Assert.That(File.ReadAllText(old), Is.EqualTo("old"));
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
        public void ExistingWorldsAreProtectedAsAWhole()
        {
            Directory.CreateDirectory(Path.Combine(_root, "saves", "My World"));
            var existingWorlds = InstanceInstaller.GetExistingWorlds(_root);

            // Новый мир, созданный при переносе, не должен считаться существовавшим до обновления.
            Directory.CreateDirectory(Path.Combine(_root, "saves", "New World"));

            Assert.That(InstanceInstaller.IsExistingWorldPath("saves/My World/level.dat", existingWorlds), Is.True);
            Assert.That(InstanceInstaller.IsExistingWorldPath(@"\SAVES\my world\region\r.0.0.mca", existingWorlds), Is.True);
            Assert.That(InstanceInstaller.IsExistingWorldPath("saves/My World/new-file.dat", existingWorlds), Is.True);
            Assert.That(InstanceInstaller.IsExistingWorldPath("saves/New World/level.dat", existingWorlds), Is.False);
            Assert.That(InstanceInstaller.IsExistingWorldPath("config/My World", existingWorlds), Is.False);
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
