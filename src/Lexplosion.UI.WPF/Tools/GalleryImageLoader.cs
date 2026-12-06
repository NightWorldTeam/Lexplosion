using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace Lexplosion.UI.WPF.Core.Tools
{
    /// <summary>
    /// Loads gallery images without touching the UI thread. Only small decoded
    /// thumbnails are cached, for as long as their source object is alive.
    /// </summary>
    public static class GalleryImageLoader
    {
        private static readonly HttpClient _httpClient = new(new HttpClientHandler { UseCookies = false })
        {
            Timeout = TimeSpan.FromSeconds(30),
            MaxResponseContentBufferSize = 32 * 1024 * 1024
        };
        private const int MaximumPreviewWidth = 1920;
        private const int MaximumPreviewHeight = 1080;
        private static readonly SemaphoreSlim _thumbnailSlots = new(2, 2);
        private static readonly SemaphoreSlim _previewSlot = new(1, 1);
        private static readonly ConditionalWeakTable<object, Dictionary<int, BitmapSource>> _thumbnails = new();

        public static bool IsSupportedUrl(string url)
        {
            return Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) &&
                string.IsNullOrEmpty(uri.UserInfo);
        }

        /// <summary>
        /// A zero decode width requests a preview bounded to Full HD without upscaling.
        /// Other widths decode directly to the requested thumbnail size.
        /// Preview requests do not wait behind queued thumbnail requests.
        /// </summary>
        public static async Task<BitmapSource> LoadAsync(object source, int decodeWidth, CancellationToken cancellationToken)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));

            if (decodeWidth < 0)
                throw new ArgumentOutOfRangeException(nameof(decodeWidth));

            cancellationToken.ThrowIfCancellationRequested();
            var cache = decodeWidth > 0 && decodeWidth <= 256
                ? _thumbnails.GetValue(source, _ => new Dictionary<int, BitmapSource>())
                : null;

            if (TryGetCached(cache, decodeWidth, out var cached))
                return cached;

            var slots = decodeWidth > 0 ? _thumbnailSlots : _previewSlot;
            await slots.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (TryGetCached(cache, decodeWidth, out cached))
                    return cached;

                byte[] bytes;
                if (source is byte[] data)
                {
                    bytes = data;
                }
                else if (source is string url && IsSupportedUrl(url))
                {
                    using (var response = await _httpClient.GetAsync(url, cancellationToken).ConfigureAwait(false))
                    {
                        response.EnsureSuccessStatusCode();
                        bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    }
                }
                else
                {
                    throw new ArgumentException("Unsupported gallery image source.", nameof(source));
                }

                cancellationToken.ThrowIfCancellationRequested();
                var image = await Task.Run(() => Decode(bytes, decodeWidth), cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();

                if (cache == null)
                    return image;

                lock (cache)
                {
                    if (!cache.TryGetValue(decodeWidth, out cached))
                    {
                        cache.Add(decodeWidth, image);
                        cached = image;
                    }

                    return cached;
                }
            }
            finally
            {
                slots.Release();
            }
        }

        private static bool TryGetCached(Dictionary<int, BitmapSource> cache, int width, out BitmapSource image)
        {
            image = null;
            if (cache == null)
                return false;

            lock (cache)
            {
                return cache.TryGetValue(width, out image);
            }
        }

        private static BitmapSource Decode(byte[] bytes, int width)
        {
            using (var stream = new MemoryStream(bytes, false))
            {
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                var frame = decoder.Frames[0];
                int originalWidth = frame.PixelWidth;
                int originalHeight = frame.PixelHeight;
                double scale = width > 0
                    ? Math.Min(1, (double)width / originalWidth)
                    : Math.Min(1, Math.Min((double)MaximumPreviewWidth / originalWidth, (double)MaximumPreviewHeight / originalHeight));
                stream.Position = 0;

                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                if (scale < 1)
                    image.DecodePixelWidth = Math.Max(1, (int)Math.Floor(originalWidth * scale));

                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                return image;
            }
        }
    }
}
