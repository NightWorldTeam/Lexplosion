using System;
using System.Collections.Generic;
using Lexplosion.Logic.Objects;
using System.Collections.Specialized;
using System.Linq;
using Lexplosion.Logic.Management.Instances;
using Lexplosion.Logic.Management.Sources;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    public sealed class InstancesGroupTests
    {
        [TestCase(3, 0)]
        [TestCase(0, 3)]
        [TestCase(2, 1)]
        public void MovingInstancePreservesEveryClientAndRegistryOrder(int oldIndex, int newIndex)
        {
            var clients = CreateClients();
            var group = new InstancesGroup(clients, null);
            var expected = clients.ToList();
            var moved = expected[oldIndex];
            expected.RemoveAt(oldIndex);
            expected.Insert(newIndex, moved);

            var actions = new List<NotifyCollectionChangedAction>();
            ((INotifyCollectionChanged)group.Clients).CollectionChanged += (_, e) => actions.Add(e.Action);

            group.ChangeInstancePosition(moved, newIndex);

            Assert.That(group.Clients, Is.EqualTo(expected));
            Assert.That(group.BuildInstalledInstanceGroup().InstancesIds, Is.EqualTo(expected.Select(client => client.LocalId)));
            Assert.That(actions, Is.EqualTo(new[] { NotifyCollectionChangedAction.Move }));

            group.RemoveInstance(moved);
            expected.Remove(moved);
            Assert.That(group.Clients, Is.EqualTo(expected));
        }

        [Test]
        public void RemovingInstanceDoesNotReplaceOtherClients()
        {
            var clients = CreateClients();
            var group = new InstancesGroup(clients, null);
            var actions = new List<NotifyCollectionChangedAction>();
            ((INotifyCollectionChanged)group.Clients).CollectionChanged += (_, e) => actions.Add(e.Action);

            group.RemoveInstance(clients[1]);

            Assert.That(group.Clients, Is.EqualTo(new[] { clients[0], clients[2], clients[3] }));
            Assert.That(actions, Is.EqualTo(new[] { NotifyCollectionChangedAction.Remove }));

            group.RemoveInstance(clients[2]);
            Assert.That(group.Clients, Is.EqualTo(new[] { clients[0], clients[3] }));
        }

        [Test]
        public void UnloadedClientRemainsInSavedGroupWhenVisibleClientsChange()
        {
            var clients = CreateClients();
            var original = new InstalledInstancesGroup
            {
                Id = Guid.NewGuid(),
                InstancesIds = new() { clients[0].LocalId, clients[1].LocalId, clients[2].LocalId, "deleted" }
            };
            var loaded = new[] { clients[0], clients[2] }.ToDictionary(client => client.LocalId);
            var group = new InstancesGroup(original, loaded, null, id => id == clients[1].LocalId);

            group.RemoveInstance(clients[0]);
            Assert.That(group.BuildInstalledInstanceGroup().InstancesIds, Is.EqualTo(new[] { clients[2].LocalId, clients[1].LocalId }));

            group.AddInstance(clients[1]);
            Assert.That(group.BuildInstalledInstanceGroup().InstancesIds, Is.EqualTo(new[] { clients[2].LocalId, clients[1].LocalId }));

            group.RemoveInstance(clients[1]);
            Assert.That(group.BuildInstalledInstanceGroup().InstancesIds, Is.EqualTo(new[] { clients[2].LocalId }));
        }

        private static InstanceClient[] CreateClients()
        {
            var source = new LocalSource(null);
            return Enumerable.Range(0, 4)
                .Select(index => new InstanceClient(source, null, () => { }, null, "instance-" + index))
                .ToArray();
        }
    }
}
