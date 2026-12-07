using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Media.Media3D;
using System.Windows.Media.Imaging;
using Lexplosion.UI.WPF.Controls;
using Lexplosion.UI.WPF.Core.Resources.Skin;
using Lexplosion.UI.WPF.Mvvm.ViewModels.Modal;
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
        Assert.That(body.Children.Count, Is.EqualTo(7));
        Assert.That(((Model3DGroup)body.Children[6]).Children, Is.Empty);
        foreach (GeometryModel3D model in body.Children.OfType<Model3DGroup>().SelectMany(part => part.Children).OfType<GeometryModel3D>())
        {
            Assert.That(((DiffuseMaterial)model.Material).Brush, Is.TypeOf<SolidColorBrush>());
            var mesh = (MeshGeometry3D)model.Geometry;
            Assert.That(mesh.Positions.Count % 4, Is.Zero);
            Assert.That(mesh.Normals.Count, Is.EqualTo(mesh.Positions.Count));
            Assert.That(mesh.TriangleIndices.Count, Is.EqualTo(mesh.Positions.Count / 4 * 6));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ChangingModelTypePreservesTextureAndChangesArmWidth(bool explicitTexture)
    {
        var preview = new SkinPreview();
        if (explicitTexture)
            preview.Texture = SkinTexture.GetDefault(false);

        preview.SetOuterLayerVisible(false);
        var viewport = (Viewport3D)preview.Children[0];
        var scene = (Model3DGroup)((ModelVisual3D)viewport.Children[0]).Content;
        var body = scene.Children.OfType<Model3DGroup>().Single();
        var texture = preview.Texture;

        var classicArm = (Model3DGroup)body.Children[2];
        var classicHead = (Model3DGroup)body.Children[0];
        var colors = classicHead.Children.OfType<GeometryModel3D>()
            .Select(model => ((SolidColorBrush)((DiffuseMaterial)model.Material).Brush).Color).ToArray();
        Assert.That(classicArm.Bounds.SizeX, Is.EqualTo(4).Within(0.0001));

        preview.IsSlim = true;

        var slimArm = (Model3DGroup)body.Children[2];
        var slimHead = (Model3DGroup)body.Children[0];
        Assert.That(preview.Texture, Is.SameAs(texture));
        Assert.That(slimArm.Bounds.SizeX, Is.EqualTo(3).Within(0.0001));
        Assert.That(slimHead.Children.OfType<GeometryModel3D>()
            .Select(model => ((SolidColorBrush)((DiffuseMaterial)model.Material).Brush).Color), Is.EquivalentTo(colors));
    }

    [Test]
    public void HeadFacesUseOutwardNormalsAndCorrectTextureRegions()
    {
        // Distinct opaque colors in the six UV rectangles of a head.
        var pixels = new byte[64 * 64 * 4];
        var faces = new[]
        {
            (X: 8, Y: 8, Color: Colors.Red, Normal: new Vector3D(0, 0, 1)),
            (X: 24, Y: 8, Color: Colors.Blue, Normal: new Vector3D(0, 0, -1)),
            (X: 0, Y: 8, Color: Colors.Green, Normal: new Vector3D(-1, 0, 0)),
            (X: 16, Y: 8, Color: Colors.Yellow, Normal: new Vector3D(1, 0, 0)),
            (X: 8, Y: 0, Color: Colors.Magenta, Normal: new Vector3D(0, 1, 0)),
            (X: 16, Y: 0, Color: Colors.Cyan, Normal: new Vector3D(0, -1, 0))
        };

        foreach (var face in faces)
        {
            for (int y = face.Y; y < face.Y + 8; y++)
            {
                for (int x = face.X; x < face.X + 8; x++)
                {
                    int index = (y * 64 + x) * 4;
                    pixels[index] = face.Color.B;
                    pixels[index + 1] = face.Color.G;
                    pixels[index + 2] = face.Color.R;
                    pixels[index + 3] = 255;
                }
            }
        }

        var texture = BitmapSource.Create(64, 64, 96, 96, PixelFormats.Bgra32, null, pixels, 64 * 4);
        var preview = new SkinPreview { Texture = texture };
        preview.SetOuterLayerVisible(false);
        var viewport = (Viewport3D)preview.Children[0];
        var scene = (Model3DGroup)((ModelVisual3D)viewport.Children[0]).Content;
        var body = scene.Children.OfType<Model3DGroup>().Single();
        var head = (Model3DGroup)body.Children[0];

        foreach (var face in faces)
        {
            var model = head.Children.OfType<GeometryModel3D>().Single(item =>
                ((SolidColorBrush)((DiffuseMaterial)item.Material).Brush).Color == face.Color);
            var mesh = (MeshGeometry3D)model.Geometry;
            Assert.That(mesh.Normals.All(normal => normal == face.Normal), Is.True);
            Assert.That(mesh.Positions.Count, Is.EqualTo(8 * 8 * 4));
            Assert.That(model.BackMaterial, Is.Null);
        }
    }

    [Test]
    public void CapeGeometryUsesOnlyOpaqueAtlasPixels()
    {
        var pixels = new byte[64 * 32 * 4];
        int index = (1 * 64 + 1) * 4;
        pixels[index + 2] = 255;
        pixels[index + 3] = 255;
        var texture = BitmapSource.Create(64, 32, 96, 96, PixelFormats.Bgra32, null, pixels, 64 * 4);
        texture.Freeze();

        var preview = new SkinPreview { CapeTexture = texture };
        var viewport = (Viewport3D)preview.Children[0];
        var scene = (Model3DGroup)((ModelVisual3D)viewport.Children[0]).Content;
        var body = scene.Children.OfType<Model3DGroup>().Single();
        var cape = (Model3DGroup)body.Children[6];

        var model = (GeometryModel3D)cape.Children.Single();
        Assert.That(((SolidColorBrush)((DiffuseMaterial)model.Material).Brush).Color, Is.EqualTo(Colors.Red));
        Assert.That(((MeshGeometry3D)model.Geometry).Positions.Count, Is.EqualTo(4));
        Assert.That(((MeshGeometry3D)model.Geometry).TriangleIndices.Count, Is.EqualTo(6));

        preview.CapeTexture = null;
        Assert.That(cape.Children, Is.Empty);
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

        var parts = body.Children.OfType<Model3DGroup>().ToArray();
        Assert.That(parts.Length, Is.EqualTo(7));
        Assert.That(parts[6].Children, Is.Empty);

        var depths = parts.Skip(1).Take(5)
            .Select(part => part.Children.OfType<GeometryModel3D>()
                .SelectMany(model => ((MeshGeometry3D)model.Geometry).Positions)
                .Max(point => point.Z)).ToArray();

        Assert.That(depths.Distinct().Count(), Is.EqualTo(5));
        Assert.That(depths.All(depth => depth > 2 && depth <= 2.25), Is.True);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ThumbnailContainsRenderedModelAtCardResolution(bool slim)
    {
        var skin = new LocalSkin(slim ? "Alex" : "Steve", SkinTexture.GetDefault(slim), slim);
        var thumbnail = skin.GetThumbnail(256, 384);

        Assert.That(thumbnail.PixelWidth, Is.EqualTo(256));
        Assert.That(thumbnail.PixelHeight, Is.EqualTo(384));
        Assert.That(thumbnail.IsFrozen, Is.True);
        Assert.That(skin.GetThumbnail(256, 384), Is.SameAs(thumbnail));

        int stride = thumbnail.PixelWidth * 4;
        var pixels = new byte[stride * thumbnail.PixelHeight];
        thumbnail.CopyPixels(pixels, stride, 0);
        int opaquePixels = pixels.Where((value, index) => index % 4 == 3 && value == 255).Count();

        Assert.That(opaquePixels, Is.GreaterThan(1000));
        Assert.That(pixels[3], Is.Zero);
    }

    [TestCase(160, 240, 1, 1, 160, 240)]
    [TestCase(200, 240, 1.25, 1.25, 200, 300)]
    [TestCase(320, 420, 2, 2, 560, 840)]
    [TestCase(360, 480, 2.5, 2.5, 800, 1200)]
    public void ThumbnailFitsPhysicalViewport(double width, double height, double scaleX, double scaleY, int expectedWidth, int expectedHeight)
    {
        var size = SkinThumbnail.CalculatePixelSize(width, height, scaleX, scaleY);

        Assert.That(size.Width, Is.EqualTo(expectedWidth));
        Assert.That(size.Height, Is.EqualTo(expectedHeight));
    }

    [Test]
    public void ThumbnailCacheChangesWhenDeviceResolutionChanges()
    {
        var skin = new LocalSkin("Steve", SkinTexture.GetDefault(false), false);
        var small = skin.GetThumbnail(128, 192);
        var large = skin.GetThumbnail(560, 840);

        Assert.That(large, Is.Not.SameAs(small));
        Assert.That(large.PixelWidth, Is.EqualTo(560));
        Assert.That(large.PixelHeight, Is.EqualTo(840));
        Assert.That(skin.GetThumbnail(560, 840), Is.SameAs(large));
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
        Assert.That(skin.GetThumbnail(128, 192).IsFrozen, Is.True);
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

    [Test]
    public async Task BackgroundLoadReturnsFrozenTexturesAndSkipsInvalidFiles()
    {
        var store = new LocalSkinStore(_directory);
        WritePng("valid.png", 64, 64);
        File.WriteAllText(Path.Combine(_directory, "broken.png"), "Not a PNG");

        var skins = await store.LoadAllAsync();

        Assert.That(skins.Length, Is.EqualTo(1));
        Assert.That(skins[0].Name, Is.EqualTo("valid"));
        Assert.That(skins[0].Texture.IsFrozen, Is.True);
        Assert.That(skins[0].Texture.PixelWidth, Is.EqualTo(64));
    }

    [Test]
    public void BackgroundTextureSupportsCroppingAndPreviewOnStaThread()
    {
        var store = new LocalSkinStore(_directory);
        WritePng("valid.png", 64, 64);

        // Keep the consumer on the fixture's STA thread; decoding uses
        // the thread pool and must not retain dispatcher-owned sources.
        var skin = store.LoadAllAsync().GetAwaiter().GetResult().Single();
        var crop = SkinTexture.Crop(skin.Texture, 8, 8, 8, 8);

        Assert.That(crop.IsFrozen, Is.True);
        Assert.That(crop.PixelWidth, Is.EqualTo(8));
        Assert.That(crop.PixelHeight, Is.EqualTo(8));
        var pixels = new byte[8 * 8 * 4];
        crop.CopyPixels(pixels, 8 * 4, 0);
        Assert.That(pixels, Is.All.EqualTo(0));

        var preview = new SkinPreview { Texture = skin.Texture };
        Assert.That(preview.Texture, Is.SameAs(skin.Texture));
        Assert.That(skin.GetThumbnail(128, 192).IsFrozen, Is.True);
    }

    [Test]
    public void BackgroundLoadHonorsCancellation()
    {
        var store = new LocalSkinStore(_directory);
        var token = new CancellationToken(true);

        Assert.CatchAsync<OperationCanceledException>(async () => await store.LoadAllAsync(token));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void TextureComparisonUsesExactPixels(bool different)
    {
        var pixels = new byte[64 * 64 * 4];
        var first = BitmapSource.Create(64, 64, 96, 96, PixelFormats.Bgra32, null, pixels, 64 * 4);
        first.Freeze();

        if (different)
            pixels[123] = 255;

        var second = BitmapSource.Create(64, 64, 96, 96, PixelFormats.Bgra32, null, pixels, 64 * 4);
        second.Freeze();

        Assert.That(SkinManagerViewModel.TexturesEqual(first, second), Is.EqualTo(!different));
        Assert.That(SkinManagerViewModel.TexturesEqual(second, first), Is.EqualTo(!different));
    }

    [Test]
    public void TextureComparisonDoesNotCacheMutablePixels()
    {
        var pixels = new byte[64 * 64 * 4];
        var original = BitmapSource.Create(64, 64, 96, 96, PixelFormats.Bgra32, null, pixels, 64 * 4);
        original.Freeze();
        var mutable = new WriteableBitmap(original);

        Assert.That(SkinManagerViewModel.TexturesEqual(original, mutable), Is.True);
        mutable.WritePixels(new System.Windows.Int32Rect(0, 0, 1, 1), new byte[] { 0, 0, 255, 255 }, 4, 0);
        Assert.That(SkinManagerViewModel.TexturesEqual(original, mutable), Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ImportedModelSurvivesReloadAndRename(bool slim)
    {
        var store = new LocalSkinStore(Path.Combine(_directory, "skins"));
        var skin = store.Import(WritePng("original.png", 64, 64));

        skin = store.SaveModel(skin, slim);
        var reloaded = store.LoadAll().Single();

        Assert.That(reloaded.PreferredSlim, Is.EqualTo(slim));
        Assert.That(reloaded.IsSlim, Is.EqualTo(slim));
        Assert.That(reloaded.CanModify, Is.True);

        var renamed = store.Rename(reloaded, "renamed");
        Assert.That(store.LoadAll().Single().PreferredSlim, Is.EqualTo(slim));
        Assert.That(File.Exists(skin.Path + ".model"), Is.False);

        store.Delete(renamed);
        Assert.That(File.Exists(renamed.Path + ".model"), Is.False);
        Assert.That(store.LoadAll(), Is.Empty);
    }

    [Test]
    public void InvalidModelMetadataDoesNotHideSkin()
    {
        var store = new LocalSkinStore(_directory);
        string path = WritePng("valid.png", 64, 64);
        File.WriteAllText(path + ".model", "unknown");

        Assert.That(store.LoadAll().Single().PreferredSlim, Is.Null);
    }

    [TestCase(0, "Zebra", "Alpha")]
    [TestCase(1, "Alpha", "Zebra")]
    [TestCase(2, "Zebra", "Alpha")]
    public void WardrobeSortKeepsBuiltInSkinsAheadOfImports(int index, string first, string second)
    {
        var texture = SkinTexture.GetDefault(false);
        var skins = new System.Collections.ObjectModel.ObservableCollection<LocalSkin>
        {
            new LocalSkin("Steve", texture, false),
            new LocalSkin("Zebra.png", texture),
            new LocalSkin("Alpha.png", texture)
        };
        var view = new System.Windows.Data.ListCollectionView(skins);

        SkinManagerViewModel.ApplyWardrobeSort(view, index);

        Assert.That(view.Cast<LocalSkin>().Select(skin => skin.Name), Is.EqualTo(new[] { "Steve", first, second }));
    }

    [TestCase(0)]
    [TestCase(7)]
    [TestCase(11)]
    [TestCase(12)]
    [TestCase(19)]
    [TestCase(23)]
    public void RejectsInvalidPngHeader(int offset)
    {
        string path = WritePng("invalid.png", 64, 64);
        var bytes = File.ReadAllBytes(path);
        bytes[offset] ^= 1;
        using var stream = new MemoryStream(bytes);

        Assert.Throws<InvalidDataException>(() => SkinTexture.Load(stream));
    }

    [Test]
    public void ReadsPngHeaderFromPartialReads()
    {
        string path = WritePng("partial.png", 64, 64);
        using var stream = new PartialReadStream(File.ReadAllBytes(path));

        var texture = SkinTexture.Load(stream);

        Assert.That(texture.PixelWidth, Is.EqualTo(64));
        Assert.That(texture.IsFrozen, Is.True);
    }

    private sealed class PartialReadStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            return base.Read(buffer, offset, Math.Min(count, 8));
        }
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
