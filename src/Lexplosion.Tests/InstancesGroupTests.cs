using System.Collections.Generic;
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

        private static InstanceClient[] CreateClients()
        {
            var source = new LocalSource(null);
            return Enumerable.Range(0, 4)
                .Select(index => new InstanceClient(source, null, () => { }, null, "instance-" + index))
                .ToArray();
        }
    }
}
