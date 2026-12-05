using System;
using System.IO;
using Lexplosion.Logic.FileSystem;
using Lexplosion.Logic;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    public sealed class DataFilesManagerTests
    {
        private string _directory;
        private DataFilesManager _files;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_directory);
            _files = new DataFilesManager(null);
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(_directory, true);
        }

        [Test]
        public void SaveFileReplacesExistingContentAndLeavesNoTemporaryFiles()
        {
            var path = Path.Combine(_directory, "instanesList.json");

            Assert.That(_files.SaveFile(path, "old"), Is.True);
            Assert.That(_files.SaveFile(path, "new"), Is.True);
            Assert.That(_files.GetFile(path), Is.EqualTo("new"));
            Assert.That(Directory.GetFiles(_directory), Is.EqualTo(new[] { path }));
        }

        [Test]
        public void FailedWritePreservesExistingFile()
        {
            var path = Path.Combine(_directory, "instanesList.json");
            File.WriteAllText(path, "old");

            using (var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.That(_files.SaveFile(path, "new"), Is.False);
            }

            Assert.That(File.ReadAllText(path), Is.EqualTo("old"));
            Assert.That(Directory.GetFiles(_directory), Is.EqualTo(new[] { path }));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CriticalFileUsesLastSuccessfulBackup(bool missing)
        {
            var path = Path.Combine(_directory, "settings.json");
            Assert.That(_files.SaveFileWithBackup(path, "{\"GamePath\":\"D:/games\"}"), Is.True);
            Assert.That(_files.SaveFileWithBackup(path, "{\"GamePath\":\"E:/games\"}"), Is.True);

            if (missing)
                File.Delete(path);
            else
                File.WriteAllText(path, "{");

            Assert.That(_files.ReadJsonWithBackup<Settings>(path).GamePath, Is.EqualTo("E:/games"));
            Assert.That(File.ReadAllText(path + ".bak"), Is.EqualTo("{\"GamePath\":\"E:/games\"}"));
            Assert.That(File.Exists(path), Is.EqualTo(!missing));
            if (!missing)
                Assert.That(File.ReadAllText(path), Is.EqualTo("{"));
        }

        [Test]
        public void ValidPrimaryFileTakesPriorityOverBackup()
        {
            var path = Path.Combine(_directory, "settings.json");
            File.WriteAllText(path, "{\"GamePath\":\"D:/games\"}");
            File.WriteAllText(path + ".bak", "{\"GamePath\":\"E:/games\"}");

            Assert.That(_files.ReadJsonWithBackup<Settings>(path).GamePath, Is.EqualTo("D:/games"));
        }

        [Test]
        public void LockedPrimaryFileDoesNotUseStaleBackup()
        {
            var path = Path.Combine(_directory, "settings.json");
            Assert.That(_files.SaveFileWithBackup(path, "{\"GamePath\":\"D:/games\"}"), Is.True);

            using (var stream = File.Open(path, FileMode.Open, FileAccess.Write, FileShare.None))
            {
                Assert.Throws<IOException>(() => _files.ReadJsonWithBackup<Settings>(path));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PlatformMigrationPreservesExtendedDataAndPreviousContent(bool existing)
        {
            var directories = new WithDirectory(null);
            directories.Create(_directory);
            var files = new DataFilesManager(directories);
            string instance = directories.GetInstancePath("modpack");
            Directory.CreateDirectory(instance);
            string path = Path.Combine(instance, DataFilesManager.INSTANCE_PLATFORM_DATA_FILE);
            string oldPath = Path.Combine(instance, DataFilesManager.INSTANCE_PLATFORM_DATA_FILE_OLD);
            const string legacy = "{\"id\":\"project\",\"instanceVersion\":\"v1\",\"sourceId\":\"custom-source\"}";
            File.WriteAllText(oldPath, legacy);
            if (existing)
                File.WriteAllText(path, "{");

            Assert.That(files.GetPlatfromData("modpack").id, Is.EqualTo("project"));
            Assert.That(File.ReadAllText(path), Is.EqualTo(legacy));
            Assert.That(File.Exists(oldPath), Is.False);
            Assert.That(File.Exists(path + ".migration.bak"), Is.EqualTo(existing));
            if (existing)
                Assert.That(File.ReadAllText(path + ".migration.bak"), Is.EqualTo("{"));
        }

        [Test]
        public void LockedPlatformDataIsNotReplacedByLegacyFile()
        {
            var directories = new WithDirectory(null);
            directories.Create(_directory);
            var files = new DataFilesManager(directories);
            string instance = directories.GetInstancePath("modpack");
            Directory.CreateDirectory(instance);
            string path = Path.Combine(instance, DataFilesManager.INSTANCE_PLATFORM_DATA_FILE);
            string oldPath = Path.Combine(instance, DataFilesManager.INSTANCE_PLATFORM_DATA_FILE_OLD);
            const string current = "{\"id\":\"current\",\"instanceVersion\":\"v2\"}";
            const string legacy = "{\"id\":\"old\",\"instanceVersion\":\"v1\"}";
            File.WriteAllText(path, current);
            File.WriteAllText(oldPath, legacy);

            using (var stream = File.Open(path, FileMode.Open, FileAccess.Write, FileShare.Delete))
            {
                Assert.That(files.GetPlatfromData("modpack"), Is.Null);
                Assert.That(File.Exists(path), Is.True);
                Assert.That(File.Exists(oldPath), Is.True);
            }

            Assert.That(File.ReadAllText(path), Is.EqualTo(current));
            Assert.That(File.ReadAllText(oldPath), Is.EqualTo(legacy));
        }

        [Test]
        public void InvalidLegacyPlatformDataDoesNotReplaceCurrentFile()
        {
            var directories = new WithDirectory(null);
            directories.Create(_directory);
            var files = new DataFilesManager(directories);
            string instance = directories.GetInstancePath("modpack");
            Directory.CreateDirectory(instance);
            string path = Path.Combine(instance, DataFilesManager.INSTANCE_PLATFORM_DATA_FILE);
            string oldPath = Path.Combine(instance, DataFilesManager.INSTANCE_PLATFORM_DATA_FILE_OLD);
            File.WriteAllText(path, "{");
            File.WriteAllText(oldPath, "{}");

            files.GetPlatfromData("modpack");

            Assert.That(File.ReadAllText(path), Is.EqualTo("{"));
            Assert.That(File.ReadAllText(oldPath), Is.EqualTo("{}"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LegacyAddonsMigrationPreservesPreviousContent(bool existing)
        {
            var directories = new WithDirectory(null);
            directories.Create(_directory);
            var files = new DataFilesManager(directories);
            string instance = directories.GetInstancePath("modpack");
            Directory.CreateDirectory(instance);
            string path = Path.Combine(instance, DataFilesManager.INSTALLED_ADDONS_FILE);
            string oldPath = Path.Combine(instance, DataFilesManager.INSTALLED_ADDONS_FILE_OLD);
            const string legacy = "{\"project\":{}}";
            File.WriteAllText(oldPath, legacy);
            if (existing)
                File.WriteAllText(path, "{");

            Assert.That(files.GetInstalledAddons("modpack").ContainsKey("project"), Is.True);
            Assert.That(File.ReadAllText(path), Is.EqualTo(legacy));
            Assert.That(File.Exists(oldPath), Is.False);
            Assert.That(File.Exists(path + ".migration.bak"), Is.EqualTo(existing));
        }

        [Test]
        public void LockedAddonsFileDoesNotTriggerMigration()
        {
            var directories = new WithDirectory(null);
            directories.Create(_directory);
            var files = new DataFilesManager(directories);
            string instance = directories.GetInstancePath("modpack");
            Directory.CreateDirectory(instance);
            string path = Path.Combine(instance, DataFilesManager.INSTALLED_ADDONS_FILE);
            string oldPath = Path.Combine(instance, DataFilesManager.INSTALLED_ADDONS_FILE_OLD);
            File.WriteAllText(path, "{\"current\":{}}");
            File.WriteAllText(oldPath, "{\"legacy\":{}}");

            using (var stream = File.Open(path, FileMode.Open, FileAccess.Write, FileShare.Delete))
            {
                Assert.That(files.GetInstalledAddons("modpack"), Is.Empty);
                Assert.That(File.Exists(oldPath), Is.True);
            }

            Assert.That(File.ReadAllText(path), Is.EqualTo("{\"current\":{}}"));
        }

        [Test]
        public void FailedReadPreservesFileEvenWhenDeletionIsAllowed()
        {
            var path = Path.Combine(_directory, "manifest.nwdat");
            File.WriteAllText(path, "manifest");

            using (var stream = File.Open(path, FileMode.Open, FileAccess.Write, FileShare.Delete))
            {
                Assert.That(_files.GetFile(path), Is.Null);
                Assert.That(File.Exists(path), Is.True);
            }

            Assert.That(File.ReadAllText(path), Is.EqualTo("manifest"));
        }
    }
}
