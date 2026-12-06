using System.Globalization;
using Lexplosion.UI.WPF.Core.Converters;
using NUnit.Framework;

namespace Lexplosion.Tests;

[TestFixture]
public sealed class SkinCardSizeConverterTests
{
    [TestCase(0, 1)]
    [TestCase(480, 152)]
    [TestCase(680, 218)]
    [TestCase(1200, 392)]
    public void CardWidthFitsThreeColumns(double viewportWidth, double expected)
    {
        var converter = new SkinCardSizeConverter();
        Assert.That(converter.Convert(viewportWidth, typeof(double), null, CultureInfo.InvariantCulture), Is.EqualTo(expected));
    }
}
