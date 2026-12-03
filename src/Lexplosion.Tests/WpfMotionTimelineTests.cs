using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Lexplosion.UI.WPF.Core.Animations;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public sealed class WpfMotionTimelineTests
    {
        [Test]
        public void CompletedMotionRetainsFinalValueUntilOwnerCancels()
        {
            var target = new Border { Opacity = 1 };
            var timeline = new WpfMotionTimeline();
            var frame = new DispatcherFrame();
            var timeout = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromSeconds(3)
            };

            int completed = 0;
            double finalOpacity = double.NaN;
            timeout.Tick += (sender, args) => frame.Continue = false;
            timeline.Add(target, UIElement.OpacityProperty,
                new DoubleAnimation(1, 0.25, TimeSpan.FromMilliseconds(30)));

            try
            {
                timeout.Start();
                timeline.Begin(target, () =>
                {
                    completed++;
                    // The presentation host settles the page in a later operation.
                    target.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        finalOpacity = target.Opacity;
                        frame.Continue = false;
                    }), DispatcherPriority.Background);
                });
                Dispatcher.PushFrame(frame);

                Assert.That(completed, Is.EqualTo(1), "Animation completion was not delivered.");
                Assert.That(finalOpacity, Is.EqualTo(0.25).Within(0.001));
            }
            finally
            {
                timeout.Stop();
                timeline.Cancel();
            }
        }

        [Test]
        public void CancellingMotionDoesNotInvokeCompletion()
        {
            var target = new Border();
            var timeline = new WpfMotionTimeline();
            var frame = new DispatcherFrame();
            var timeout = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(150)
            };

            int completed = 0;
            timeout.Tick += (sender, args) => frame.Continue = false;
            timeline.Add(target, UIElement.OpacityProperty,
                new DoubleAnimation(1, 0.25, TimeSpan.FromMilliseconds(30)));

            try
            {
                timeline.Begin(target, () => completed++);
                timeline.Cancel();
                timeout.Start();
                Dispatcher.PushFrame(frame);

                Assert.That(completed, Is.Zero);
            }
            finally
            {
                timeout.Stop();
                timeline.Cancel();
            }
        }
    }
}
