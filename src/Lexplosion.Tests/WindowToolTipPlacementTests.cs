using System.Windows;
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

        [TestCase(10, 10)]
        [TestCase(290, 10)]
        [TestCase(10, 190)]
        [TestCase(290, 190)]
        public void PointerPlacementStaysNearPointerAndInsideWindow(double x, double y)
        {
            var bounds = new Rect(0, 0, 300, 200);
            var popup = new Size(100, 40);
            var point = WindowToolTipPlacement.CalculateNearPointer(bounds, popup, new Point(x, y));

            Assert.That(point.X, Is.GreaterThanOrEqualTo(bounds.Left));
            Assert.That(point.Y, Is.GreaterThanOrEqualTo(bounds.Top));
            Assert.That(point.X + popup.Width, Is.LessThanOrEqualTo(bounds.Right));
            Assert.That(point.Y + popup.Height, Is.LessThanOrEqualTo(bounds.Bottom));
            Assert.That(System.Math.Min(System.Math.Abs(point.X - x), System.Math.Abs(point.X + popup.Width - x)), Is.LessThanOrEqualTo(8));
            Assert.That(System.Math.Min(System.Math.Abs(point.Y - y), System.Math.Abs(point.Y + popup.Height - y)), Is.LessThanOrEqualTo(8));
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
