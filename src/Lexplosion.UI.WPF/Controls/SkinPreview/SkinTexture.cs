using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Lexplosion.UI.WPF.Controls;

/// <summary>
/// Reads bounded Minecraft PNG textures and supplies frozen bitmap regions.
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
        return CreateIndependentTexture(bitmap);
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
        return CreateIndependentTexture(decoder.Frames[0]);
    }

    /// <summary>
    /// Materializes pixels before crossing thread boundaries. Freezing a
    /// converted decoder frame alone can retain thread-affine WIC sources.
    /// </summary>
    private static BitmapSource CreateIndependentTexture(BitmapSource source)
    {
        var converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int stride = converted.PixelWidth * 4;
        var pixels = new byte[stride * converted.PixelHeight];
        converted.CopyPixels(pixels, stride, 0);

        var texture = BitmapSource.Create(converted.PixelWidth, converted.PixelHeight, converted.DpiX, converted.DpiY, PixelFormats.Bgra32, null, pixels, stride);
        texture.Freeze();
        return texture;
    }

    private static int ReadInt(byte[] bytes, int offset)
    {
        return (bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3];
    }

    public static BitmapSource Crop(BitmapSource texture, int x, int y, int width, int height)
    {
        // Copy the region directly instead of freezing a wrapper around a
        // bitmap that may have been created on a different dispatcher.
        int stride = (width * texture.Format.BitsPerPixel + 7) / 8;
        var pixels = new byte[stride * height];
        texture.CopyPixels(new Int32Rect(x, y, width, height), pixels, stride, 0);

        var crop = BitmapSource.Create(width, height, texture.DpiX, texture.DpiY, texture.Format, texture.Palette, pixels, stride);
        crop.Freeze();
        return crop;
    }
}
