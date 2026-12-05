using System.Windows.Media;
using Lexplosion.UI.WPF.Core.Resources.Theme;
using NUnit.Framework;

namespace Lexplosion.Tests;

public sealed class ThemePaletteFilterTests
{
    [TestCase("#FF0010", ThemeColorFamily.Red)]
    [TestCase("#FF1000", ThemeColorFamily.Red)]
    [TestCase("#FF8100", ThemeColorFamily.Orange)]
    [TestCase("#36291B", ThemeColorFamily.Brown)]
    [TestCase("#B99A64", ThemeColorFamily.Brown)]
    [TestCase("#FFDD00", ThemeColorFamily.Yellow)]
    [TestCase("#A0DF31", ThemeColorFamily.Lime)]
    [TestCase("#25C68B", ThemeColorFamily.Green)]
    [TestCase("#35B4D1", ThemeColorFamily.Turquoise)]
    [TestCase("#0E1523", ThemeColorFamily.Blue)]
    [TestCase("#B58AF7", ThemeColorFamily.Purple)]
    [TestCase("#F066DB", ThemeColorFamily.Pink)]
    [TestCase("#141414", ThemeColorFamily.Neutral)]
    [TestCase("#EEEEEE", ThemeColorFamily.Neutral)]
    [TestCase("#00FF0000", ThemeColorFamily.Neutral)]
    public void ClassifiesPaletteColors(string hex, ThemeColorFamily expected)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);

        Assert.That(ThemePaletteFilter.Classify(color), Is.EqualTo(expected));
    }
}
