using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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
        return LoadAll(CancellationToken.None);
    }

    /// <summary>
    /// Decodes local files off the UI thread and returns only frozen textures.
    /// </summary>
    public Task<LocalSkin[]> LoadAllAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run(() => LoadAll(cancellationToken).ToArray(), cancellationToken);
    }

    private IEnumerable<LocalSkin> LoadAll(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(DirectoryPath);
        foreach (string path in Directory.EnumerateFiles(DirectoryPath, "*.png").OrderBy(Path.GetFileName))
        {
            cancellationToken.ThrowIfCancellationRequested();
            LocalSkin? skin = null;
            try
            {
                skin = new LocalSkin(path, SkinTexture.Load(path));
            }
            catch (Exception ex) when (IsFileError(ex))
            {
                // A damaged file must not prevent opening the remaining wardrobe.
            }

            cancellationToken.ThrowIfCancellationRequested();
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

    /// <summary>
    /// Renames an imported skin without overwriting another file.
    /// </summary>
    public LocalSkin Rename(LocalSkin skin, string name)
    {
        EnsureLocal(skin);
        name = name.Trim();
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name.EndsWith(".", StringComparison.Ordinal) || name == "." || name == "..")
            throw new InvalidDataException("Invalid skin name.");

        string destination = Path.Combine(DirectoryPath, name + ".png");
        if (string.Equals(skin.Path, destination, StringComparison.OrdinalIgnoreCase))
            return skin;

        File.Move(skin.Path, destination);
        return new LocalSkin(destination, skin.Texture);
    }

    public void Delete(LocalSkin skin)
    {
        EnsureLocal(skin);
        File.Delete(skin.Path);
    }

    public void Export(LocalSkin skin, string destination)
    {
        using var stream = new FileStream(destination, FileMode.Create, FileAccess.Write);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(skin.Texture));
        encoder.Save(stream);
    }

    private void EnsureLocal(LocalSkin skin)
    {
        if (skin.BuiltInSlim.HasValue ||
            !string.Equals(Path.GetDirectoryName(Path.GetFullPath(skin.Path)), Path.GetFullPath(DirectoryPath).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Path.GetExtension(skin.Path), ".png", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Only imported skins can be modified.");
    }

    public static bool IsFileError(Exception exception)
    {
        return exception is IOException || exception is InvalidDataException || exception is UnauthorizedAccessException ||
            exception is NotSupportedException || exception is ArgumentException ||
            exception is System.IO.FileFormatException || exception is System.Runtime.InteropServices.COMException;
    }
}

public sealed class LocalSkin(string path, BitmapSource texture, bool? builtInSlim = null) : INotifyPropertyChanged
{
    public string Path { get; } = path;
    public string Name { get; } = System.IO.Path.GetFileNameWithoutExtension(path);
    public bool? BuiltInSlim { get; } = builtInSlim;
    public BitmapSource Texture { get; } = texture;
    public bool CanModify => !BuiltInSlim.HasValue;

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool _isInstalled;
    public bool IsInstalled
    {
        get => _isInstalled;
        set
        {
            if (_isInstalled == value)
                return;

            _isInstalled = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsInstalled)));
        }
    }

    private sealed class ThumbnailCache
    {
        public WeakReference<BitmapSource>? Classic;
        public WeakReference<BitmapSource>? Slim;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource, ThumbnailCache> ThumbnailCaches = new();

    /// <summary>
    /// Returns an existing thumbnail without rendering. Catalog entries sharing
    /// the same immutable texture can reuse the local wardrobe's bitmap.
    /// </summary>
    public bool TryGetThumbnail(int width, int height, out BitmapSource? image)
    {
        image = null;
        if (!ThumbnailCaches.TryGetValue(Texture, out var cache))
            return false;

        var reference = BuiltInSlim == true ? cache.Slim : cache.Classic;
        return reference != null && reference.TryGetTarget(out image) &&
            image.PixelWidth == width && image.PixelHeight == height;
    }

    /// <summary>
    /// Caches only the latest physical resolution, without retaining off-screen images.
    /// </summary>
    public BitmapSource GetThumbnail(int width, int height)
    {
        if (TryGetThumbnail(width, height, out var image))
            return image!;

        image = SkinPreview.CreateThumbnail(Texture, BuiltInSlim == true, width, height);
        var cache = ThumbnailCaches.GetValue(Texture, _ => new ThumbnailCache());
        var reference = new WeakReference<BitmapSource>(image);
        if (BuiltInSlim == true)
            cache.Slim = reference;
        else
            cache.Classic = reference;

        return image;
    }
}
