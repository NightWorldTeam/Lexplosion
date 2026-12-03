using System.Threading;
using System.Windows.Controls;
using Lexplosion.UI.WPF.Controls;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public sealed class UIUnderlineTabControlTests
    {
        [Test]
        public void SelectionPublishesContentBeforeControlIsLoaded()
        {
            var tabs = new UIUnderlineTabControl();
            var firstContent = new object();
            var secondContent = new object();

            tabs.Items.Add(new TabItem { Content = firstContent });
            tabs.Items.Add(new TabItem { Content = secondContent });

            tabs.SelectedIndex = 0;
            Assert.That(tabs.DisplayedContent, Is.SameAs(firstContent));

            tabs.SelectedIndex = 1;
            Assert.That(tabs.DisplayedContent, Is.SameAs(secondContent));

            tabs.SelectedIndex = 0;
            Assert.That(tabs.DisplayedContent, Is.SameAs(firstContent));
        }

        [Test]
        public void UpdatingSelectedContentDoesNotRequireAnotherSelection()
        {
            var tabs = new UIUnderlineTabControl();
            var tab = new TabItem { Content = new object() };
            tabs.Items.Add(tab);
            tabs.SelectedIndex = 0;

            var replacement = new object();
            tab.Content = replacement;

            Assert.That(tabs.DisplayedContent, Is.SameAs(replacement));
        }
    }
}
