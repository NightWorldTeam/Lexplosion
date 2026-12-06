using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lexplosion.UI.WPF.Controls;
using Lexplosion.UI.WPF.Core.Resources.Skin;
using NUnit.Framework;

namespace Lexplosion.Tests;

[TestFixture]
[Apartment(ApartmentState.STA)]
public sealed class LocalSkinStoreTests
{
    private string _directory = null!;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_directory, true);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void DefaultSkinIsAvailableWithoutLocalFiles(bool slim)
    {
        var texture = SkinTexture.GetDefault(slim);

        Assert.That(texture.PixelWidth, Is.EqualTo(64));
        Assert.That(texture.PixelHeight, Is.EqualTo(64));
        Assert.That(texture.IsFrozen, Is.True);
        Assert.That(SkinTexture.GetDefault(slim), Is.SameAs(texture));
        var pixels = new byte[64 * 64 * 4];
        texture.CopyPixels(pixels, 64 * 4, 0);
        Assert.That(pixels[(8 * 64 + 8) * 4 + 3], Is.EqualTo(255));
        Assert.That(pixels[(8 * 64 + 40) * 4 + 3], Is.Zero);
    }

    [Test]
    public void ImportsValidSkinWithoutRetainingSourceFile()
    {
        string source = WritePng("test.png", 64, 64);
        var store = new LocalSkinStore(Path.Combine(_directory, "skins"));

        var skin = store.Import(source);
        File.Delete(source);

        Assert.That(File.Exists(skin.Path), Is.True);
        Assert.That(skin.Texture.IsFrozen, Is.True);
        Assert.That(skin.Thumbnail.IsFrozen, Is.True);
        Assert.That(store.LoadAll().Single().Name, Is.EqualTo("test"));
    }

    [Test]
    public void ImportDoesNotOverwriteExistingSkin()
    {
        string source = WritePng("test.png", 64, 64);
        var store = new LocalSkinStore(Path.Combine(_directory, "skins"));

        var first = store.Import(source);
        var second = store.Import(source);

        Assert.That(first.Path, Is.Not.EqualTo(second.Path));
        Assert.That(store.LoadAll().Count(), Is.EqualTo(2));
    }

    [TestCase(64, 32)]
    [TestCase(128, 128)]
    [TestCase(32, 64)]
    public void RejectsUnsupportedDimensions(int width, int height)
    {
        string path = WritePng("invalid.png", width, height);

        Assert.Throws<InvalidDataException>(() => SkinTexture.Load(path));
    }

    [Test]
    public void IgnoresInvalidLocalFiles()
    {
        var store = new LocalSkinStore(_directory);
        WritePng("valid.png", 64, 64);
        File.WriteAllText(Path.Combine(_directory, "broken.png"), "Not a PNG");

        Assert.That(store.LoadAll().Single().Name, Is.EqualTo("valid"));
    }

    private string WritePng(string name, int width, int height)
    {
        string path = Path.Combine(_directory, name);
        var pixels = new byte[width * height * 4];
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
        return path;
    }
}
