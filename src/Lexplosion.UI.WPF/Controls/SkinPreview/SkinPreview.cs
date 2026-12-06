using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Media.Animation;

namespace Lexplosion.UI.WPF.Controls;

/// <summary>
/// Renders a Minecraft skin using a native WPF viewport. Motion is input-driven;
/// no render loop or timer is retained when the modal is closed.
/// </summary>
public sealed class SkinPreview : Grid
{
    public static readonly DependencyProperty TextureProperty = DependencyProperty.Register(
        nameof(Texture), typeof(BitmapSource), typeof(SkinPreview), new PropertyMetadata(null, OnSkinChanged));

    public static readonly DependencyProperty IsSlimProperty = DependencyProperty.Register(
        nameof(IsSlim), typeof(bool), typeof(SkinPreview), new PropertyMetadata(false, OnSkinChanged));

    private readonly Model3DGroup _body = new();
    private readonly Dictionary<Color, MeshGeometry3D> _pixelMeshes = new();
    private readonly AxisAngleRotation3D _yaw = new(new Vector3D(0, 1, 0), -25);
    private readonly AxisAngleRotation3D _pitch = new(new Vector3D(1, 0, 0), 8);
    private readonly OrthographicCamera _camera = new(new Point3D(0, 0, 64), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 40);
    private readonly AxisAngleRotation3D[] _limbs = new AxisAngleRotation3D[4];
    private int _motion;
    private bool _showOuterLayer = true;
    private Point _lastPoint;
    private double _zoom = 1;

    public BitmapSource? Texture
    {
        get => (BitmapSource?)GetValue(TextureProperty);
        set => SetValue(TextureProperty, value);
    }

    public bool IsSlim
    {
        get => (bool)GetValue(IsSlimProperty);
        set => SetValue(IsSlimProperty, value);
    }

    public SkinPreview()
    {
        Background = Brushes.Transparent;
        ClipToBounds = true;
        Cursor = Cursors.Hand;
        var rotation = new Transform3DGroup();
        rotation.Children.Add(new RotateTransform3D(_yaw));
        rotation.Children.Add(new RotateTransform3D(_pitch));
        _body.Transform = rotation;

        var scene = new Model3DGroup();
        scene.Children.Add(new AmbientLight(Color.FromRgb(190, 190, 190)));
        scene.Children.Add(new DirectionalLight(Color.FromRgb(65, 65, 65), new Vector3D(-1, -2, -3)));
        scene.Children.Add(_body);

        var viewport = new Viewport3D { Camera = _camera, IsHitTestVisible = false };
        viewport.Children.Add(new ModelVisual3D { Content = scene });
        RenderOptions.SetBitmapScalingMode(viewport, BitmapScalingMode.NearestNeighbor);
        Children.Add(viewport);
        SizeChanged += (sender, args) => UpdateCamera();
        Rebuild();
        Loaded += (sender, args) => ApplyMotion();
        Unloaded += (sender, args) =>
        {
            StopMotion();
            ReleaseMouseCapture();
        };
        IsVisibleChanged += (sender, args) =>
        {
            if (IsVisible)
                ApplyMotion();
            else
                StopMotion();
        };
    }

    /// <summary>
    /// Captures a static thumbnail using the same geometry as the interactive preview.
    /// The temporary viewport is never attached to a window.
    /// </summary>
    public static BitmapSource CreateThumbnail(BitmapSource texture, bool slim)
    {
        var preview = new SkinPreview { Texture = texture, IsSlim = slim };
        var size = new Size(96, 144);
        preview.Measure(size);
        preview.Arrange(new Rect(size));
        preview.UpdateLayout();
        preview.UpdateCamera();
        var image = new RenderTargetBitmap(96, 144, 96, 96, PixelFormats.Pbgra32);
        image.Render(preview);
        image.Freeze();
        return image;
    }

    private void UpdateCamera()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
            return;

        // Fit the model in both dimensions, regardless of the viewport aspect ratio.
        double aspect = ActualWidth / ActualHeight;
        _camera.Width = Math.Max(19, 41 * aspect) / _zoom;
    }

    public void ResetView()
    {
        _yaw.Angle = -25;
        _pitch.Angle = 8;
        _zoom = 1;
        UpdateCamera();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        _zoom = Math.Max(0.65, Math.Min(1.8, _zoom * Math.Pow(1.12, e.Delta / 120d)));
        UpdateCamera();
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _lastPoint = e.GetPosition(this);
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed)
            return;

        Point point = e.GetPosition(this);
        _yaw.Angle = (_yaw.Angle + (point.X - _lastPoint.X) * 0.8) % 360;
        _pitch.Angle = Math.Max(-60, Math.Min(60, _pitch.Angle - (point.Y - _lastPoint.Y) * 0.5));
        _lastPoint = point;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        ReleaseMouseCapture();
        e.Handled = true;
    }

    private static void OnSkinChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        ((SkinPreview)sender).Rebuild();
    }

    private void Rebuild()
    {
        foreach (var limb in _limbs)
        {
            limb?.BeginAnimation(AxisAngleRotation3D.AngleProperty, null);
        }

        _body.Children.Clear();
        _pixelMeshes.Clear();
        var texture = Texture ?? SkinTexture.GetDefault(IsSlim);
        if (texture.PixelWidth != 64 || texture.PixelHeight != 64)
            return;

        int arm = IsSlim ? 3 : 4;
        BuildPart(texture, 0, 0, 32, 0, 0, 12, 8, 8, 8, 0.5);
        BuildPart(texture, 16, 16, 16, 32, 0, 2, 8, 12, 4, 0.25);
        _limbs[0] = BuildPart(texture, 40, 16, 40, 32, -4 - arm / 2d, 2, arm, 12, 4, 0.25);
        _limbs[1] = BuildPart(texture, 32, 48, 48, 48, 4 + arm / 2d, 2, arm, 12, 4, 0.25);
        _limbs[2] = BuildPart(texture, 0, 16, 0, 32, -2, -10, 4, 12, 4, 0.25);
        _limbs[3] = BuildPart(texture, 16, 48, 0, 48, 2, -10, 4, 12, 4, 0.25);
        ApplyMotion();
    }

    /// <summary>
    /// Animates the four limb joints without rebuilding the skin geometry.
    /// </summary>
    public void SetMotion(int motion)
    {
        _motion = motion;
        ApplyMotion();
    }

    public void SetOuterLayerVisible(bool visible)
    {
        if (_showOuterLayer == visible)
            return;

        _showOuterLayer = visible;
        Rebuild();
    }

    private void StopMotion()
    {
        foreach (var rotation in _limbs)
        {
            if (rotation == null)
                continue;

            rotation.BeginAnimation(AxisAngleRotation3D.AngleProperty, null);
            rotation.Angle = 0;
        }
    }

    private void ApplyMotion()
    {
        StopMotion();
        if (!IsLoaded || !IsVisible || _motion == 0)
            return;

        double amplitude = _motion == 1 ? 4 : _motion == 2 ? 28 : 48;
        double seconds = _motion == 1 ? 3 : _motion == 2 ? 1 : 0.55;
        for (int i = 0; i < _limbs.Length; i++)
        {
            if (_motion == 1 && i >= 2)
                continue;

            var rotation = _limbs[i];
            if (rotation == null)
                continue;

            double angle = i == 0 || i == 3 ? amplitude : -amplitude;
            var animation = new DoubleAnimationUsingKeyFrames
            {
                Duration = new Duration(TimeSpan.FromSeconds(seconds)),
                RepeatBehavior = RepeatBehavior.Forever
            };
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
            animation.KeyFrames.Add(new SplineDoubleKeyFrame(angle, KeyTime.FromPercent(0.25), new KeySpline(0.3, 0, 0.7, 1)));
            animation.KeyFrames.Add(new SplineDoubleKeyFrame(-angle, KeyTime.FromPercent(0.75), new KeySpline(0.3, 0, 0.7, 1)));
            animation.KeyFrames.Add(new SplineDoubleKeyFrame(0, KeyTime.FromPercent(1), new KeySpline(0.3, 0, 0.7, 1)));
            rotation.BeginAnimation(AxisAngleRotation3D.AngleProperty, animation);
        }
    }

    private AxisAngleRotation3D BuildPart(BitmapSource texture, int u, int v, int layerU, int layerV, double x, double y, int width, int height, int depth, double inflation)
    {
        AddPart(texture, u, v, x, y, width, height, depth);
        if (_showOuterLayer)
            AddPart(texture, layerU, layerV, x, y, width, height, depth, inflation);

        var rotation = new AxisAngleRotation3D(new Vector3D(1, 0, 0), 0);
        var part = new Model3DGroup
        {
            Transform = new RotateTransform3D(rotation, new Point3D(x, y + height / 2d, 0))
        };

        foreach (var entry in _pixelMeshes)
        {
            entry.Value.Freeze();
            var material = new DiffuseMaterial(new SolidColorBrush(entry.Key));
            material.Freeze();
            var model = new GeometryModel3D(entry.Value, material);
            model.Freeze();
            part.Children.Add(model);
        }

        _pixelMeshes.Clear();
        _body.Children.Add(part);
        return rotation;
    }

    /// <summary>
    /// Maps the six rectangles in a Minecraft cuboid UV layout to outward-facing geometry.
    /// Inflation separates the optional clothing layer from the underlying skin.
    /// </summary>
    private void AddPart(BitmapSource texture, int u, int v, double x, double y, int width, int height, int depth, double inflation = 0)
    {
        double l = x - width / 2d - inflation, r = x + width / 2d + inflation;
        double b = y - height / 2d - inflation, t = y + height / 2d + inflation;
        double back = -depth / 2d - inflation, front = depth / 2d + inflation;

        AddFace(texture, u + depth, v + depth, width, height, new(l,t,front), new(l,b,front), new(r,t,front), inflation);
        AddFace(texture, u + depth * 2 + width, v + depth, width, height, new(r,t,back), new(r,b,back), new(l,t,back), inflation);
        AddFace(texture, u, v + depth, depth, height, new(l,t,back), new(l,b,back), new(l,t,front), inflation);
        AddFace(texture, u + depth + width, v + depth, depth, height, new(r,t,front), new(r,b,front), new(r,t,back), inflation);
        AddFace(texture, u + depth, v, width, depth, new(l,t,back), new(l,t,front), new(r,t,back), inflation);
        AddFace(texture, u + depth + width, v, width, depth, new(l,b,front), new(l,b,back), new(r,b,front), inflation);
    }

    private void AddFace(BitmapSource texture, int u, int v, int width, int height, Point3D a, Point3D b, Point3D d, double inflation)
    {
        var crop = SkinTexture.Crop(texture, u, v, width, height);
        var pixels = new byte[width * height * 4];
        crop.CopyPixels(pixels, width * 4, 0);
        // Each opaque texel becomes a flat quad. No texture filtering or transparent
        // depth sorting is involved, and equal colors share a single mesh.
        Vector3D horizontal = (d - a) / width;
        Vector3D vertical = (b - a) / height;
        for (int row = 0; row < height; row++)
        {
            for (int column = 0; column < width; column++)
            {
                int index = (row * width + column) * 4;
                if (inflation > 0 && pixels[index + 3] < 128)
                    continue;

                var color = Color.FromRgb(pixels[index + 2], pixels[index + 1], pixels[index]);
                if (!_pixelMeshes.TryGetValue(color, out var mesh))
                {
                    mesh = new MeshGeometry3D();
                    _pixelMeshes.Add(color, mesh);
                }

                Point3D topLeft = a + horizontal * column + vertical * row;
                int first = mesh.Positions.Count;
                mesh.Positions.Add(topLeft);
                mesh.Positions.Add(topLeft + vertical);
                mesh.Positions.Add(topLeft + vertical + horizontal);
                mesh.Positions.Add(topLeft + horizontal);
                mesh.TriangleIndices.Add(first);
                mesh.TriangleIndices.Add(first + 1);
                mesh.TriangleIndices.Add(first + 2);
                mesh.TriangleIndices.Add(first);
                mesh.TriangleIndices.Add(first + 2);
                mesh.TriangleIndices.Add(first + 3);
            }
        }
    }
}
