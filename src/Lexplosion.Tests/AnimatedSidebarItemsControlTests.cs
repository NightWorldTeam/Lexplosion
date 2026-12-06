using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Lexplosion.UI.WPF.Controls;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public sealed class AnimatedSidebarItemsControlTests
    {
        [Test]
        public void CaretAppearsWhenInitiallySelectedItemReceivesItsSize()
        {
            var sidebar = CreateSidebar();
            var selected = CreateItem(0, true);
            sidebar.Items.Add(selected);
            var window = CreateWindow(sidebar);

            try
            {
                window.Show();
                UpdateLayout(window);
                var caret = GetCaret(sidebar);

                selected.Height = 40;
                UpdateLayout(window);

                Assert.That(caret.Visibility, Is.EqualTo(Visibility.Visible));
                Assert.That(((TranslateTransform)caret.RenderTransform).Y, Is.EqualTo(0).Within(0.5));
            }
            finally
            {
                window.Close();
            }
        }

        [Test]
        public void CaretFollowsItemWhenSidebarSizeDoesNotChange()
        {
            var sidebar = CreateSidebar();
            var first = CreateItem(40, false);
            sidebar.Items.Add(first);
            sidebar.Items.Add(CreateItem(40, true));
            var window = CreateWindow(sidebar);

            try
            {
                window.Show();
                UpdateLayout(window);
                var caret = GetCaret(sidebar);
                var position = (TranslateTransform)caret.RenderTransform;
                double height = sidebar.ActualHeight;

                Assert.That(caret.Visibility, Is.EqualTo(Visibility.Visible));
                Assert.That(position.Y, Is.EqualTo(40).Within(0.5));

                first.Height = 80;
                UpdateLayout(window);

                Assert.That(sidebar.ActualHeight, Is.EqualTo(height));
                Assert.That(position.Y, Is.EqualTo(80).Within(0.5));
            }
            finally
            {
                window.Close();
            }
        }

        [TestCase(1.0)]
        [TestCase(1.25)]
        public void MainSidebarInsetsCaretWhenMaximizedWithoutMovingItems(double scale)
        {
            var resources = new ResourceDictionary
            {
                Source = new Uri("/Lexplosion;component/Controls/AnimatedSidebarItemsControl/AnimatedSidebarItemsControl.xaml", UriKind.Relative)
            };

            var sidebar = new AnimatedSidebarItemsControl
            {
                Style = (Style)resources["MainSidebarItemsControl"],
                LayoutTransform = new ScaleTransform(scale, scale)
            };
            sidebar.Resources["ActivitySolidColorBrush"] = Brushes.Orange;
            var selected = CreateItem(40, true);
            sidebar.Items.Add(selected);
            var window = CreateWindow(sidebar);

            try
            {
                window.Show();
                UpdateLayout(window);

                var caret = GetCaret(sidebar);
                Assert.That(caret.Visibility, Is.EqualTo(Visibility.Visible));
                Assert.That(sidebar.Margin.Left, Is.Zero);
                Assert.That(sidebar.Padding.Left, Is.EqualTo(15));

                window.WindowState = WindowState.Maximized;
                UpdateLayout(window);

                Assert.That(caret.IsVisible, Is.True);
                Assert.That(sidebar.Margin.Left, Is.EqualTo(12));
                Assert.That(sidebar.Padding.Left, Is.EqualTo(3));

                window.WindowState = WindowState.Normal;
                UpdateLayout(window);

                Assert.That(caret.IsVisible, Is.True);
                Assert.That(sidebar.Margin.Left, Is.Zero);
                Assert.That(sidebar.Padding.Left, Is.EqualTo(15));
            }
            finally
            {
                window.Close();
            }
        }

        private static AnimatedSidebarItemsControl CreateSidebar()
        {
            var grid = new FrameworkElementFactory(typeof(Grid));
            grid.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));

            var caret = new FrameworkElementFactory(typeof(Border), "PART_SelectionCaret");
            caret.SetValue(FrameworkElement.HeightProperty, 40d);
            caret.SetValue(FrameworkElement.WidthProperty, 5d);
            caret.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            caret.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Top);
            caret.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            caret.SetValue(UIElement.RenderTransformProperty, new TranslateTransform());
            grid.AppendChild(caret);

            return new AnimatedSidebarItemsControl
            {
                Template = new ControlTemplate(typeof(AnimatedSidebarItemsControl)) { VisualTree = grid },
                ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(StackPanel)))
            };
        }

        private static DefaultMainMenuTabItem CreateItem(double height, bool selected)
        {
            return new DefaultMainMenuTabItem
            {
                Height = height,
                IsChecked = selected,
                Template = new ControlTemplate(typeof(DefaultMainMenuTabItem))
                {
                    VisualTree = new FrameworkElementFactory(typeof(Border))
                }
            };
        }

        private static Window CreateWindow(AnimatedSidebarItemsControl sidebar)
        {
            return new Window
            {
                Width = 320,
                Height = 240,
                ShowActivated = false,
                ShowInTaskbar = false,
                Content = sidebar
            };
        }

        private static Border GetCaret(AnimatedSidebarItemsControl sidebar)
        {
            return (Border)sidebar.Template.FindName("PART_SelectionCaret", sidebar);
        }

        private static void UpdateLayout(Window window)
        {
            window.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(new Action(() => { }), DispatcherPriority.ApplicationIdle);
        }
    }
}
