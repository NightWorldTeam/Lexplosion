using Lexplosion.Logic;
using NUnit.Framework;

namespace Lexplosion.Tests;

public sealed class FavoriteThemesTests
{
    [Test]
    public void AuthorshipPersistsByManagedFilenameAndIsIndependentOfFavorites()
    {
        var settings = new Settings();

        Assert.That(settings.IsAuthoredTheme("imported.lexTheme"), Is.False);
        Assert.That(settings.SetAuthoredTheme("created.lexTheme", true), Is.True);
        Assert.That(settings.SetAuthoredTheme("CREATED.lexTheme", true), Is.False);
        settings.SetFavoriteTheme("Imported", true);

        var restored = settings.Copy();
        Assert.That(restored.IsAuthoredTheme("CREATED.lexTheme"), Is.True);
        Assert.That(restored.IsAuthoredTheme("imported.lexTheme"), Is.False);
        Assert.That(restored.SetAuthoredTheme("created.lexTheme", false), Is.True);
        Assert.That(restored.IsAuthoredTheme("created.lexTheme"), Is.False);
        Assert.That(settings.IsAuthoredTheme("created.lexTheme"), Is.True);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void AuthorshipSurvivesSettingsMerge(bool priority)
    {
        var source = new Settings();
        source.SetAuthoredTheme("created.lexTheme", true);
        var target = new Settings();

        target.Merge(source, priority);

        Assert.That(target.IsAuthoredTheme("created.lexTheme"), Is.True);
    }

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
