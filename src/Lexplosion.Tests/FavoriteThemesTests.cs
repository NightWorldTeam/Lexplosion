using Lexplosion.Logic;
using NUnit.Framework;

namespace Lexplosion.Tests;

public sealed class FavoriteThemesTests
{
    [Test]
    public void FavoriteNamesAreCaseInsensitiveAndPersistThroughSettingsCopy()
    {
        var settings = new Settings();

        Assert.That(settings.SetFavoriteTheme("Amethyst", true), Is.True);
        Assert.That(settings.SetFavoriteTheme("amethyst", true), Is.False);
        Assert.That(settings.SetFavoriteTheme("Emerald", true), Is.True);
        Assert.That(settings.SetFavoriteTheme("", true), Is.False);

        var restored = settings.Copy();
        Assert.That(restored.IsFavoriteTheme("AMETHYST"), Is.True);
        Assert.That(restored.SetFavoriteTheme("amethyst", false), Is.True);
        Assert.That(restored.IsFavoriteTheme("Amethyst"), Is.False);
        Assert.That(restored.IsFavoriteTheme("Emerald"), Is.True);
        Assert.That(settings.IsFavoriteTheme("Amethyst"), Is.True);
    }
}
