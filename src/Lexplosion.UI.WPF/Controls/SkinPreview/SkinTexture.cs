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
    private const int HeaderSize = 24;
    private const int MaxFileSize = 1024 * 1024;
    private const int SkinSize = 64;
    private const int IhdrSize = 13;
    private const int IhdrType = 0x49484452;
    private static readonly byte[] PngSignature = { 137, 80, 78, 71, 13, 10, 26, 10 };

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
        var uri = new Uri($"pack://application:,,,/Lexplosion;component/Assets/images/skins/{name}.png");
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
        if (stream.Length < HeaderSize || stream.Length > MaxFileSize)
            throw new InvalidDataException("Invalid skin file size.");

        var header = new byte[HeaderSize];
        if (!TryReadBytes(stream, header) || !IsSkinHeader(header))
            throw new InvalidDataException("A 64 x 64 PNG skin is required.");

        // WIC expects complete reads. Materialize the bounded PNG before
        // passing it to the decoder, including for streams with partial reads.
        stream.Position = 0;
        var bytes = new byte[(int)stream.Length];
        if (!TryReadBytes(stream, bytes))
            throw new InvalidDataException("Incomplete skin file.");

        using var imageStream = new MemoryStream(bytes, false);
        var decoder = new PngBitmapDecoder(imageStream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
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

    /// <summary>
    /// Fills the supplied buffer even when the stream returns partial reads.
    /// </summary>
    private static bool TryReadBytes(Stream stream, byte[] buffer)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int count = stream.Read(buffer, offset, buffer.Length - offset);
            if (count == 0)
                return false;

            offset += count;
        }

        return true;
    }

    /// <summary>
    /// Validates the PNG signature, first chunk and dimensions before decoding.
    /// </summary>
    private static bool IsSkinHeader(byte[] header)
    {
        for (int i = 0; i < PngSignature.Length; i++)
        {
            if (header[i] != PngSignature[i])
                return false;
        }

        int chunkSize = ReadInt(header, 8);
        int chunkType = ReadInt(header, 12);
        bool isImageHeader = chunkSize == IhdrSize && chunkType == IhdrType;
        if (!isImageHeader)
            return false;

        int width = ReadInt(header, 16);
        int height = ReadInt(header, 20);
        return width == SkinSize && height == SkinSize;
    }

    /// <summary>
    /// Reads a big-endian integer from the PNG header.
    /// </summary>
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
