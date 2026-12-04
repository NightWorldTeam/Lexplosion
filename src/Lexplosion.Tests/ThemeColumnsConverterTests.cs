using System;
using System.Globalization;
using Lexplosion.UI.WPF.Core.Converters;
using NUnit.Framework;

namespace Lexplosion.Tests;

public sealed class ThemeColumnsConverterTests
{
    [TestCase(0, 1)]
    [TestCase(320, 1)]
    [TestCase(450, 2)]
    [TestCase(540, 3)]
    [TestCase(619, 3)]
    [TestCase(719, 3)]
    [TestCase(720, 4)]
    [TestCase(1500, 8)]
    public void FitsColumnsToAvailableWidth(double width, int expected)
    {
        var converter = new ThemeColumnsConverter();

        Assert.That(converter.Convert(width, typeof(int), null, CultureInfo.InvariantCulture), Is.EqualTo(expected));
    }
    [TestCase(700, 4)]
    [TestCase(970, 5)]
    public void AllowsMoreCompactColumnsInThemeManager(double width, int expected)
    {
        var converter = new ThemeColumnsConverter();

        Assert.That(converter.Convert(width, typeof(int), "170", CultureInfo.InvariantCulture), Is.EqualTo(expected));
    }
}
