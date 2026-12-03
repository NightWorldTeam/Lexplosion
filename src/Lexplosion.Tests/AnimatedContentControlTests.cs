using System;
using System.Threading;
using System.Threading.Tasks;
using Lexplosion.Logic.Lifecycle;
using Lexplosion.UI.WPF.Core.Lifecycle;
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
                AssertDisplayedContent(host, second);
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
                AssertDisplayedContent(host, latest);
                WaitForContent(host, latest);
                host.Content = first;
                WaitForContent(host, first);
            }
            finally
            {
                window.Close();
            }
        }

        [Test]
        public void PreviouslyDisplayedViewCanBeReattachedWithoutRecreation()
        {
            var first = new Border { Child = new TextBlock { Text = "Catalog" } };
            var second = new Border { Child = new TextBlock { Text = "Library" } };
            var originalChild = first.Child;
            var host = CreateHost(first, ContentControlAnimation.Fade);
            var window = CreateWindow(host);

            try
            {
                window.Show();
                window.UpdateLayout();
                host.ApplyTemplate();
                host.Content = second;
                WaitForContent(host, second);
                host.Content = first;
                WaitForContent(host, first);
                window.UpdateLayout();

                Assert.That(first.IsLoaded, Is.True);
                Assert.That(first.Child, Is.SameAs(originalChild));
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
            grid.AppendChild(first);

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

            Assert.That(host.IsTransitioning, Is.False, "Transition did not settle.");
            AssertDisplayedContent(host, expected);
        }

        private static void AssertDisplayedContent(AnimatedContentControl host, object expected)
        {
            var presenter = (ContentPresenter)host.Template.FindName("PART_FirstContent", host);
            Assert.That(presenter.Visibility, Is.EqualTo(Visibility.Visible));
            Assert.That(presenter.Content, Is.SameAs(expected));
        }

        [Test]
        public void PageIsVisibleBeforeItsDataLoadCompletes()
        {
            var model = new PendingPage();
            var host = CreateHost(new object(), ContentControlAnimation.SlideToLeft);
            var window = CreateWindow(host);

            var view = new FrameworkElementFactory(typeof(Border));
            view.SetValue(AsyncLoadOnVisible.EnabledProperty, true);
            host.ContentTemplate = new DataTemplate { VisualTree = view };

            try
            {
                window.Show();
                window.UpdateLayout();
                host.ApplyTemplate();

                host.Content = model;
                AssertDisplayedContent(host, model);
                Assert.That(model.Started, Is.False);

                var frame = new DispatcherFrame();
                var deadline = DateTime.UtcNow.AddSeconds(3);
                var timer = new DispatcherTimer(DispatcherPriority.Background)
                {
                    Interval = TimeSpan.FromMilliseconds(10)
                };
                timer.Tick += (sender, args) =>
                {
                    if (model.Started || DateTime.UtcNow >= deadline)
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

                Assert.That(model.Started, Is.True);
                Assert.That(model.Completion.Task.IsCompleted, Is.False);
                AssertDisplayedContent(host, model);
            }
            finally
            {
                model.Completion.TrySetResult(true);
                window.Close();
            }
        }

        [Test]
        public void HiddenPageDoesNotStartDeferredLoadingUntilVisibleAgain()
        {
            var model = new PendingPage();
            var view = new Border();
            AsyncLoadOnVisible.SetEnabled(view, true);
            var window = new Window
            {
                Width = 320,
                Height = 200,
                ShowActivated = false,
                ShowInTaskbar = false,
                Content = view
            };

            try
            {
                window.Show();
                window.UpdateLayout();

                view.DataContext = model;
                view.Visibility = Visibility.Collapsed;
                Dispatcher.CurrentDispatcher.Invoke(new Action(() => { }), DispatcherPriority.ApplicationIdle);

                Assert.That(model.Started, Is.False);

                view.Visibility = Visibility.Visible;
                Dispatcher.CurrentDispatcher.Invoke(new Action(() => { }), DispatcherPriority.ApplicationIdle);

                Assert.That(model.Started, Is.True);
                Assert.That(model.Completion.Task.IsCompleted, Is.False);
            }
            finally
            {
                model.Completion.TrySetResult(true);
                window.Close();
            }
        }

        private sealed class PendingPage : IAsyncLoadable
        {
            public TaskCompletionSource<bool> Completion { get; } = new();
            public bool Started { get; private set; }

            public Task EnsureLoadedAsync(CancellationToken cancellationToken = default)
            {
                Started = true;
                return Completion.Task;
            }
        }
    }
}
