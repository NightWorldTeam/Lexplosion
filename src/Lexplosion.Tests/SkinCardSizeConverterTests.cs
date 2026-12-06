using System.Globalization;
using Lexplosion.UI.WPF.Core.Converters;
using NUnit.Framework;

namespace Lexplosion.Tests;

[TestFixture]
public sealed class SkinCardSizeConverterTests
{
    [TestCase(0, 1)]
    [TestCase(480, 148)]
    [TestCase(680, 214)]
    [TestCase(1200, 388)]
    public void CardWidthFitsThreeColumns(double viewportWidth, double expected)
    {
        var converter = new SkinCardSizeConverter();
        Assert.That(converter.Convert(viewportWidth, typeof(double), null, CultureInfo.InvariantCulture), Is.EqualTo(expected));
    }
}
