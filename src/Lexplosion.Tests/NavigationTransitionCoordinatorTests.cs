using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Threading;
using Lexplosion.UI.WPF.Core.Animations;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public sealed class NavigationTransitionCoordinatorTests
    {
        [Test]
        public void LatestDestinationIsPublishedWithoutAnimationCallbacks()
        {
            var published = new List<object>();
            var coordinator = new NavigationTransitionCoordinator(Dispatcher.CurrentDispatcher, published.Add);
            coordinator.Resume();

            coordinator.Request("catalog");
            coordinator.Request("library");
            coordinator.Request("settings");

            Assert.That(published, Is.Empty);

            DrainDispatcher();

            Assert.That(published, Is.EqualTo(new[] { "settings" }));
        }

        [Test]
        public void SuspendedCoordinatorDoesNotPublishUntilResumed()
        {
            var published = new List<object>();
            var coordinator = new NavigationTransitionCoordinator(Dispatcher.CurrentDispatcher, published.Add);
            coordinator.Resume();
            coordinator.Request("catalog");
            coordinator.Suspend();

            DrainDispatcher();
            Assert.That(published, Is.Empty);

            coordinator.Request("library");
            coordinator.Resume();
            DrainDispatcher();

            Assert.That(published, Is.EqualTo(new[] { "library" }));
        }

        [Test]
        public void ImmediateContentInvalidatesPendingNavigation()
        {
            var published = new List<object>();
            var coordinator = new NavigationTransitionCoordinator(Dispatcher.CurrentDispatcher, published.Add);
            coordinator.Resume();
            coordinator.Request("catalog");
            coordinator.ShowImmediately("library");

            DrainDispatcher();

            Assert.That(published, Is.EqualTo(new[] { "library" }));
        }

        [Test]
        public void PublicationRunsAfterPendingRenderAndDoesNotWaitForAnimation()
        {
            var published = new List<object>();
            var dispatcher = Dispatcher.CurrentDispatcher;
            var coordinator = new NavigationTransitionCoordinator(dispatcher, published.Add);
            coordinator.Resume();
            coordinator.Request("catalog");

            dispatcher.BeginInvoke(new Action(() =>
            {
                published.Add("render");
                coordinator.Request("library");
            }), DispatcherPriority.Render);

            DrainDispatcher();

            Assert.That(published, Is.EqualTo(new[] { "render", "library" }));
        }

        [Test]
        public void RequestDuringPublicationIsNotLost()
        {
            var published = new List<object>();
            NavigationTransitionCoordinator coordinator = null;
            coordinator = new NavigationTransitionCoordinator(Dispatcher.CurrentDispatcher, content =>
            {
                published.Add(content);
                if (Equals(content, "catalog"))
                    coordinator.Request("library");
            });
            coordinator.Resume();
            coordinator.Request("catalog");

            DrainDispatcher();

            Assert.That(published, Is.EqualTo(new[] { "catalog", "library" }));
        }

        [Test]
        public void RepeatedDestinationIsNotPublishedAgain()
        {
            var published = new List<object>();
            var coordinator = new NavigationTransitionCoordinator(Dispatcher.CurrentDispatcher, published.Add);
            coordinator.Resume();
            var content = new object();
            coordinator.Request(content);
            DrainDispatcher();

            coordinator.Request(content);
            DrainDispatcher();

            Assert.That(published, Has.Count.EqualTo(1));
        }

        [Test]
        public void NewRequestAfterImmediatePublicationUsesLatestDestination()
        {
            var published = new List<object>();
            var coordinator = new NavigationTransitionCoordinator(Dispatcher.CurrentDispatcher, published.Add);
            coordinator.Resume();
            coordinator.Request("catalog");
            coordinator.ShowImmediately("library");
            coordinator.Request("settings");

            DrainDispatcher();

            Assert.That(published, Is.EqualTo(new[] { "library", "settings" }));
        }

        [Test]
        public void DeferredHeavyPageDoesNotPublishBeforeItsRenderOpportunity()
        {
            var published = new List<object>();
            var coordinator = new NavigationTransitionCoordinator(Dispatcher.CurrentDispatcher, published.Add);
            coordinator.Resume();

            coordinator.Request("library", waitForRender: true);
            Assert.That(published, Is.Empty);

            coordinator.Request("settings");
            DrainDispatcher();

            Assert.That(published, Is.EqualTo(new[] { "settings" }));
        }

        [Test]
        public void ImmediatePublicationCancelsDeferredHeavyPage()
        {
            var published = new List<object>();
            var coordinator = new NavigationTransitionCoordinator(Dispatcher.CurrentDispatcher, published.Add);
            coordinator.Resume();

            coordinator.Request("library", waitForRender: true);
            coordinator.ShowImmediately("settings");
            DrainDispatcher();

            Assert.That(published, Is.EqualTo(new[] { "settings" }));
        }

        [Test]
        public void DeferredHeavyPageCanStillPublishWhenRenderingIsUnavailable()
        {
            var published = new List<object>();
            var coordinator = new NavigationTransitionCoordinator(Dispatcher.CurrentDispatcher, published.Add);
            coordinator.Resume();

            var frame = new DispatcherFrame();
            var deadline = DateTime.UtcNow.AddSeconds(3);
            var timer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(10)
            };
            timer.Tick += (sender, args) =>
            {
                if (published.Count != 0 || DateTime.UtcNow >= deadline)
                    frame.Continue = false;
            };

            try
            {
                coordinator.Request("library", waitForRender: true);
                timer.Start();
                Dispatcher.PushFrame(frame);

                Assert.That(published, Is.EqualTo(new[] { "library" }));
            }
            finally
            {
                timer.Stop();
                coordinator.Suspend();
            }
        }

        private static void DrainDispatcher()
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() => frame.Continue = false), DispatcherPriority.ContextIdle);
            Dispatcher.PushFrame(frame);
        }
    }
}
