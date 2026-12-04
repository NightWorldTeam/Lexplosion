using System;
using System.IO;
using Lexplosion.Logic.FileSystem;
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
