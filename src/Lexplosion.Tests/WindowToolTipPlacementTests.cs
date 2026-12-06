using System.Windows;
using System.Windows.Controls;
using System.Threading;
using System.Windows.Threading;
using Lexplosion.UI.WPF.Core;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    public sealed class WindowToolTipPlacementTests
    {
        [TestCase(-20, -20, 300, 200)]
        [TestCase(-280, -20, 300, 200)]
        [TestCase(-20, -180, 300, 200)]
        [TestCase(-280, -180, 300, 200)]
        public void PopupRemainsInsideOwnerAtEveryCorner(double x, double y, double width, double height)
        {
            var bounds = new Rect(x, y, width, height);
            var popup = new Size(120, 80);
            var point = WindowToolTipPlacement.Calculate(bounds, popup, new Size(20, 20), new Point());

            Assert.That(point.X, Is.GreaterThanOrEqualTo(bounds.Left));
            Assert.That(point.Y, Is.GreaterThanOrEqualTo(bounds.Top));
            Assert.That(point.X + popup.Width, Is.LessThanOrEqualTo(bounds.Right));
            Assert.That(point.Y + popup.Height, Is.LessThanOrEqualTo(bounds.Bottom));
        }

        [TestCase(false)]
        [TestCase(true)]
        [Apartment(ApartmentState.STA)]
        public void PopupClosesWhenTargetIsRecycledOrHidden(bool hide)
        {
            var target = new Button { Content = "Target" };
            var window = new Window { Content = target, Width = 320, Height = 200, ShowInTaskbar = false, ShowActivated = false };
            var tooltip = new ToolTip { Content = "Details", PlacementTarget = target };
            WindowToolTipPlacement.SetIsEnabled(tooltip, true);

            try
            {
                window.Show();
                window.UpdateLayout();
                tooltip.IsOpen = true;
                target.Dispatcher.Invoke(new System.Action(() => { }), DispatcherPriority.ApplicationIdle);
                Assert.That(tooltip.IsOpen, Is.True);

                if (hide)
                    target.Visibility = Visibility.Collapsed;
                else
                    target.DataContext = new object();

                Assert.That(tooltip.IsOpen, Is.False);
            }
            finally
            {
                tooltip.IsOpen = false;
                WindowToolTipPlacement.SetIsEnabled(tooltip, false);
                window.Close();
            }
        }

        [Test]
        public void PopupCentersAboveTheTargetWhenSpaceIsAvailable()
        {
            var point = WindowToolTipPlacement.Calculate(new Rect(-200, -100, 400, 200),
                new Size(100, 40), new Size(20, 20), new Point());

            Assert.That(point, Is.EqualTo(new Point(-40, -46)));
        }

        [Test]
        public void PopupFlipsBelowAtTheTopOfTheWindow()
        {
            var point = WindowToolTipPlacement.Calculate(new Rect(-100, -4, 200, 170),
                new Size(100, 50), new Size(20, 20), new Point());

            Assert.That(point.Y, Is.EqualTo(26));
        }

        [Test]
        public void PopupFlipsAboveWhenThereIsNoRoomBelow()
        {
            var point = WindowToolTipPlacement.Calculate(new Rect(-100, -150, 200, 170),
                new Size(100, 50), new Size(20, 20), new Point());

            Assert.That(point.Y, Is.EqualTo(-56));
        }
    }
}
