using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Lexplosion.UI.WPF.Core.Animations;

/// <summary>
/// Dissolves a snapshot into drifting fragments drawn by one visual.
/// The effect does not retain a removed item or control its collection lifetime.
/// </summary>
internal sealed class DisintegrationEffect : Adorner, IDisposable
{
    private const double Duration = 1.45;
    private const double DissolveSweep = 0.65;
    private const double CollapseDuration = 0.12;
    private const int MaximumParticles = 800;
    private readonly AdornerLayer _layer;
    private readonly FrameworkElement _source;
    private readonly DrawingVisual _drawing = new();
    private readonly List<Particle> _particles = new(MaximumParticles);
    private readonly BitmapSource _bitmap;
    private readonly Rect _snapshotBounds;
    private double _lastParticleDelay;
    private TimeSpan? _lastRenderingTime;
    private readonly Stopwatch _clock = new();
    private readonly TaskCompletionSource<bool> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly DispatcherTimer _completionFallback;
    private bool _sourceHidden;
    private bool _collapsing;
    private bool _disposed;

    /// <summary>
    /// Completes after the particles disappear and the invisible row collapses, or on cancellation.
    /// The source remains hidden until its owner removes the row and disposes the effect.
    /// </summary>
    public Task Completion => _completion.Task;

    private DisintegrationEffect(FrameworkElement source, FrameworkElement viewport, AdornerLayer layer, BitmapSource bitmap) : base(viewport)
    {
        _layer = layer;
        _source = source;
        _completionFallback = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromSeconds(Duration)
        };
        _completionFallback.Tick += OnCompletionFallback;

        IsHitTestVisible = false;
        ClipToBounds = true;
        AddVisualChild(_drawing);

        var origin = source.TranslatePoint(new Point(), viewport);
        _bitmap = bitmap;
        _snapshotBounds = new Rect(origin, source.RenderSize);
        CreateParticles(bitmap, source.RenderSize, origin);
    }

    /// <summary>
    /// Captures only a realized card and uses a bounded bitmap resolution.
    /// If no adorner or usable image is available, normal deletion is unchanged.
    /// </summary>
    public static DisintegrationEffect? TryStart(FrameworkElement source, FrameworkElement viewport)
    {
        var layer = AdornerLayer.GetAdornerLayer(viewport);
        var size = source.RenderSize;
        if (layer == null || size.Width <= 0 || size.Height <= 0 || !source.IsVisible)
            return null;

        double scale = Math.Min(1, 1400 / Math.Max(size.Width, size.Height));
        int width = Math.Max(1, (int)Math.Ceiling(size.Width * scale));
        int height = Math.Max(1, (int)Math.Ceiling(size.Height * scale));

        // The bitmap is independent of the card's later animation or recycling.
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(new VisualBrush(source) { Stretch = Stretch.Fill }, null, new Rect(0, 0, width, height));
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();

        var effect = new DisintegrationEffect(source, viewport, layer, bitmap);
        layer.Add(effect);
        using (var context = effect._drawing.RenderOpen())
        {
            context.DrawImage(bitmap, effect._snapshotBounds);
        }
        effect.HideSource();
        effect._clock.Start();
        effect._completionFallback.Start();
        CompositionTarget.Rendering += effect.OnRendering;
        return effect;
    }

    private void CreateParticles(BitmapSource bitmap, Size size, Point origin)
    {
        int width = bitmap.PixelWidth;
        int height = bitmap.PixelHeight;
        int step = Math.Max(4, (int)Math.Ceiling(Math.Sqrt(width * (double)height / MaximumParticles)));
        while (Math.Ceiling(width / (double)step) * Math.Ceiling(height / (double)step) > MaximumParticles)
        {
            step++;
        }

        double scaleX = size.Width / width;
        double scaleY = size.Height / height;
        var random = new Random();

        for (int y = 0; y < height; y += step)
        {
            for (int x = 0; x < width; x += step)
            {
                int cellWidth = Math.Min(step, width - x);
                int cellHeight = Math.Min(step, height - y);
                var pixels = new Int32Rect(x, y, cellWidth, cellHeight);

                var bounds = new Rect(origin.X + x * scaleX, origin.Y + y * scaleY, cellWidth * scaleX, cellHeight * scaleY);
                // A noisy erosion front travels across the card instead of
                // starting every fragment at nearly the same time.
                double horizontal = 1 - x / (double)width;
                double wave = Math.Sin(y * 0.065 + x * 0.025) * 0.065;
                double delay = Math.Max(0, horizontal * DissolveSweep + wave + random.NextDouble() * 0.18);
                var velocity = new Vector(45 + random.NextDouble() * 115, -18 - random.NextDouble() * 80);
                double lifetime = Math.Min(Duration - delay, 0.55 + random.NextDouble() * 0.35);
                double drift = 8 + random.NextDouble() * 22;
                double phase = random.NextDouble() * Math.PI * 2;
                _lastParticleDelay = Math.Max(_lastParticleDelay, delay);
                _particles.Add(new Particle(pixels, bounds, velocity, delay, lifetime, drift, phase));
            }
        }
    }

    private void HideSource()
    {
        // Animate opacity instead of changing its bound/base value.
        _source.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 0, TimeSpan.Zero));
        _sourceHidden = true;
        _source.DataContextChanged += OnSourceRecycled;
        _source.Unloaded += OnSourceUnloaded;
    }

    private void OnSourceRecycled(object sender, DependencyPropertyChangedEventArgs e)
    {
        Dispose();
    }

    private void OnSourceUnloaded(object sender, RoutedEventArgs e)
    {
        Dispose();
    }

    private void RestoreSource()
    {
        if (!_sourceHidden)
            return;

        _sourceHidden = false;
        _source.DataContextChanged -= OnSourceRecycled;
        _source.Unloaded -= OnSourceUnloaded;
        if (_collapsing)
            _source.BeginAnimation(HeightProperty, null);

        _source.BeginAnimation(OpacityProperty, null);
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (_disposed || _collapsing)
            return;

        // WPF can raise Rendering multiple times for the same frame.
        if (e is RenderingEventArgs rendering)
        {
            if (_lastRenderingTime == rendering.RenderingTime)
                return;

            _lastRenderingTime = rendering.RenderingTime;
        }

        double elapsed = _clock.Elapsed.TotalSeconds;
        if (elapsed >= Duration)
        {
            Finish();
            return;
        }

        Draw(elapsed);
    }

    private void OnCompletionFallback(object sender, EventArgs e)
    {
        if (_collapsing)
            CompleteCollapse();
        else
            Finish();
    }

    /// <summary>
    /// Ends particle rendering before changing the row's layout.
    /// </summary>
    private void Finish()
    {
        if (_disposed || _collapsing)
            return;

        _collapsing = true;
        CompositionTarget.Rendering -= OnRendering;
        _clock.Stop();
        _completionFallback.Stop();
        _layer.Remove(this);
        using (_drawing.RenderOpen())
        {
        }

        _particles.Clear();

        var collapse = new DoubleAnimation(_source.ActualHeight, 0, TimeSpan.FromSeconds(CollapseDuration))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        collapse.Completed += (sender, args) => CompleteCollapse();
        _source.BeginAnimation(HeightProperty, collapse);

        _completionFallback.Interval = TimeSpan.FromSeconds(CollapseDuration + 0.1);
        _completionFallback.Start();
    }

    private void CompleteCollapse()
    {
        if (_disposed)
            return;

        _completionFallback.Stop();
        _completion.TrySetResult(true);
    }

    private void Draw(double elapsed)
    {
        using var context = _drawing.RenderOpen();
        if (elapsed <= _lastParticleDelay)
            DrawIntactRegion(context, elapsed);

        foreach (var particle in _particles)
        {
            if (elapsed <= particle.Delay)
                continue;

            double progress = Math.Min(1, (elapsed - particle.Delay) / particle.Lifetime);
            if (progress >= 1)
                continue;

            double eased = SmoothStep(progress);
            double opacity = 1 - eased;
            if (opacity < 1.0 / 255)
                continue;

            var bounds = particle.Bounds;
            double movement = progress * (0.35 + 0.65 * progress);
            double turbulence = (Math.Sin(particle.Phase + progress * 5) - Math.Sin(particle.Phase)) * particle.Drift * progress;
            bounds.Offset(particle.Velocity.X * movement, particle.Velocity.Y * movement + turbulence);

            double shrink = 1 - 0.82 * eased;
            bounds.Inflate(-bounds.Width * (1 - shrink) / 2, -bounds.Height * (1 - shrink) / 2);

            if (opacity < 1)
                context.PushOpacity(opacity);

            context.DrawImage(particle.GetImage(_bitmap), bounds);
            if (opacity < 1)
                context.Pop();
        }
    }

    /// <summary>
    /// Draws consecutive untouched cells as horizontal strips from the original
    /// bitmap, avoiding hundreds of cropped images during the first frames.
    /// </summary>
    private void DrawIntactRegion(DrawingContext context, double elapsed)
    {
        var region = new StreamGeometry { FillRule = FillRule.Nonzero };
        var run = Rect.Empty;
        using (var geometry = region.Open())
        {

            foreach (var particle in _particles)
            {
                if (elapsed > particle.Delay)
                {
                    if (!run.IsEmpty)
                    {
                        AddStrip(geometry, run);
                        run = Rect.Empty;
                    }

                    continue;
                }

                var bounds = particle.Bounds;
                if (!run.IsEmpty && run.Y == bounds.Y && Math.Abs(run.Right - bounds.Left) < 0.001)
                {
                    run.Union(bounds);
                }
                else
                {
                    if (!run.IsEmpty)
                        AddStrip(geometry, run);

                    run = bounds;
                }
            }

            if (!run.IsEmpty)
                AddStrip(geometry, run);
        }

        region.Freeze();
        context.PushClip(region);
        context.DrawImage(_bitmap, _snapshotBounds);
        context.Pop();
    }

    private static void AddStrip(StreamGeometryContext context, Rect bounds)
    {
        context.BeginFigure(bounds.TopLeft, true, true);
        context.LineTo(bounds.TopRight, false, false);
        context.LineTo(bounds.BottomRight, false, false);
        context.LineTo(bounds.BottomLeft, false, false);
    }

    private static double SmoothStep(double value)
    {
        return value * value * (3 - 2 * value);
    }

    protected override int VisualChildrenCount => 1;

    protected override Visual GetVisualChild(int index)
    {
        if (index != 0)
            throw new ArgumentOutOfRangeException(nameof(index));

        return _drawing;
    }

    protected override Size MeasureOverride(Size constraint)
    {
        return AdornedElement.RenderSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        return finalSize;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        CompositionTarget.Rendering -= OnRendering;
        _completionFallback.Stop();
        _completionFallback.Tick -= OnCompletionFallback;
        _clock.Stop();
        RestoreSource();
        if (!_collapsing)
            _layer.Remove(this);
        using (_drawing.RenderOpen())
        {
        }

        _particles.Clear();
        _completion.TrySetResult(true);
    }

    private sealed class Particle(Int32Rect pixels, Rect bounds, Vector velocity, double delay, double lifetime, double drift, double phase)
    {
        private BitmapSource? _image;

        /// <summary>
        /// Materializes a fragment only when it starts moving.
        /// </summary>
        public BitmapSource GetImage(BitmapSource bitmap)
        {
            if (_image == null)
            {
                var image = new CroppedBitmap(bitmap, pixels);
                image.Freeze();
                _image = image;
            }

            return _image;
        }

        public Rect Bounds { get; } = bounds;
        public Vector Velocity { get; } = velocity;
        public double Delay { get; } = delay;
        public double Lifetime { get; } = lifetime;
        public double Drift { get; } = drift;
        public double Phase { get; } = phase;
    }
}
