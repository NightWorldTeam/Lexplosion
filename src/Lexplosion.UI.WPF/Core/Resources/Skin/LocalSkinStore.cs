using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Lexplosion.UI.WPF.Controls;

namespace Lexplosion.UI.WPF.Core.Resources.Skin;

/// <summary>
/// Keeps imported textures in the launcher data directory, independently of account APIs.
/// </summary>
public sealed class LocalSkinStore(string directory)
{
    public string DirectoryPath { get; } = directory;

    public IEnumerable<LocalSkin> LoadAll()
    {
        Directory.CreateDirectory(DirectoryPath);
        foreach (string path in Directory.EnumerateFiles(DirectoryPath, "*.png").OrderBy(Path.GetFileName))
        {
            LocalSkin? skin = null;
            try
            {
                skin = new LocalSkin(path, SkinTexture.Load(path));
            }
            catch (Exception ex) when (IsFileError(ex))
            {
                // A damaged file must not prevent opening the remaining wardrobe.
            }

            if (skin != null)
                yield return skin;
        }
    }

    public LocalSkin Import(string source)
    {
        if (!string.Equals(Path.GetExtension(source), ".png", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Only PNG skin files are supported.");

        var texture = SkinTexture.Load(source);
        Directory.CreateDirectory(DirectoryPath);
        string name = Path.GetFileNameWithoutExtension(source);
        string destination = Path.Combine(DirectoryPath, name + ".png");
        if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
            return new LocalSkin(destination, texture);

        // Never overwrite an existing skin. Save the validated decoded texture,
        // rather than copying a file that may have changed after validation.
        for (int suffix = 2; ; suffix++)
        {
            if (!File.Exists(destination))
            {
                using var stream = new FileStream(destination, FileMode.CreateNew, FileAccess.Write);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(texture));
                encoder.Save(stream);
                return new LocalSkin(destination, texture);
            }

            destination = Path.Combine(DirectoryPath, name + " (" + suffix + ").png");
        }
    }

    public static bool IsFileError(Exception exception)
    {
        return exception is IOException || exception is InvalidDataException || exception is UnauthorizedAccessException ||
            exception is NotSupportedException || exception is ArgumentException ||
            exception is System.IO.FileFormatException || exception is System.Runtime.InteropServices.COMException;
    }
}

public sealed class LocalSkin(string path, BitmapSource texture, bool? builtInSlim = null)
{
    public string Path { get; } = path;
    public string Name { get; } = System.IO.Path.GetFileNameWithoutExtension(path);
    public bool? BuiltInSlim { get; } = builtInSlim;
    public BitmapSource Texture { get; } = texture;
    public ImageSource Thumbnail { get; } = SkinTexture.CreateThumbnail(texture, builtInSlim == true);
}
