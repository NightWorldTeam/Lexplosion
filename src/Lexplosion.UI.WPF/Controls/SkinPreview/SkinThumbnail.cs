using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Lexplosion.UI.WPF.Core.Resources.Skin;

namespace Lexplosion.UI.WPF.Controls;

/// <summary>
/// Draws a static skin thumbnail at its actual device resolution, including
/// the launcher layout scale and monitor DPI. Only realized cards schedule work.
/// </summary>
public sealed class SkinThumbnail : FrameworkElement
{
    public static readonly DependencyProperty SkinProperty = DependencyProperty.Register(
        nameof(Skin), typeof(LocalSkin), typeof(SkinThumbnail), new PropertyMetadata(null, OnSkinChanged));

    private readonly DispatcherTimer _resizeTimer;
    private BitmapSource? _image;
    private (int Width, int Height) _pendingSize;
    private Rect _imageRect;

    public LocalSkin? Skin
    {
        get => (LocalSkin?)GetValue(SkinProperty);
        set => SetValue(SkinProperty, value);
    }

    public SkinThumbnail()
    {
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        _resizeTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(120)
        };
        _resizeTimer.Tick += OnResizeSettled;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        IsVisibleChanged += OnVisibilityChanged;
    }

    /// <summary>
    /// Fits the original 2:3 thumbnail aspect ratio in physical pixels.
    /// </summary>
    public static (int Width, int Height) CalculatePixelSize(double width, double height, double scaleX, double scaleY)
    {
        double physicalWidth = Math.Min(width * scaleX, height * scaleY * 2 / 3);
        if (physicalWidth < 1 || double.IsNaN(physicalWidth) || double.IsInfinity(physicalWidth))
            return (0, 0);

        int pixelWidth = (int)Math.Round(physicalWidth);
        return (pixelWidth, (int)Math.Round(physicalWidth * 1.5));
    }

    private static void OnSkinChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var thumbnail = (SkinThumbnail)sender;
        // The temporary catalog shares immutable textures with the local list.
        // Preserve an already rendered image only when both model and texture match.
        if (args.OldValue is LocalSkin previous && args.NewValue is LocalSkin next &&
            ReferenceEquals(previous.Texture, next.Texture) && (previous.BuiltInSlim == true) == (next.BuiltInSlim == true))
        {
            thumbnail.UpdateResolution();
            return;
        }

        thumbnail.ClearImage();
        thumbnail.UpdateResolution();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        LayoutUpdated += OnLayoutUpdated;
        UpdateResolution();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        LayoutUpdated -= OnLayoutUpdated;
        ClearImage();
    }

    private void OnVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible)
            UpdateResolution();
        else
        {
            // Keep the bitmap only for the realized container. Recycling and
            // unloading still release it; hidden tabs perform no render work.
            _resizeTimer.Stop();
            _pendingSize = default;
        }
    }

    private void OnLayoutUpdated(object? sender, EventArgs e)
    {
        UpdateResolution();
    }

    private void ClearImage()
    {
        _resizeTimer.Stop();
        _pendingSize = default;
        _image = null;
        InvalidateVisual();
    }

    private void UpdateResolution()
    {
        if (!IsLoaded || !IsVisible || Skin == null || ActualWidth <= 0 || ActualHeight <= 0)
            return;

        var source = PresentationSource.FromVisual(this);
        if (source?.RootVisual is not Visual root || source.CompositionTarget == null)
            return;

        // LayoutTransform is not included in GetDpi alone. Transform the actual
        // local axes into device space to account for both kinds of scaling.
        var transform = TransformToAncestor(root);
        var device = source.CompositionTarget.TransformToDevice;
        Point origin = device.Transform(transform.Transform(new Point()));
        Point right = device.Transform(transform.Transform(new Point(1, 0)));
        Point bottom = device.Transform(transform.Transform(new Point(0, 1)));
        double scaleX = (right - origin).Length;
        double scaleY = (bottom - origin).Length;
        if (scaleX <= 0 || scaleY <= 0)
            return;

        var size = CalculatePixelSize(ActualWidth, ActualHeight, scaleX, scaleY);
        if (size.Width == 0 || size.Height == 0)
            return;

        // Align the image origin to a device pixel rather than a fractional DIP.
        double width = size.Width / scaleX;
        double height = size.Height / scaleY;
        double x = (ActualWidth - width) / 2;
        double y = (ActualHeight - height) / 2;
        x += (Math.Round(origin.X + x * scaleX) - origin.X - x * scaleX) / scaleX;
        y += (Math.Round(origin.Y + y * scaleY) - origin.Y - y * scaleY) / scaleY;
        var rect = new Rect(x, y, width, height);
        if (_imageRect != rect)
        {
            _imageRect = rect;
            InvalidateVisual();
        }

        // 2048 pixels per dimension is well above the normal three-column 4K
        // card size, but bounds allocation on exceptionally large displays.
        if (size.Height > 2048)
            size = (Math.Max(1, (int)Math.Round(size.Width * 2048d / size.Height)), 2048);

        if (_pendingSize == size)
            return;

        _pendingSize = size;
        _resizeTimer.Stop();
        if (_image?.PixelWidth == size.Width && _image.PixelHeight == size.Height)
            return;

        if (Skin.TryGetThumbnail(size.Width, size.Height, out var cached))
        {
            _image = cached;
            InvalidateVisual();
            return;
        }

        _resizeTimer.Start();
    }

    private void OnResizeSettled(object? sender, EventArgs e)
    {
        _resizeTimer.Stop();
        if (!IsLoaded || !IsVisible || Skin == null || _pendingSize.Width == 0)
            return;

        _image = Skin.GetThumbnail(_pendingSize.Width, _pendingSize.Height);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        if (_image != null)
            drawingContext.DrawImage(_image, _imageRect);
    }
}
