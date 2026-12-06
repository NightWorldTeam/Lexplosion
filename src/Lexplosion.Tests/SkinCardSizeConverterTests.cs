using System.Globalization;
using Lexplosion.UI.WPF.Core.Converters;
using NUnit.Framework;

namespace Lexplosion.Tests;

[TestFixture]
public sealed class SkinCardSizeConverterTests
{
    [TestCase(0, 104)]
    [TestCase(480, 104)]
    [TestCase(680, 128)]
    [TestCase(1200, 156)]
    public void CardWidthStaysWithinCompactBounds(double viewportWidth, double expected)
    {
        var converter = new SkinCardSizeConverter();
        Assert.That(converter.Convert(viewportWidth, typeof(double), null, CultureInfo.InvariantCulture), Is.EqualTo(expected));
    }
}
