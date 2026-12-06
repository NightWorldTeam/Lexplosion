using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Lexplosion.UI.WPF.Controls;

/// <summary>
/// Reads bounded Minecraft PNG textures and creates lightweight front-facing thumbnails.
/// </summary>
public static class SkinTexture
{
    private static readonly Lazy<BitmapSource> ClassicDefault = new(() => CreateDefault(false));
    private static readonly Lazy<BitmapSource> SlimDefault = new(() => CreateDefault(true));

    /// <summary>
    /// Returns a built-in offline fallback, without network requests or wardrobe files.
    /// </summary>
    public static BitmapSource GetDefault(bool slim)
    {
        return slim ? SlimDefault.Value : ClassicDefault.Value;
    }

    private static BitmapSource CreateDefault(bool slim)
    {
        string name = slim ? "alex" : "steve";
        var uri = new Uri("pack://application:,,,/Lexplosion;component/Assets/images/skins/" + name + ".png");
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.UriSource = uri;
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.EndInit();
        var texture = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        texture.Freeze();
        return texture;
    }

    public static BitmapSource Load(string path)
    {
        using var stream = File.OpenRead(path);
        return Load(stream);
    }

    public static BitmapSource Load(Stream stream)
    {
        if (stream.Length < 24 || stream.Length > 1024 * 1024)
            throw new InvalidDataException("Invalid skin file size.");

        var header = new byte[24];
        if (stream.Read(header, 0, header.Length) != header.Length ||
            header[0] != 137 || header[1] != 80 || header[2] != 78 || header[3] != 71 ||
            header[4] != 13 || header[5] != 10 || header[6] != 26 || header[7] != 10 ||
            ReadInt(header, 8) != 13 || ReadInt(header, 12) != 0x49484452 ||
            ReadInt(header, 16) != 64 || ReadInt(header, 20) != 64)
            throw new InvalidDataException("A 64 x 64 PNG skin is required.");

        stream.Position = 0;
        var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var bitmap = new FormatConvertedBitmap(decoder.Frames[0], PixelFormats.Bgra32, null, 0);
        bitmap.Freeze();
        return bitmap;
    }

    private static int ReadInt(byte[] bytes, int offset)
    {
        return (bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3];
    }

    public static BitmapSource Crop(BitmapSource texture, int x, int y, int width, int height)
    {
        var crop = new CroppedBitmap(texture, new Int32Rect(x, y, width, height));
        crop.Freeze();
        return crop;
    }

    public static ImageSource CreateThumbnail(BitmapSource texture, bool slim = false)
    {
        int arm = slim ? 3 : 4;
        var drawing = new DrawingGroup();
        using (var context = drawing.Open())
        {
            Draw(context, texture, 8, 8, 8, 8, 4, 0);
            Draw(context, texture, 20, 20, 8, 12, 4, 8);
            Draw(context, texture, 44, 20, arm, 12, 4 - arm, 8);
            Draw(context, texture, 36, 52, arm, 12, 12, 8);
            Draw(context, texture, 4, 20, 4, 12, 4, 20);
            Draw(context, texture, 20, 52, 4, 12, 8, 20);
            Draw(context, texture, 40, 8, 8, 8, 4, 0);
            Draw(context, texture, 20, 36, 8, 12, 4, 8);
            Draw(context, texture, 44, 36, arm, 12, 4 - arm, 8);
            Draw(context, texture, 52, 52, arm, 12, 12, 8);
            Draw(context, texture, 4, 36, 4, 12, 4, 20);
            Draw(context, texture, 4, 52, 4, 12, 8, 20);
        }

        drawing.Freeze();
        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }

    private static void Draw(DrawingContext context, BitmapSource texture, int x, int y, int width, int height, int left, int top)
    {
        context.DrawImage(Crop(texture, x, y, width, height), new Rect(left, top, width, height));
    }
}
