using System;
using System.Threading;
using System.Threading.Tasks;
using Lexplosion.Logic.Lifecycle;
using Lexplosion.UI.WPF.Core.Lifecycle;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;
using Lexplosion.UI.WPF.Core;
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

        [TestCase(ContentControlAnimation.SlideToLeft)]
        [TestCase(ContentControlAnimation.SoftReveal)]
        public void RapidSelectionReplacesPendingContent(ContentControlAnimation animation)
        {
            var first = new object();
            var second = new object();
            var latest = new object();
            var host = CreateHost(first, animation);
            var window = CreateWindow(host);

            try
            {
                window.Show();
                window.UpdateLayout();
                host.ApplyTemplate();

                host.Content = second;
                host.Content = latest;
                if (animation == ContentControlAnimation.SoftReveal)
                {
                    var snapshot = (Rectangle)host.Template.FindName("PART_PaintArea", host);
                    Assert.That(snapshot.Fill, Is.Null);
                    Assert.That(snapshot.Visibility, Is.EqualTo(Visibility.Collapsed));
                }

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

        [TestCase(ContentControlAnimation.Fade)]
        [TestCase(ContentControlAnimation.SoftReveal)]
        [TestCase(ContentControlAnimation.SlideToLeft)]
        [TestCase(ContentControlAnimation.SlideToRight)]
        [TestCase(ContentControlAnimation.SlideToTop)]
        [TestCase(ContentControlAnimation.SlideToBottom)]
        public void EntranceIsPreparedBeforeFirstRenderAndSettles(ContentControlAnimation animation)
        {
            if (!AnimationPreferences.Enabled)
                Assert.Ignore("Animations are disabled by the current environment.");

            var host = CreateHost(new object(), animation);
            var window = CreateWindow(host);

            try
            {
                window.Show();
                window.UpdateLayout();
                host.ApplyTemplate();

                var next = new object();
                host.Content = next;
                var presenter = (ContentPresenter)host.Template.FindName("PART_FirstContent", host);

                Assert.That(presenter.Content, Is.SameAs(next));
                Assert.That(host.IsTransitioning, Is.True);

                if (animation == ContentControlAnimation.Fade || animation == ContentControlAnimation.SoftReveal)
                {
                    Assert.That(presenter.Opacity, Is.LessThan(0.5));
                }
                else
                {
                    var transform = presenter.RenderTransform as TranslateTransform;
                    Assert.That(transform, Is.Not.Null);
                    var offset = animation == ContentControlAnimation.SlideToTop || animation == ContentControlAnimation.SlideToBottom
                        ? transform.Y : transform.X;
                    var expectedSign = animation == ContentControlAnimation.SlideToRight || animation == ContentControlAnimation.SlideToBottom ? -1 : 1;
                    var distance = animation == ContentControlAnimation.SlideToTop || animation == ContentControlAnimation.SlideToBottom
                        ? presenter.ActualHeight : presenter.ActualWidth;
                    Assert.That(offset * expectedSign, Is.EqualTo(distance).Within(0.01));
                    Assert.That(presenter.Opacity, Is.Zero);
                    var snapshot = (Rectangle)host.Template.FindName("PART_PaintArea", host);
                    Assert.That(snapshot.Fill, Is.TypeOf<ImageBrush>());
                    Assert.That(snapshot.Visibility, Is.EqualTo(Visibility.Visible));
                    Assert.That(snapshot.IsHitTestVisible, Is.False);
                }

                WaitForContent(host, next);
                Assert.That(presenter.Opacity, Is.EqualTo(1));
                Assert.That(presenter.RenderTransform, Is.Null);
                var paintArea = (Rectangle)host.Template.FindName("PART_PaintArea", host);
                Assert.That(paintArea.Fill, Is.Null);
                Assert.That(paintArea.Visibility, Is.EqualTo(Visibility.Collapsed));
            }
            finally
            {
                window.Close();
            }
        }

        [TestCase(ContentControlAnimation.LiveSlideToLeft, 1)]
        [TestCase(ContentControlAnimation.LiveSlideToRight, -1)]
        public void LiveSlideRetainsOutgoingViewOnlyUntilCompletion(ContentControlAnimation animation, int direction)
        {
            var first = new Border { Child = new TextBlock { Text = "First" } };
            var second = new Border { Child = new TextBlock { Text = "Second" } };
            var host = CreateHost(first, animation, forceAnimations: true);
            var window = CreateWindow(host);

            try
            {
                window.Show();
                window.UpdateLayout();
                host.ApplyTemplate();
                host.TransitionDuration = new Duration(TimeSpan.FromMilliseconds(380));
                var outgoing = (ContentPresenter)host.Template.FindName("PART_FirstContent", host);
                var incoming = (ContentPresenter)host.Template.FindName("PART_SecondContent", host);
                var snapshot = (Rectangle)host.Template.FindName("PART_PaintArea", host);

                host.Content = second;

                Assert.That(host.IsTransitioning, Is.True);
                Assert.That(outgoing.Content, Is.SameAs(first));
                Assert.That(outgoing.IsHitTestVisible, Is.False);
                Assert.That(incoming.Content, Is.SameAs(second));
                Assert.That(incoming.Opacity, Is.Zero);
                Assert.That(outgoing.Opacity, Is.EqualTo(1));
                Assert.That(((TranslateTransform)incoming.RenderTransform).X, Is.EqualTo(direction * outgoing.ActualWidth).Within(0.01));
                Assert.That(snapshot.Fill, Is.Null);

                // A layout invalidation just before the first frame must not
                // turn the transition into a delayed instantaneous swap.
                incoming.InvalidateArrange();
                WaitForLiveMotion(host, incoming, outgoing);
                WaitUntilSettled(host);
                Assert.That(outgoing.Content, Is.Null);
                Assert.That(outgoing.Visibility, Is.EqualTo(Visibility.Collapsed));
                Assert.That(incoming.Content, Is.SameAs(second));
                Assert.That(incoming.RenderTransform, Is.Null);
                Assert.That(incoming.Opacity, Is.EqualTo(1));
                Assert.That(outgoing.Opacity, Is.EqualTo(1));
                Assert.That(incoming.HasAnimatedProperties, Is.False);
                Assert.That(outgoing.HasAnimatedProperties, Is.False);

                host.Content = first;
                WaitUntilSettled(host);
                Assert.That(incoming.Content, Is.Null);
                Assert.That(outgoing.Content, Is.SameAs(first));
                Assert.That(snapshot.Fill, Is.Null);
            }
            finally
            {
                window.Close();
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LiveSlideHidesScrollBarsWithoutChangingLayout(bool interrupt)
        {
            var firstBar = new ScrollBar { Width = 10, HorizontalAlignment = HorizontalAlignment.Right };
            var secondBar = new ScrollBar { Width = 10, HorizontalAlignment = HorizontalAlignment.Right };
            var first = new Border { Child = firstBar };
            var second = new Border { Child = secondBar };
            var host = CreateHost(first, ContentControlAnimation.LiveSlideToLeft, forceAnimations: true);
            host.TransitionDuration = new Duration(TimeSpan.FromMilliseconds(380));
            host.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("/Lexplosion;component/Resources/Styles/ScrollBar.xaml", UriKind.Relative)
            });

            var window = CreateWindow(host);
            try
            {
                window.Show();
                window.UpdateLayout();
                Assert.That(firstBar.Opacity, Is.EqualTo(1));
                double width = firstBar.ActualWidth;

                host.Content = second;
                window.UpdateLayout();

                Assert.That(host.IsTransitioning, Is.True);
                Assert.That(firstBar.Opacity, Is.Zero);
                Assert.That(secondBar.Opacity, Is.Zero);
                Assert.That(secondBar.IsHitTestVisible, Is.False);
                Assert.That(firstBar.ActualWidth, Is.EqualTo(width));
                Assert.That(secondBar.ActualWidth, Is.EqualTo(width));
                Assert.That(secondBar.Visibility, Is.EqualTo(Visibility.Visible));

                if (interrupt)
                {
                    host.AnimationType = ContentControlAnimation.None;
                    host.Content = first;
                }

                WaitUntilSettled(host);
                var current = interrupt ? firstBar : secondBar;
                Assert.That(current.Opacity, Is.EqualTo(1));
                Assert.That(current.IsHitTestVisible, Is.True);
                Assert.That(current.ActualWidth, Is.EqualTo(width));
            }
            finally
            {
                window.Close();
            }
        }

        private static void WaitForLiveMotion(AnimatedContentControl host, ContentPresenter incoming, ContentPresenter outgoing)
        {
            var frame = new DispatcherFrame();
            var deadline = DateTime.UtcNow.AddSeconds(3);
            bool started = false;
            var timer = new DispatcherTimer(DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(10)
            };

            timer.Tick += (sender, args) =>
            {
                if (incoming.RenderTransform is TranslateTransform incomingTransform &&
                    outgoing.RenderTransform is TranslateTransform outgoingTransform &&
                    incomingTransform.HasAnimatedProperties && outgoingTransform.HasAnimatedProperties)
                {
                    double width = outgoing.ActualWidth;
                    double offset = Math.Abs(incomingTransform.X);
                    started = offset > 0.1 && offset < width - 0.1 &&
                        incoming.Opacity > 0 && incoming.Opacity < 1 &&
                        outgoing.Opacity > 0 && outgoing.Opacity < 1 &&
                        Math.Abs(Math.Abs(incomingTransform.X - outgoingTransform.X) - width) < 1;
                }
                if (started || !host.IsTransitioning || DateTime.UtcNow >= deadline)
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

            Assert.That(started, Is.True, "Both presenters must slide and fade instead of snapping to the next page.");
        }

        private static AnimatedContentControl CreateHost(object content, ContentControlAnimation animation, bool forceAnimations = false)
        {
            var grid = new FrameworkElementFactory(typeof(Grid));
            grid.SetValue(UIElement.ClipToBoundsProperty, true);
            var first = new FrameworkElementFactory(typeof(ContentPresenter), "PART_FirstContent");
            first.SetValue(ContentPresenter.ContentProperty, null);
            first.SetBinding(ContentPresenter.ContentTemplateProperty, new Binding(nameof(ContentControl.ContentTemplate))
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });
            first.SetBinding(ContentPresenter.ContentTemplateSelectorProperty, new Binding(nameof(ContentControl.ContentTemplateSelector))
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });
            first.SetBinding(ContentPresenter.ContentStringFormatProperty, new Binding(nameof(ContentControl.ContentStringFormat))
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });
            grid.AppendChild(first);
            var second = new FrameworkElementFactory(typeof(ContentPresenter), "PART_SecondContent");
            second.SetValue(ContentPresenter.ContentProperty, null);
            second.SetBinding(ContentPresenter.ContentTemplateProperty, new Binding(nameof(ContentControl.ContentTemplate))
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });
            second.SetBinding(ContentPresenter.ContentTemplateSelectorProperty, new Binding(nameof(ContentControl.ContentTemplateSelector))
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });
            second.SetBinding(ContentPresenter.ContentStringFormatProperty, new Binding(nameof(ContentControl.ContentStringFormat))
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });
            second.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            grid.AppendChild(second);
            var snapshot = new FrameworkElementFactory(typeof(Rectangle), "PART_PaintArea");
            snapshot.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            snapshot.SetValue(UIElement.IsHitTestVisibleProperty, false);
            grid.AppendChild(snapshot);

            AnimatedContentControl host = forceAnimations ? new AnimationTestHost() : new AnimatedContentControl();
            host.Template = new ControlTemplate(typeof(AnimatedContentControl)) { VisualTree = grid };
            host.Content = content;
            host.AnimationType = animation;
            host.TransitionDuration = new Duration(TimeSpan.FromMilliseconds(60));
            return host;
        }

        private sealed class AnimationTestHost : AnimatedContentControl
        {
            protected override bool AreAnimationsEnabled => true;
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
            WaitUntilSettled(host);
            AssertDisplayedContent(host, expected);
        }

        private static void WaitUntilSettled(AnimatedContentControl host)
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
