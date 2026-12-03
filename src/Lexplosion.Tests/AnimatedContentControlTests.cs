using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Lexplosion.UI.WPF.Controls;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public sealed class AnimatedContentControlTests
    {
        [TestCase(ContentControlAnimation.None)]
        [TestCase(ContentControlAnimation.SlideToLeft)]
        [TestCase(ContentControlAnimation.Fade)]
        public void VisiblePresenterMatchesRequestedContent(ContentControlAnimation animation)
        {
            var first = new object();
            var second = new object();
            var host = CreateHost(first, animation);
            var window = CreateWindow(host);

            try
            {
                window.Show();
                window.UpdateLayout();
                host.ApplyTemplate();
                Assert.That(host.IsLoaded, Is.True);

                host.Content = second;
                WaitForContent(host, second);
                host.Content = first;
                WaitForContent(host, first);
            }
            finally
            {
                window.Close();
            }
        }

        [Test]
        public void RapidSelectionReplacesPendingContent()
        {
            var first = new object();
            var second = new object();
            var latest = new object();
            var host = CreateHost(first, ContentControlAnimation.SlideToLeft);
            var window = CreateWindow(host);

            try
            {
                window.Show();
                window.UpdateLayout();
                host.ApplyTemplate();

                host.Content = second;
                host.Content = latest;
                WaitForContent(host, latest);
                host.Content = first;
                WaitForContent(host, first);
            }
            finally
            {
                window.Close();
            }
        }

        private static AnimatedContentControl CreateHost(object content, ContentControlAnimation animation)
        {
            var grid = new FrameworkElementFactory(typeof(Grid));
            grid.SetValue(UIElement.ClipToBoundsProperty, true);
            var first = new FrameworkElementFactory(typeof(ContentPresenter), "PART_FirstContent");
            var second = new FrameworkElementFactory(typeof(ContentPresenter), "PART_SecondContent");
            grid.AppendChild(first);
            grid.AppendChild(second);

            return new AnimatedContentControl
            {
                Template = new ControlTemplate(typeof(AnimatedContentControl)) { VisualTree = grid },
                Content = content,
                AnimationType = animation,
                TransitionDuration = new Duration(TimeSpan.FromMilliseconds(60))
            };
        }

        private static Window CreateWindow(AnimatedContentControl host)
        {
            return new Window
            {
                Width = 320,
                Height = 200,
                ShowActivated = false,
                ShowInTaskbar = false,
                Content = host
            };
        }

        private static void WaitForContent(AnimatedContentControl host, object expected)
        {
            var frame = new DispatcherFrame();
            var deadline = DateTime.UtcNow.AddSeconds(3);
            var timer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(10)
            };

            timer.Tick += (sender, args) =>
            {
                if (!host.IsTransitioning || DateTime.UtcNow >= deadline)
                    frame.Continue = false;
            };

            try
            {
                timer.Start();
                Dispatcher.PushFrame(frame);
            }
            finally
            {
                timer.Stop();
            }

            var presenters = new[]
            {
                (ContentPresenter)host.Template.FindName("PART_FirstContent", host),
                (ContentPresenter)host.Template.FindName("PART_SecondContent", host)
            };
            Assert.That(host.IsTransitioning, Is.False, "Transition did not settle.");
            var visible = presenters.Where(p => p.Visibility == Visibility.Visible).ToArray();
            Assert.That(visible, Has.Length.EqualTo(1));
            Assert.That(visible[0].Content, Is.SameAs(expected));
            Assert.That(presenters.Single(p => p.Visibility != Visibility.Visible).Content, Is.Null);
        }
    }
}
