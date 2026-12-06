using System.Windows;
using Lexplosion.UI.WPF.TrayMenu;
using NUnit.Framework;

namespace Lexplosion.Tests;

[TestFixture]
public sealed class TrayMenuPlacementTests
{
    [TestCase(400, 800, 310, 646)]
    [TestCase(950, 800, 800, 646)]
    [TestCase(10, 800, 0, 646)]
    [TestCase(400, -20, 310, 4)]
    [TestCase(-20, 400, 4, 335)]
    [TestCase(1000, 400, 796, 335)]
    public void MenuOpensInwardAndRemainsInWorkArea(int x, int y, int expectedX, int expectedY)
    {
        var point = TrayMenuPlacement.Calculate(new Rect(0, 0, 1000, 800),
            new Rect(x, y, 20, 20), new Size(200, 150), 4);

        Assert.That(point, Is.EqualTo(new Point(expectedX, expectedY)));
    }

    [Test]
    public void MenuUsesNegativeCoordinatesOnSecondaryMonitor()
    {
        var point = TrayMenuPlacement.Calculate(new Rect(-1920, -200, 1920, 1000),
            new Rect(-100, 800, 30, 30), new Size(300, 225), 6);

        Assert.That(point, Is.EqualTo(new Point(-300, 569)));
    }

    [Test]
    public void MenuCanUseClickPositionWhenIconBoundsAreUnavailable()
    {
        var point = TrayMenuPlacement.Calculate(new Rect(0, 0, 1000, 800),
            new Rect(600, 700, 0, 0), new Size(200, 150), 4);

        Assert.That(point, Is.EqualTo(new Point(500, 546)));
    }
    [TestCase(50, 250, false, false, 50, 199)]
    [TestCase(250, -20, false, false, 250, 1)]
    [TestCase(-20, 70, true, false, 1, 70)]
    [TestCase(330, 150, false, true, 299, 150)]
    [TestCase(0, 250, false, false, 27, 199)]
    [TestCase(300, 250, false, false, 273, 199)]
    public void PointerFacesIconAndAvoidsRoundedCorners(double x, double y, bool leftTaskbar, bool rightTaskbar, double expectedX, double expectedY)
    {
        var geometry = TrayMenuPlacement.CalculatePointer(new Size(300, 200), new Point(x, y), leftTaskbar, rightTaskbar);
        var bounds = geometry.Bounds;

        if (leftTaskbar || rightTaskbar)
        {
            Assert.That(bounds.Top + bounds.Height / 2, Is.EqualTo(expectedY).Within(0.01));
            Assert.That(leftTaskbar ? bounds.Left : bounds.Right, Is.EqualTo(expectedX).Within(1));
        }
        else
        {
            Assert.That(bounds.Left + bounds.Width / 2, Is.EqualTo(expectedX).Within(0.01));
            Assert.That(y < 100 ? bounds.Top : bounds.Bottom, Is.EqualTo(expectedY).Within(1));
        }
    }
}
