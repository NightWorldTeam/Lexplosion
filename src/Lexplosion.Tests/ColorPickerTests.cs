using Lexplosion.UI.WPF.NWColorTools;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    public sealed class ColorPickerTests
    {
        [TestCase(0, 0, 0)]
        [TestCase(255, 255, 255)]
        [TestCase(128, 128, 128)]
        [TestCase(255, 0, 1)]
        [TestCase(1, 2, 15)]
        [TestCase(22, 127, 252)]
        public void RgbRoundTripPreservesColor(int r, int g, int b)
        {
            var hsv = new HSV(new ColorModel((byte)r, (byte)g, (byte)b));
            var rgb = hsv.ToRGBTuple();
            Assert.That(rgb, Is.EqualTo(((byte)r, (byte)g, (byte)b)));
        }

        [TestCase(0)]
        [TestCase(360)]
        [TestCase(-360)]
        public void HueWrapsAtFullRotation(int hue)
        {
            Assert.That(new HSV(hue, 1, 1).ToRGBTuple(), Is.EqualTo(((byte)255, (byte)0, (byte)0)));
        }

        [Test]
        public void HexPadsEveryChannel()
        {
            Assert.That(new ColorModel(1, 2, 15).ToHex(), Is.EqualTo("#01020f"));
        }
    }
}
