using Lexplosion.Logic;
using NUnit.Framework;

namespace Lexplosion.Tests
{
    [TestFixture]
    public sealed class FavoriteInstancesTests
    {
        [Test]
        public void FavoritesUseLocalIdsAndKeepMostRecentlyAddedFirst()
        {
            var settings = new Settings();

            Assert.That(settings.SetFavoriteInstance("first", true), Is.True);
            Assert.That(settings.SetFavoriteInstance("second", true), Is.True);
            Assert.That(settings.SetFavoriteInstance("first", true), Is.False);
            Assert.That(settings.FavoriteInstanceIds, Is.EqualTo(new[] { "second", "first" }));

            Assert.That(settings.SetFavoriteInstance("first", false), Is.True);
            Assert.That(settings.IsFavoriteInstance("first"), Is.False);
            Assert.That(settings.IsFavoriteInstance("second"), Is.True);
            Assert.That(settings.SetFavoriteInstance("", true), Is.False);
        }

        [Test]
        public void FavoritesSurviveSettingsCopy()
        {
            var settings = new Settings();
            settings.SetFavoriteInstance("instance", true);

            Assert.That(settings.Copy().IsFavoriteInstance("instance"), Is.True);
        }
    }
}
