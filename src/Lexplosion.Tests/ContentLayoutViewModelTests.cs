using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Objects;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    public sealed class ContentLayoutViewModelTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void EachTabCanBeSelectedWithoutDuplicateNotifications(bool useAddMethod)
        {
            var layout = new TestLayout();
            var first = new TabItemModel("General", new ViewModelBase(), true);
            var second = new TabItemModel("Appearance", new ViewModelBase());
            var third = new TabItemModel("Accounts", new ViewModelBase());
            layout.Add(first, useAddMethod);
            layout.Add(second, useAddMethod);
            layout.Add(third, useAddMethod);

            Assert.That(layout.SelectedItem, Is.SameAs(first));

            int notifications = 0;
            layout.PropertyChanged += (sender, args) =>
            {
                if (args.PropertyName == nameof(layout.SelectedItem))
                    notifications++;
            };

            second.IsSelected = true;
            first.IsSelected = false;
            second.IsSelected = true;

            Assert.That(layout.SelectedItem, Is.SameAs(second));
            Assert.That(notifications, Is.EqualTo(1));

            third.IsSelected = true;
            Assert.That(layout.SelectedItem, Is.SameAs(third));
            Assert.That(notifications, Is.EqualTo(2));
        }

        [TestCase("remove")]
        [TestCase("replace")]
        [TestCase("reset")]
        public void RemovedTabsCannotChangeCurrentSelection(string operation)
        {
            var layout = new TestLayout();
            var previous = new TabItemModel("Friends", new ViewModelBase(), true);
            var next = new TabItemModel("Requests", new ViewModelBase(), true);
            layout.Add(previous, false);

            switch (operation)
            {
                case "remove":
                    layout.Remove(previous);
                    layout.Add(next, false);
                    break;
                case "replace":
                    layout.Replace(next);
                    break;
                case "reset":
                    layout.Clear();
                    Assert.That(layout.SelectedItem, Is.Null);
                    layout.Add(next, false);
                    break;
            }

            previous.IsSelected = false;
            previous.IsSelected = true;

            Assert.That(layout.SelectedItem, Is.SameAs(next));
        }

        [Test]
        public void MovingTabsPreservesSelection()
        {
            var layout = new TestLayout();
            var first = new TabItemModel("General", new ViewModelBase(), true);
            var second = new TabItemModel("Appearance", new ViewModelBase());
            layout.Add(first, false);
            layout.Add(second, false);

            layout.MoveFirstToEnd();

            Assert.That(layout.SelectedItem, Is.SameAs(first));
            second.IsSelected = true;
            Assert.That(layout.SelectedItem, Is.SameAs(second));
        }

        private sealed class TestLayout : ContentLayoutViewModelBase
        {
            public void Add(TabItemModel tab, bool useAddMethod)
            {
                if (useAddMethod)
                    AddTabItem(tab);
                else
                    _tabs.Add(tab);
            }

            public void Remove(TabItemModel tab)
            {
                _tabs.Remove(tab);
            }

            public void Replace(TabItemModel tab)
            {
                _tabs[0] = tab;
            }

            public void Clear()
            {
                _tabs.Clear();
            }

            public void MoveFirstToEnd()
            {
                _tabs.Move(0, _tabs.Count - 1);
            }
        }
    }
}
