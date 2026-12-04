using System.Threading;
using System.Windows;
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
        public void KeepContentAliveRetainsVisitedPresenters()
        {
            var host = new FrameworkElementFactory(typeof(Grid), "PART_CachedContent");
            var tabs = new UIUnderlineTabControl
            {
                KeepContentAlive = true,
                Template = new ControlTemplate(typeof(UIUnderlineTabControl)) { VisualTree = host }
            };

            var first = new object();
            var second = new object();
            tabs.Items.Add(new TabItem { Content = first });
            tabs.Items.Add(new TabItem { Content = second });
            tabs.ApplyTemplate();

            tabs.SelectedIndex = 0;
            var grid = (Grid)tabs.Template.FindName("PART_CachedContent", tabs);
            var firstPresenter = (ContentPresenter)grid.Children[0];

            tabs.SelectedIndex = 1;
            Assert.That(grid.Children.Count, Is.EqualTo(2));
            Assert.That(firstPresenter.Visibility, Is.EqualTo(Visibility.Collapsed));

            tabs.SelectedIndex = 0;
            Assert.That(grid.Children[0], Is.SameAs(firstPresenter));
            Assert.That(firstPresenter.Visibility, Is.EqualTo(Visibility.Visible));
            Assert.That(firstPresenter.Content, Is.SameAs(first));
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
