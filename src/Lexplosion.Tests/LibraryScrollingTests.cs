using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using NUnit.Framework;

namespace Lexplosion.Tests;

[TestFixture]
[Apartment(ApartmentState.STA)]
public sealed class LibraryScrollingTests
{
    [Test]
    public void FavoriteHeaderScrollsWithVirtualizedInstances()
    {
        var header = new Border { Height = 140 };
        var instances = new ObservableCollection<int>(Enumerable.Range(0, 1000));
        var items = new CompositeCollection
        {
            header,
            new CollectionContainer { Collection = instances }
        };

        var row = new FrameworkElementFactory(typeof(TextBlock));
        row.SetValue(FrameworkElement.HeightProperty, 120d);
        var list = new ListBox
        {
            ItemsSource = items,
            ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)))
        };

        // Only the instance rows use the row template; the header is a visual item.
        list.Resources.Add(new DataTemplateKey(typeof(int)), new DataTemplate(typeof(int)) { VisualTree = row });

        ScrollViewer.SetCanContentScroll(list, true);
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        VirtualizingPanel.SetIsVirtualizing(list, true);
        VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
        VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel);

        var window = new Window { Width = 600, Height = 400, ShowInTaskbar = false, ShowActivated = false, Content = list };

        try
        {
            window.Show();
            UpdateLayout(window);
            Assert.That(list.Items.Count, Is.EqualTo(1001));
            Assert.That(list.ItemContainerGenerator.ContainerFromIndex(0), Is.Not.Null);
            Assert.That(list.ItemContainerGenerator.ContainerFromIndex(900), Is.Null);

            list.ScrollIntoView(500);
            UpdateLayout(window);

            Assert.That(list.ItemContainerGenerator.ContainerFromIndex(501), Is.Not.Null);
            Assert.That(list.ItemContainerGenerator.ContainerFromIndex(0), Is.Null);
            int realized = Enumerable.Range(0, list.Items.Count)
                .Count(index => list.ItemContainerGenerator.ContainerFromIndex(index) != null);

            Assert.That(realized, Is.LessThan(40));

            instances.Add(1000);
            Assert.That(list.Items.Count, Is.EqualTo(1002));
        }
        finally
        {
            window.Close();
        }
    }

    private static void UpdateLayout(Window window)
    {
        window.UpdateLayout();
        Dispatcher.CurrentDispatcher.Invoke(new Action(() => { }), DispatcherPriority.ApplicationIdle);
    }
}
