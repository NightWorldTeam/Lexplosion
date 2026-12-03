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
        public void DeferredPublicationPreservesLatestDestinationWithoutAnimationCompletion()
        {
            var published = new List<object>();
            var coordinator = new NavigationTransitionCoordinator(Dispatcher.CurrentDispatcher, published.Add);
            coordinator.Resume();
            coordinator.Request("catalog");
            coordinator.DeferPublication(TimeSpan.FromMilliseconds(20));
            coordinator.Request("library");

            var frame = new DispatcherFrame();
            var timeout = new DispatcherTimer(DispatcherPriority.ApplicationIdle)
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            timeout.Tick += (sender, args) => frame.Continue = false;
            timeout.Start();
            try
            {
                Dispatcher.PushFrame(frame);
            }
            finally
            {
                timeout.Stop();
                coordinator.Suspend();
            }

            Assert.That(published, Is.EqualTo(new[] { "library" }));
        }

        [Test]
        public void ImmediateNavigationClearsSelectionDelay()
        {
            var published = new List<object>();
            var coordinator = new NavigationTransitionCoordinator(Dispatcher.CurrentDispatcher, published.Add);
            coordinator.Resume();
            coordinator.DeferPublication(TimeSpan.FromSeconds(10));
            coordinator.Request("catalog");
            DrainDispatcher();
            Assert.That(published, Is.Empty);

            coordinator.ShowImmediately("library");
            coordinator.Request("settings");
            DrainDispatcher();

            Assert.That(published, Is.EqualTo(new[] { "library", "settings" }));
        }

        [Test]
        public void CancellingDelayBeforeRenderDoesNotBlockLaterNavigation()
        {
            var published = new List<object>();
            var coordinator = new NavigationTransitionCoordinator(Dispatcher.CurrentDispatcher, published.Add);
            coordinator.Resume();
            coordinator.DeferPublication(TimeSpan.FromSeconds(10));
            coordinator.Request("catalog");
            coordinator.Suspend();

            coordinator.Request("library");
            coordinator.Resume();
            DrainDispatcher();

            Assert.That(published, Is.EqualTo(new[] { "library" }));
        }

        [Test]
        public void ImmediatePublicationCancelsDelayBeforeItStarts()
        {
            var published = new List<object>();
            var coordinator = new NavigationTransitionCoordinator(Dispatcher.CurrentDispatcher, published.Add);
            coordinator.Resume();
            coordinator.DeferPublication(TimeSpan.FromSeconds(10));
            coordinator.Request("catalog");
            coordinator.ShowImmediately("library");
            coordinator.Request("settings");
            DrainDispatcher();

            Assert.That(published, Is.EqualTo(new[] { "library", "settings" }));
        }

        private static void DrainDispatcher()
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() => frame.Continue = false), DispatcherPriority.ContextIdle);
            Dispatcher.PushFrame(frame);
        }
    }
}
