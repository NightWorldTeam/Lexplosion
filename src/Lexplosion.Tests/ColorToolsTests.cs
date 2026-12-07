using System;
using System.Windows.Media;
using Lexplosion.UI.WPF.Tools;
using Lexplosion.UI.WPF.NWColorTools;
using NUnit.Framework;

namespace Lexplosion.Tests;

[TestFixture]
public sealed class ColorToolsTests
{
    [TestCase("#123", "#FF112233")]
    [TestCase("123456", "#FF123456")]
    [TestCase("#80123456", "#80123456")]
    [TestCase("red", "#FFFF0000")]
    public void ParsesSupportedColors(string input, string expected)
    {
        Assert.That(ColorTools.ConvertColor(input)?.ToString(), Is.EqualTo(expected));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("#12345")]
    [TestCase("#GGGGGG")]
    public void RejectsInvalidColors(string input)
    {
        Assert.That(ColorTools.ConvertColor(input), Is.Null);
    }

    [Test]
    public void HexFormattingPadsAllChannels()
    {
        Assert.That(ColorTools.GetHexByColor(Color.FromRgb(1, 10, 15)), Is.EqualTo("#010A0F"));
    }

    [TestCase(-200, 0)]
    [TestCase(-100, 0)]
    [TestCase(0, 0)]
    [TestCase(50, 128)]
    [TestCase(200, 255)]
    public void BrightnessClampsAndPreservesAlpha(float percentage, int expected)
    {
        var color = ColorTools.GetLighterColor(Color.FromArgb(128, 0, 0, 0), percentage);
        Assert.That(color, Is.EqualTo(Color.FromArgb(128, (byte)expected, (byte)expected, (byte)expected)));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(17)]
    public void GradientsPreserveCountAndEndpoints(int count)
    {
        var start = Color.FromArgb(20, 255, 0, 20);
        var end = Color.FromArgb(220, 255, 20, 0);
        foreach (var colors in new[] { Gradient.GenerateGradient(start, end, count), Gradient.GenerateGradient(start, end, count, true) })
        {
            Assert.That(colors.Length, Is.EqualTo(count));
            if (count > 0)
                Assert.That(colors[0], Is.EqualTo(start));

            if (count > 1)
                Assert.That(colors[count - 1], Is.EqualTo(end));
        }
    }

    [Test]
    public void HsvRejectsEitherMismatchedArray()
    {
        Assert.That(HSV.ParseArraysToHSV(new[] { 0 }, new double[0], new[] { 1d }), Is.Empty);
        Assert.That(HSV.ParseArraysToHSV(new[] { 0 }, new[] { 1d }, new double[0]), Is.Empty);
    }

    [Test]
    public void MutableRgbAndHueStayConsistent()
    {
        var color = new ColorModel(255, 0, 0);
        color.R = 0;
        color.G = 255;
        Assert.That(color.Hue, Is.EqualTo(120));
        var hsv = new HSV(color);
        hsv.Hue = 480;
        Assert.That(hsv.ToRGBTuple(), Is.EqualTo(((byte)0, (byte)255, (byte)0)));
    }
}
