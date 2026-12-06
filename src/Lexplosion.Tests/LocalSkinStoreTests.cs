using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Media.Media3D;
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
        Assert.That(pixels.Where((value, index) => index % 4 == 3).Any(value => value == 0), Is.True);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PreviewUsesSolidPixelGeometry(bool slim)
    {
        var preview = new SkinPreview { IsSlim = slim };
        var viewport = (Viewport3D)preview.Children[0];
        var scene = (Model3DGroup)((ModelVisual3D)viewport.Children[0]).Content;
        var body = scene.Children.OfType<Model3DGroup>().Single();

        Assert.That(viewport.Camera, Is.TypeOf<OrthographicCamera>());
        Assert.That(body.Children.Count, Is.EqualTo(6));
        foreach (GeometryModel3D model in body.Children.OfType<Model3DGroup>().SelectMany(part => part.Children).OfType<GeometryModel3D>())
        {
            Assert.That(((DiffuseMaterial)model.Material).Brush, Is.TypeOf<SolidColorBrush>());
            var mesh = (MeshGeometry3D)model.Geometry;
            Assert.That(mesh.Positions.Count % 4, Is.Zero);
            Assert.That(mesh.TriangleIndices.Count, Is.EqualTo(mesh.Positions.Count / 4 * 6));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void OverlappingClothingShellsHaveDistinctDepths(bool slim)
    {
        var pixels = Enumerable.Repeat((byte)255, 64 * 64 * 4).ToArray();
        var texture = BitmapSource.Create(64, 64, 96, 96, PixelFormats.Bgra32, null, pixels, 64 * 4);
        texture.Freeze();
        var preview = new SkinPreview { IsSlim = slim, Texture = texture };
        var viewport = (Viewport3D)preview.Children[0];
        var scene = (Model3DGroup)((ModelVisual3D)viewport.Children[0]).Content;
        var body = scene.Children.OfType<Model3DGroup>().Single();

        var depths = body.Children.OfType<Model3DGroup>().Skip(1)
            .Select(part => part.Children.OfType<GeometryModel3D>()
                .SelectMany(model => ((MeshGeometry3D)model.Geometry).Positions)
                .Max(point => point.Z)).ToArray();

        Assert.That(depths.Distinct().Count(), Is.EqualTo(5));
        Assert.That(depths.All(depth => depth > 2 && depth <= 2.25), Is.True);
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

    [Test]
    public void RenameAndDeleteModifyOnlyImportedFile()
    {
        var store = new LocalSkinStore(Path.Combine(_directory, "skins"));
        var skin = store.Import(WritePng("original.png", 64, 64));
        var renamed = store.Rename(skin, "renamed");

        Assert.That(File.Exists(skin.Path), Is.False);
        Assert.That(File.Exists(renamed.Path), Is.True);
        Assert.That(renamed.Name, Is.EqualTo("renamed"));

        store.Delete(renamed);
        Assert.That(store.LoadAll(), Is.Empty);
    }

    [Test]
    public void RenameDoesNotOverwriteAnotherSkin()
    {
        var store = new LocalSkinStore(Path.Combine(_directory, "skins"));
        var first = store.Import(WritePng("first.png", 64, 64));
        var second = store.Import(WritePng("second.png", 64, 64));

        Assert.Throws<IOException>(() => store.Rename(first, second.Name));
        Assert.That(File.Exists(first.Path), Is.True);
        Assert.That(File.Exists(second.Path), Is.True);
    }

    [Test]
    public void BuiltInSkinCannotBeDeletedOrRenamed()
    {
        var store = new LocalSkinStore(_directory);
        var skin = new LocalSkin("Steve", SkinTexture.GetDefault(false), false);

        Assert.Throws<InvalidDataException>(() => store.Delete(skin));
        Assert.Throws<InvalidDataException>(() => store.Rename(skin, "other"));
    }

    [Test]
    public void ExportPreservesTextureDimensions()
    {
        var store = new LocalSkinStore(_directory);
        var skin = new LocalSkin("Steve", SkinTexture.GetDefault(false), false);
        string destination = Path.Combine(_directory, "export.png");
        store.Export(skin, destination);

        var texture = SkinTexture.Load(destination);
        Assert.That(texture.PixelWidth, Is.EqualTo(64));
        Assert.That(texture.PixelHeight, Is.EqualTo(64));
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
