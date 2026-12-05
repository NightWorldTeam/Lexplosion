using System;
using System.IO;
using System.Collections.Concurrent;
using Lexplosion.Logic.Management.Sources;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Threading;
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
        public void FailedInstanceDeletionPreservesRegistryAndAssets()
        {
            var directories = new WithDirectory(null);
            directories.Create(_root);
            var files = new DataFilesManager(directories);
            var services = new AppServiceContainer(null, null, directories, files, null, null, null, null, null, null);
            var client = new InstanceClient(new LocalSource(services), services, () => { }, null, "modpack");
            client.CreatedLocally = true;
            client.IsInstalled = true;

            var field = typeof(ClientsManager).GetField("_installedInstances", BindingFlags.Instance | BindingFlags.NonPublic);
            var installed = (ConcurrentDictionary<string, InstanceClient>)field.GetValue(_clients);
            installed[client.LocalId] = client;
            _clients.DefineExistsGroups();
            _clients.SaveInstalledInstancesList();

            string instance = directories.GetInstancePath(client.LocalId);
            string assets = Path.Combine(_root, "instances-assets", client.LocalId);
            Directory.CreateDirectory(instance);
            Directory.CreateDirectory(assets);
            string world = Path.Combine(instance, "world.dat");
            File.WriteAllText(world, "world");
            File.WriteAllText(Path.Combine(assets, "assets.json"), "{}");

            using (var stream = File.Open(world, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.That(_clients.TryDeleteFromLibrary(client), Is.False);
                Assert.That(_clients.LibrarySize, Is.EqualTo(1));
                Assert.That(_clients.GetExistsGroups().First().Clients, Does.Contain(client));
                Assert.That(client.CreatedLocally, Is.True);
                Assert.That(client.IsInstalled, Is.True);
                Assert.That(File.Exists(Path.Combine(assets, "assets.json")), Is.True);
                Assert.That(JsonConvert.DeserializeObject<InstalledInstancesFormat>(File.ReadAllText(_registry)).ContainsKey(client.LocalId), Is.True);
            }

            Assert.That(_clients.TryDeleteFromLibrary(client), Is.True);
            Assert.That(_clients.LibrarySize, Is.Zero);
            Assert.That(Directory.Exists(instance), Is.False);
            Assert.That(Directory.Exists(assets), Is.False);
            Assert.That(JsonConvert.DeserializeObject<InstalledInstancesFormat>(File.ReadAllText(_registry)), Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DeletingInstanceRemovesOnlyItsOwnExternalIdMapping(bool ownsMapping)
        {
            var directories = new WithDirectory(null);
            directories.Create(_root);
            var files = new DataFilesManager(directories);
            var services = new AppServiceContainer(null, null, directories, files, null, null, null, null, null, null);
            var client = new InstanceClient(new LocalSource(services), services, () => { }, "project", "copy");
            client.CreatedLocally = true;

            var installedField = typeof(ClientsManager).GetField("_installedInstances", BindingFlags.Instance | BindingFlags.NonPublic);
            var installed = (ConcurrentDictionary<string, InstanceClient>)installedField.GetValue(_clients);
            installed[client.LocalId] = client;

            var pairsField = typeof(ClientsManager).GetField("_idsPairs", BindingFlags.Instance | BindingFlags.NonPublic);
            var pairs = (ConcurrentDictionary<string, string>)pairsField.GetValue(_clients);
            pairs[client.ExternalId] = ownsMapping ? client.LocalId : "original";

            Assert.That(_clients.TryDeleteFromLibrary(client), Is.True);
            Assert.That(pairs.ContainsKey("project"), Is.EqualTo(!ownsMapping));
            if (!ownsMapping)
                Assert.That(pairs["project"], Is.EqualTo("original"));
        }

        [Test]
        public void FailedDirectoryCopyKeepsOriginalDirectory()
        {
            var directories = new WithDirectory(null);
            directories.Create(_root);
            var target = _root + "-copy";
            string file = Path.Combine(_root, "world.dat");
            File.WriteAllText(file, "world");

            try
            {
                using (var stream = File.Open(file, FileMode.Open, FileAccess.Write, FileShare.None))
                {
                    Assert.That(directories.TryCopyGameDirectory(target), Is.False);
                    directories.SetNewDirectory(target);
                }

                Assert.That(directories.DirectoryPath, Is.EqualTo(_root.Replace('\\', '/')));
                Assert.That(File.ReadAllText(file), Is.EqualTo("world"));
            }
            finally
            {
                if (Directory.Exists(target))
                    Directory.Delete(target, true);
            }
        }

        [Test]
        public void SuccessfulDirectoryCopyKeepsOriginalFiles()
        {
            var directories = new WithDirectory(null);
            directories.Create(_root);
            var target = _root + "-copy";
            var source = Path.Combine(_root, "instances", "modpack");
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, "world.dat"), "world");

            try
            {
                directories.SetNewDirectory(target);

                Assert.That(directories.DirectoryPath, Is.EqualTo(target.Replace('\\', '/')));
                Assert.That(File.ReadAllText(Path.Combine(target, "instances", "modpack", "world.dat")), Is.EqualTo("world"));
                Assert.That(File.ReadAllText(Path.Combine(source, "world.dat")), Is.EqualTo("world"));
            }
            finally
            {
                if (Directory.Exists(target))
                    Directory.Delete(target, true);
            }
        }

        [Test]
        public void DirectoryCopyRejectsNestedDestination()
        {
            var directories = new WithDirectory(null);
            directories.Create(_root);
            string target = Path.Combine(_root, "nested");

            Assert.That(directories.TryCopyGameDirectory(target), Is.False);
            Assert.That(Directory.Exists(target), Is.False);
            Assert.That(directories.DirectoryPath, Is.EqualTo(_root.Replace('\\', '/')));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void UnreadableGroupsAreNotOverwritten(bool rewrite)
        {
            var directories = new WithDirectory(null);
            directories.Create(_root);
            var files = new DataFilesManager(directories);
            string path = Path.Combine(_root, DataFilesManager.INSTANCES_GROUPS_FILE);
            File.WriteAllText(path, "{");

            var group = new InstalledInstancesGroup { Id = Guid.NewGuid(), Name = "New" };
            if (rewrite)
                files.RewriteGroupsInfo(new[] { group });
            else
                files.SaveGroupInfo(group);

            Assert.That(File.ReadAllText(path), Is.EqualTo("{"));
        }

        [Test]
        public void SavingGroupRecoversOtherGroupsFromBackup()
        {
            var directories = new WithDirectory(null);
            directories.Create(_root);
            var files = new DataFilesManager(directories);
            string path = Path.Combine(_root, DataFilesManager.INSTANCES_GROUPS_FILE);
            var original = new InstalledInstancesGroup { Id = Guid.NewGuid(), Name = "Original" };
            var added = new InstalledInstancesGroup { Id = Guid.NewGuid(), Name = "Added" };

            files.SaveGroupInfo(original);
            File.WriteAllText(path, "{");
            files.SaveGroupInfo(added);

            Assert.That(files.GetGroups().Select(group => group.Name), Is.EquivalentTo(new[] { "Original", "Added" }));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SavingGroupsPreservesUnavailableRegisteredInstances(bool unreadableRegistry)
        {
            var registry = new InstalledInstancesFormat
            {
                ["missing-manifest"] = new InstalledInstance { Name = "Original", IsInstalled = true }
            };
            File.WriteAllText(_registry, unreadableRegistry ? "{" : JsonConvert.SerializeObject(registry));
            string path = Path.Combine(_root, DataFilesManager.INSTANCES_GROUPS_FILE);
            var group = new InstalledInstancesGroup
            {
                Id = Guid.NewGuid(),
                Name = "Original group",
                InstancesIds = new() { "missing-manifest" }
            };
            File.WriteAllText(path, JsonConvert.SerializeObject(new[] { group }));

            _clients.DefineInstalledInstances();
            _clients.DefineExistsGroups();
            _clients.SaveAllGroups();

            var saved = JsonConvert.DeserializeObject<InstalledInstancesGroup[]>(File.ReadAllText(path));
            Assert.That(saved.Single(item => item.Id == group.Id).InstancesIds, Is.EqualTo(group.InstancesIds));
        }

        [Test]
        public void FailedInitialGroupReadDoesNotOverwriteLaterReadableGroups()
        {
            string path = Path.Combine(_root, DataFilesManager.INSTANCES_GROUPS_FILE);
            File.WriteAllText(path, "{");

            _clients.DefineInstalledInstances();
            _clients.DefineExistsGroups();

            var group = new InstalledInstancesGroup
            {
                Id = Guid.NewGuid(),
                Name = "Original group",
                InstancesIds = new()
            };
            string recovered = JsonConvert.SerializeObject(new[] { group });
            File.WriteAllText(path, recovered);

            _clients.SaveAllGroups();

            Assert.That(File.ReadAllText(path), Is.EqualTo(recovered));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CopyRejectsBusySourceBeforeCreatingDestination(bool changeVersion)
        {
            var client = new InstanceClient(new LocalSource(null), null, () => { }, null, "source");
            client.CreatedLocally = true;
            Assert.That(client.TryBeginOperation(), Is.True);

            try
            {
                var import = new Lexplosion.Logic.Management.Import.ImportData(default, _ => { });
                var copy = changeVersion
                    ? _clients.CopyClient(client, null, ClientType.Vanilla, null, null, import)
                    : _clients.CopyClient(client, import);

                Assert.That(copy, Is.Null);
                Assert.That(_clients.LibrarySize, Is.Zero);
            }
            finally
            {
                client.EndOperation();
            }
        }

        [Test]
        public void InstanceCopyReportsLockedSourceFile()
        {
            string source = Path.Combine(_root, "source");
            string destination = Path.Combine(_root, "destination");
            Directory.CreateDirectory(source);
            Directory.CreateDirectory(destination);
            string world = Path.Combine(source, "world.dat");
            File.WriteAllText(world, "world");

            using (var stream = File.Open(world, FileMode.Open, FileAccess.Write, FileShare.None))
            {
                Assert.Throws<IOException>(() => ClientsManager.CopyInstanceFiles(source, destination, false, CancellationToken.None));
            }

            Assert.That(File.ReadAllText(world), Is.EqualTo("world"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InstanceCopyPreservesNewManifestAndCopiesWorlds(bool changeVersion)
        {
            string source = Path.Combine(_root, "source");
            string destination = Path.Combine(_root, "destination");
            Directory.CreateDirectory(Path.Combine(source, "mods"));
            Directory.CreateDirectory(Path.Combine(source, "saves"));
            Directory.CreateDirectory(destination);
            File.WriteAllText(Path.Combine(source, DataFilesManager.MANIFEST_FILE), "old");
            File.WriteAllText(Path.Combine(destination, DataFilesManager.MANIFEST_FILE), "new");
            File.WriteAllText(Path.Combine(source, "mods", "mod.jar"), "mod");
            File.WriteAllText(Path.Combine(source, "saves", "world.dat"), "world");

            ClientsManager.CopyInstanceFiles(source, destination, changeVersion, CancellationToken.None);

            Assert.That(File.ReadAllText(Path.Combine(destination, DataFilesManager.MANIFEST_FILE)), Is.EqualTo("new"));
            Assert.That(File.ReadAllText(Path.Combine(destination, "saves", "world.dat")), Is.EqualTo("world"));
            Assert.That(File.Exists(Path.Combine(destination, "mods", "mod.jar")), Is.EqualTo(!changeVersion));
        }

        [Test]
        public void CancelledInstanceCopyDoesNotCopyFiles()
        {
            string source = Path.Combine(_root, "source");
            string destination = Path.Combine(_root, "destination");
            Directory.CreateDirectory(source);
            Directory.CreateDirectory(destination);
            File.WriteAllText(Path.Combine(source, "world.dat"), "world");

            Assert.Throws<OperationCanceledException>(() => ClientsManager.CopyInstanceFiles(source, destination, false, new CancellationToken(true)));
            Assert.That(Directory.GetFiles(destination), Is.Empty);
        }

        [Test]
        public void MissingRegistryRecoversExplicitRegistrationWithoutGuessingSource()
        {
            string known = Path.Combine(_root, "instances", "known");
            string unknown = Path.Combine(_root, "instances", "unknown");
            Directory.CreateDirectory(known);
            Directory.CreateDirectory(unknown);
            File.WriteAllText(Path.Combine(known, ClientsManager.InstanceRegistrationFile),
                JsonConvert.SerializeObject(new InstalledInstance { Name = "Original", Type = InstanceSource.Modrinth, IsInstalled = true }));
            File.WriteAllText(Path.Combine(unknown, ClientsManager.InstanceRegistrationFile), "{}");

            _clients.DefineInstalledInstances();
            _clients.SaveInstalledInstancesList();

            var registry = JsonConvert.DeserializeObject<InstalledInstancesFormat>(File.ReadAllText(_registry));
            Assert.That(registry.Keys, Is.EquivalentTo(new[] { "known" }));
            Assert.That(registry["known"].Type, Is.EqualTo(InstanceSource.Modrinth));
            Assert.That(registry["known"].Name, Is.EqualTo("Original"));
            Assert.That(registry["known"].IsInstalled, Is.True);
        }

        [Test]
        public void ExistingRegistryDoesNotResurrectUnregisteredDirectories()
        {
            string directory = Path.Combine(_root, "instances", "old");
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, ClientsManager.InstanceRegistrationFile),
                JsonConvert.SerializeObject(new InstalledInstance { Name = "Old", Type = InstanceSource.Local }));
            File.WriteAllText(_registry, "{}");

            _clients.DefineInstalledInstances();
            _clients.SaveInstalledInstancesList();

            Assert.That(JsonConvert.DeserializeObject<InstalledInstancesFormat>(File.ReadAllText(_registry)), Is.Empty);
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
