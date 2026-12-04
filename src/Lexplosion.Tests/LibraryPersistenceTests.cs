using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Lexplosion.Logic.FileSystem;
using Lexplosion.Logic.Management;
using Lexplosion.Logic.Management.Instances;
using Lexplosion.Logic.Objects;
using Newtonsoft.Json;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    public sealed class LibraryPersistenceTests
    {
        private string _root;
        private string _registry;
        private ClientsManager _clients;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            var directories = new WithDirectory(null);
            directories.Create(_root);
            _registry = Path.Combine(_root, "instanesList.json");

            var files = new DataFilesManager(directories);
            var services = new AppServiceContainer(null, null, directories, files, null, null, null, null, null, null);
            _clients = new ClientsManager(services);
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(_root, true);
        }

        [TestCase("{")]
        [TestCase("null")]
        [TestCase("")]
        public void UnreadableRegistryIsNotOverwritten(string content)
        {
            File.WriteAllText(_registry, content);

            _clients.DefineInstalledInstances();
            _clients.SaveInstalledInstancesList();

            Assert.That(File.ReadAllText(_registry), Is.EqualTo(content));
        }

        [Test]
        public void RegistryPreservesInstanceWithMissingManifest()
        {
            var original = new InstalledInstancesFormat
            {
                ["missing-manifest"] = new InstalledInstance { Name = "Original", IsInstalled = true }
            };
            File.WriteAllText(_registry, JsonConvert.SerializeObject(original));

            _clients.DefineInstalledInstances();
            Assert.That(_clients.LibrarySize, Is.Zero);

            _clients.SaveInstalledInstancesList();

            var saved = JsonConvert.DeserializeObject<InstalledInstancesFormat>(File.ReadAllText(_registry));
            Assert.That(saved.Count, Is.EqualTo(1));
            Assert.That(saved["missing-manifest"].Name, Is.EqualTo("Original"));
            Assert.That(saved["missing-manifest"].IsInstalled, Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RegistryRecoversFromBackupWithoutLosingSource(bool missing)
        {
            var original = new InstalledInstancesFormat
            {
                ["modpack"] = new InstalledInstance { Name = "Original", Type = InstanceSource.Modrinth, IsInstalled = true }
            };
            File.WriteAllText(_registry + ".bak", JsonConvert.SerializeObject(original));
            if (!missing)
                File.WriteAllText(_registry, "{");

            _clients.DefineInstalledInstances();
            _clients.SaveInstalledInstancesList();

            var saved = JsonConvert.DeserializeObject<InstalledInstancesFormat>(File.ReadAllText(_registry));
            Assert.That(saved["modpack"].Name, Is.EqualTo("Original"));
            Assert.That(saved["modpack"].Type, Is.EqualTo(InstanceSource.Modrinth));
            Assert.That(saved["modpack"].IsInstalled, Is.True);
        }

        [Test]
        public void LoadingExistingRegistryCreatesBackup()
        {
            File.WriteAllText(_registry, "{}");

            _clients.DefineInstalledInstances();

            Assert.That(File.ReadAllText(_registry + ".bak"), Is.EqualTo("{}"));
        }

        [Test]
        public void ParallelImportsReserveDifferentDirectories()
        {
            var generate = typeof(ClientsManager).GetMethod("GenerateInstanceId", BindingFlags.Instance | BindingFlags.NonPublic);
            var ids = new string[8];

            Parallel.For(0, ids.Length, i =>
            {
                ids[i] = (string)generate.Invoke(_clients, new object[] { " Modpack " });
            });

            Assert.That(ids.Distinct(StringComparer.OrdinalIgnoreCase).Count(), Is.EqualTo(ids.Length));
            Assert.That(ids.All(id => Directory.Exists(Path.Combine(_root, "instances", id))), Is.True);
        }

        [TestCase("")]
        [TestCase(".")]
        [TestCase("..")]
        [TestCase("../other")]
        [TestCase(@"..\other")]
        public void InvalidInstanceIdCannotDeleteParentOrSibling(string id)
        {
            var directories = new WithDirectory(null);
            directories.Create(_root);
            var instance = Path.Combine(_root, "instances", "keep");
            var other = Path.Combine(_root, "other");
            Directory.CreateDirectory(instance);
            Directory.CreateDirectory(other);

            directories.DeleteInstance(id);

            Assert.That(Directory.Exists(instance), Is.True);
            Assert.That(Directory.Exists(other), Is.True);
        }

        [Test]
        public void NewLibraryCanSaveRegistry()
        {
            _clients.DefineInstalledInstances();
            _clients.SaveInstalledInstancesList();

            Assert.That(JsonConvert.DeserializeObject<InstalledInstancesFormat>(File.ReadAllText(_registry)), Is.Empty);
        }
    }
}
