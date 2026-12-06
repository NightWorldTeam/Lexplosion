using Lexplosion.UI.WPF.Extensions;
using NUnit.Framework;
using System.Threading;

namespace Lexplosion.Tests;

[TestFixture]
[Apartment(ApartmentState.STA)]
public sealed class IconGeometryTests
{
    [TestCase("M 0,0 L 10,10")]
    [TestCase("M 0,0 L 10,0 L 10,10 Z")]
    public void IdenticalIconsShareFrozenGeometry(string data)
    {
        var first = PathExtensions.GetIconGeometry(data);
        var second = PathExtensions.GetIconGeometry(data);

        Assert.That(first.IsFrozen, Is.True);
        Assert.That(second, Is.SameAs(first));
    }
}
