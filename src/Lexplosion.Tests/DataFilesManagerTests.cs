using System;
using System.IO;
using Lexplosion.Logic.FileSystem;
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
