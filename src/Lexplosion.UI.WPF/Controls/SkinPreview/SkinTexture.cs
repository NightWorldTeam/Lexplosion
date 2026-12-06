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
        var pixels = new byte[64 * 64 * 4];
        var skin = Color.FromRgb(183, 137, 103);
        var hair = slim ? Color.FromRgb(163, 87, 39) : Color.FromRgb(67, 43, 31);
        var shirt = slim ? Color.FromRgb(101, 147, 75) : Color.FromRgb(35, 154, 159);
        var trousers = slim ? Color.FromRgb(101, 74, 54) : Color.FromRgb(65, 62, 132);
        var shoes = Color.FromRgb(61, 62, 65);

        void Fill(int x, int y, int width, int height, Color color)
        {
            for (int row = y; row < y + height; row++)
            {
                for (int column = x; column < x + width; column++)
                {
                    int index = (row * 64 + column) * 4;
                    int shade = (row * 7 + column * 11) % 13 - 6;
                    pixels[index] = (byte)Math.Max(0, Math.Min(255, color.B + shade));
                    pixels[index + 1] = (byte)Math.Max(0, Math.Min(255, color.G + shade));
                    pixels[index + 2] = (byte)Math.Max(0, Math.Min(255, color.R + shade));
                    pixels[index + 3] = 255;
                }
            }
        }

        void Part(int u, int v, int w, int h, int d, Color color)
        {
            Fill(u + d, v, w * 2, d, color);
            Fill(u, v + d, w * 2 + d * 2, h, color);
        }

        Part(0, 0, 8, 8, 8, skin);
        Fill(8, 0, 8, 8, hair);
        Fill(0, 8, 32, 2, hair);
        Fill(24, 10, 8, 6, hair);
        Fill(0, 10, 8, 4, hair);
        Fill(16, 10, 8, 4, hair);
        Fill(9, 12, 2, 1, Colors.White);
        Fill(13, 12, 2, 1, Colors.White);
        Fill(10, 12, 1, 1, slim ? Colors.Green : Colors.DarkSlateBlue);
        Fill(13, 12, 1, 1, slim ? Colors.Green : Colors.DarkSlateBlue);
        Fill(11, 14, 2, 1, Color.FromRgb(125, 79, 59));
        Part(16, 16, 8, 12, 4, shirt);

        int arm = slim ? 3 : 4;
        foreach (var origin in new[] { new Int32Rect(40, 16, 0, 0), new Int32Rect(32, 48, 0, 0) })
        {
            Part(origin.X, origin.Y, arm, 12, 4, skin);
            Fill(origin.X + 4, origin.Y, arm * 2, 4, shirt);
            Fill(origin.X, origin.Y + 4, arm * 2 + 8, 4, shirt);
        }

        foreach (var origin in new[] { new Int32Rect(0, 16, 0, 0), new Int32Rect(16, 48, 0, 0) })
        {
            Part(origin.X, origin.Y, 4, 12, 4, trousers);
            Fill(origin.X, origin.Y + 14, 16, 2, shoes);
            Fill(origin.X + 8, origin.Y, 4, 4, shoes);
        }

        var bitmap = BitmapSource.Create(64, 64, 96, 96, PixelFormats.Bgra32, null, pixels, 64 * 4);
        bitmap.Freeze();
        return bitmap;
    }

    public static BitmapSource Load(string path)
    {
        using var stream = File.OpenRead(path);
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

    public static ImageSource CreateThumbnail(BitmapSource texture)
    {
        var drawing = new DrawingGroup();
        using (var context = drawing.Open())
        {
            Draw(context, texture, 8, 8, 8, 8, 4, 0);
            Draw(context, texture, 20, 20, 8, 12, 4, 8);
            Draw(context, texture, 44, 20, 4, 12, 0, 8);
            Draw(context, texture, 36, 52, 4, 12, 12, 8);
            Draw(context, texture, 4, 20, 4, 12, 4, 20);
            Draw(context, texture, 20, 52, 4, 12, 8, 20);
            Draw(context, texture, 40, 8, 8, 8, 4, 0);
            Draw(context, texture, 20, 36, 8, 12, 4, 8);
            Draw(context, texture, 44, 36, 4, 12, 0, 8);
            Draw(context, texture, 52, 52, 4, 12, 12, 8);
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
