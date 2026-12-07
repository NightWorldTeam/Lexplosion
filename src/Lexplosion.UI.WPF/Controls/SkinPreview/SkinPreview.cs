using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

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

    public static readonly DependencyProperty CapeTextureProperty = DependencyProperty.Register(
        nameof(CapeTexture), typeof(BitmapSource), typeof(SkinPreview), new PropertyMetadata(null, OnCapeChanged));

    public BitmapSource? CapeTexture
    {
        get => (BitmapSource?)GetValue(CapeTextureProperty);
        set => SetValue(CapeTextureProperty, value);
    }

    private readonly Model3DGroup _cape = new();
    private readonly AxisAngleRotation3D _capePitch = new(new Vector3D(1, 0, 0), 8);
    private readonly Model3DGroup _body = new();
    private readonly Dictionary<(Color Color, bool OuterLayer), MeshGeometry3D> _pixelMeshes = new();
    private readonly AxisAngleRotation3D _yaw = new(new Vector3D(0, 1, 0), -25);
    private readonly AxisAngleRotation3D _pitch = new(new Vector3D(1, 0, 0), 8);
    private readonly OrthographicCamera _camera = new(new Point3D(0, 0, 64), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 40) { NearPlaneDistance = 1, FarPlaneDistance = 128 };
    private readonly AxisAngleRotation3D[] _limbs = new AxisAngleRotation3D[4];
    private readonly Stopwatch _motionClock = new();
    private readonly TranslateTransform3D _bounce = new();
    private readonly AxisAngleRotation3D[] _armRoll = new AxisAngleRotation3D[2];
    private AxisAngleRotation3D? _headPitch;
    private AxisAngleRotation3D? _headYaw;
    private bool _rendering;
    private bool _initializing;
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

    public SkinPreview() : this(null, false)
    {
    }

    /// <summary>
    /// Initializes thumbnail inputs before building the scene, avoiding
    /// intermediate default and classic geometry.
    /// </summary>
    private SkinPreview(BitmapSource? texture, bool slim)
    {
        Background = Brushes.Transparent;
        ClipToBounds = true;
        Cursor = Cursors.Hand;
        var rotation = new Transform3DGroup();
        rotation.Children.Add(_bounce);
        rotation.Children.Add(new RotateTransform3D(_yaw));
        rotation.Children.Add(new RotateTransform3D(_pitch));
        _body.Transform = rotation;
        _cape.Transform = new RotateTransform3D(_capePitch, new Point3D(0, 7.5, -2.8));

        var scene = new Model3DGroup();
        // A fixed key and weaker fill keep the front readable while revealing side planes.
        scene.Children.Add(new AmbientLight(Color.FromRgb(145, 145, 145)));
        scene.Children.Add(new DirectionalLight(Color.FromRgb(115, 115, 115), new Vector3D(1, -1.5, -2)));
        scene.Children.Add(new DirectionalLight(Color.FromRgb(35, 35, 35), new Vector3D(-2, -0.5, -1)));
        scene.Children.Add(_body);

        var viewport = new Viewport3D { Camera = _camera, IsHitTestVisible = false };
        viewport.Children.Add(new ModelVisual3D { Content = scene });
        RenderOptions.SetBitmapScalingMode(viewport, BitmapScalingMode.NearestNeighbor);
        Children.Add(viewport);
        SizeChanged += (sender, args) => UpdateCamera();
        _initializing = true;
        Texture = texture;
        IsSlim = slim;
        _initializing = false;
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
    /// Captures a static thumbnail directly at the requested physical pixel resolution.
    /// The temporary viewport is never attached to a window.
    /// </summary>
    public static BitmapSource CreateThumbnail(BitmapSource texture, bool slim, int width, int height)
    {
        if (width <= 0 || height <= 0 || width > 2048 || height > 2048)
            throw new ArgumentOutOfRangeException(nameof(width), "Invalid thumbnail dimensions.");

        var preview = new SkinPreview(texture, slim);
        var size = new Size(width, height);
        preview.Measure(size);
        preview.Arrange(new Rect(size));
        preview.UpdateLayout();
        preview.UpdateCamera();
        var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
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
        var preview = (SkinPreview)sender;
        if (!preview._initializing)
            preview.Rebuild();
    }

    private void Rebuild()
    {
        StopMotion();

        _body.Children.Clear();
        _pixelMeshes.Clear();
        // Model type only changes the geometry and UV layout, never the source image.
        var texture = Texture ?? SkinTexture.GetDefault(false);
        if (texture.PixelWidth != 64 || texture.PixelHeight != 64)
            return;

        var pixels = ReadAtlas(texture);
        int arm = IsSlim ? 3 : 4;
        // A small separation avoids coincident inner faces on adjacent limbs.
        // Clothing shells also retain distinct depths at their overlapping seams.
        const double JointClearance = 0.08;
        double armX = 4 + arm / 2d + JointClearance;
        double legX = 2 + JointClearance;
        var rightShoulder = new Point3D(-5 - JointClearance, 6, 0);
        var leftShoulder = new Point3D(5 + JointClearance, 6, 0);

        _headPitch = BuildPart(pixels, 0, 0, 32, 0, 0, 12, 8, 8, 8, 0.5, new Point3D(0, 8, 0));
        _headYaw = AddJointRotation((Model3DGroup)_body.Children[0], new Vector3D(0, 1, 0), new Point3D(0, 8, 0));
        BuildPart(pixels, 16, 16, 16, 32, 0, 2, 8, 12, 4, 0.25, new Point3D(0, 8, 0));
        _limbs[0] = BuildPart(pixels, 40, 16, 40, 32, -armX, 2, arm, 12, 4, 0.24, rightShoulder);
        _limbs[1] = BuildPart(pixels, 32, 48, 48, 48, armX, 2, arm, 12, 4, 0.23, leftShoulder);
        _limbs[2] = BuildPart(pixels, 0, 16, 0, 32, -legX, -10, 4, 12, 4, 0.22, new Point3D(-legX, -4, 0));
        _limbs[3] = BuildPart(pixels, 16, 48, 0, 48, legX, -10, 4, 12, 4, 0.21, new Point3D(legX, -4, 0));
        _armRoll[0] = AddJointRotation((Model3DGroup)_body.Children[2], new Vector3D(0, 0, 1), rightShoulder);
        _armRoll[1] = AddJointRotation((Model3DGroup)_body.Children[3], new Vector3D(0, 0, 1), leftShoulder);
        _body.Children.Add(_cape);
        RebuildCape();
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

    private static void OnCapeChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        ((SkinPreview)sender).RebuildCape();
    }

    /// <summary>
    /// Builds the six faces of the 10 x 16 x 1 Minecraft cape using its
    /// original pixel atlas. The hinge is behind the shoulders; motion
    /// changes only its rotation, not the geometry.
    /// </summary>
    private void RebuildCape()
    {
        _cape.Children.Clear();
        var texture = CapeTexture;
        if (texture == null || texture.PixelWidth != 64 || texture.PixelHeight != 32)
            return;

        var pixels = ReadAtlas(texture);
        const double Left = -5, Right = 5, Top = 7.5, Bottom = -8.5, Front = -2.3, Back = -3.3;
        // The exterior cape artwork occupies (1,1)..(10,16).
        AddFace(pixels, 1, 1, 10, 16, new(Right, Top, Back), new(Right, Bottom, Back), new(Left, Top, Back), 0.01);
        AddFace(pixels, 12, 1, 10, 16, new(Left, Top, Front), new(Left, Bottom, Front), new(Right, Top, Front), 0.01);
        AddFace(pixels, 0, 1, 1, 16, new(Left, Top, Back), new(Left, Bottom, Back), new(Left, Top, Front), 0.01);
        AddFace(pixels, 11, 1, 1, 16, new(Right, Top, Front), new(Right, Bottom, Front), new(Right, Top, Back), 0.01);
        AddFace(pixels, 1, 0, 10, 1, new(Left, Top, Back), new(Left, Top, Front), new(Right, Top, Back), 0.01);
        AddFace(pixels, 11, 0, 10, 1, new(Left, Bottom, Front), new(Left, Bottom, Back), new(Right, Bottom, Front), 0.01, flipV: true);

        foreach (var entry in _pixelMeshes)
        {
            entry.Value.Freeze();
            var material = new DiffuseMaterial(new SolidColorBrush(entry.Key.Color));
            material.Freeze();
            var model = new GeometryModel3D(entry.Value, material);
            model.Freeze();
            _cape.Children.Add(model);
        }

        _pixelMeshes.Clear();
    }

    private void StopMotion()
    {
        if (_rendering)
        {
            CompositionTarget.Rendering -= OnRendering;
            _rendering = false;
        }

        _motionClock.Reset();
        foreach (var rotation in _limbs)
        {
            if (rotation != null)
                rotation.Angle = 0;
        }

        foreach (var rotation in _armRoll)
        {
            if (rotation != null)
                rotation.Angle = 0;
        }

        if (_headPitch != null)
            _headPitch.Angle = 0;

        if (_headYaw != null)
            _headYaw.Angle = 0;

        _bounce.OffsetY = 0;
        _capePitch.Angle = 8;
    }

    private void ApplyMotion()
    {
        StopMotion();
        if (!IsLoaded || !IsVisible || _motion <= 0)
            return;

        _motionClock.Start();
        CompositionTarget.Rendering += OnRendering;
        _rendering = true;
    }

    /// <summary>
    /// Uses elapsed time rather than independently eased keyframes. All joints
    /// share one continuous phase, including across complete stride cycles.
    /// </summary>
    private void OnRendering(object? sender, EventArgs e)
    {
        double time = _motionClock.Elapsed.TotalSeconds;
        double frequency = _motion switch
        {
            1 => 2,
            2 => 6,
            _ => 10
        };
        double phase = time * frequency;
        double swing = Math.Sin(phase);
        double sway = Math.Cos(phase);

        if (_motion == 1)
        {
            _armRoll[0].Angle = -4 - sway * 1.5;
            _armRoll[1].Angle = 4 - sway * 1.5;
            _capePitch.Angle = 8 + sway * 2;
            return;
        }

        bool running = _motion == 3;
        double leg = swing * (running ? 58 : 28);
        double arm = swing * (running ? 65 : 26);
        _limbs[0].Angle = -arm;
        _limbs[1].Angle = arm;
        _limbs[2].Angle = leg;
        _limbs[3].Angle = -leg;
        _armRoll[0].Angle = -5 - sway * 2;
        _armRoll[1].Angle = 5 - sway * 2;
        _headPitch!.Angle = running ? -3 : Math.Sin(phase / 5) * 3;
        _headYaw!.Angle = running ? 0 : Math.Sin(phase / 4) * 6;
        _bounce.OffsetY = (1 - Math.Cos(phase * 2)) * (running ? 0.65 : 0.12);
        _capePitch.Angle = (running ? 45 : 24) + Math.Sin(phase * 2 - 0.7) * (running ? 7 : 4);
    }

    private static AxisAngleRotation3D AddJointRotation(Model3DGroup part, Vector3D axis, Point3D pivot)
    {
        var rotation = new AxisAngleRotation3D(axis, 0);
        var transforms = new Transform3DGroup();
        transforms.Children.Add(part.Transform);
        transforms.Children.Add(new RotateTransform3D(rotation, pivot));
        part.Transform = transforms;
        return rotation;
    }

    private AxisAngleRotation3D BuildPart(byte[] pixels, int u, int v, int layerU, int layerV, double x, double y, int width, int height, int depth, double inflation, Point3D pivot)
    {
        AddPart(pixels, u, v, x, y, width, height, depth);
        if (_showOuterLayer)
            AddPart(pixels, layerU, layerV, x, y, width, height, depth, inflation);

        var rotation = new AxisAngleRotation3D(new Vector3D(1, 0, 0), 0);
        var part = new Model3DGroup
        {
            Transform = new RotateTransform3D(rotation, pivot)
        };

        foreach (var entry in _pixelMeshes)
        {
            entry.Value.Freeze();
            var material = new DiffuseMaterial(new SolidColorBrush(entry.Key.Color));
            material.Freeze();
            var model = new GeometryModel3D(entry.Value, material);
            // Like the in-game clothing shell, visible texels can also be seen from inside.
            if (entry.Key.OuterLayer)
                model.BackMaterial = material;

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
    private void AddPart(byte[] pixels, int u, int v, double x, double y, int width, int height, int depth, double inflation = 0)
    {
        double l = x - width / 2d - inflation, r = x + width / 2d + inflation;
        double b = y - height / 2d - inflation, t = y + height / 2d + inflation;
        double back = -depth / 2d - inflation, front = depth / 2d + inflation;

        AddFace(pixels, u + depth, v + depth, width, height, new(l, t, front), new(l, b, front), new(r, t, front), inflation);
        AddFace(pixels, u + depth * 2 + width, v + depth, width, height, new(r, t, back), new(r, b, back), new(l, t, back), inflation);
        AddFace(pixels, u, v + depth, depth, height, new(l, t, back), new(l, b, back), new(l, t, front), inflation);
        AddFace(pixels, u + depth + width, v + depth, depth, height, new(r, t, front), new(r, b, front), new(r, t, back), inflation);
        AddFace(pixels, u + depth, v, width, depth, new(l, t, back), new(l,t,front), new(r, t, back), inflation);
        AddFace(pixels, u + depth + width, v, width, depth, new(l, b, front), new(l, b, back), new(r, b, front), inflation, flipV: true);
    }

    private const int AtlasWidth = 64;

    /// <summary>
    /// Reads the fixed-width BGRA atlas once, so face generation needs no
    /// temporary cropped bitmaps or per-face pixel buffers.
    /// </summary>
    private static byte[] ReadAtlas(BitmapSource texture)
    {
        var source = texture.Format == PixelFormats.Bgra32 ? texture :
            new FormatConvertedBitmap(texture, PixelFormats.Bgra32, null, 0);
        int stride = AtlasWidth * 4;
        var pixels = new byte[stride * source.PixelHeight];
        source.CopyPixels(pixels, stride, 0);
        return pixels;
    }

    private void AddFace(byte[] pixels, int u, int v, int width, int height, Point3D a, Point3D b, Point3D d, double inflation, bool flipV = false)
    {
        // Each opaque texel becomes a flat quad. No texture filtering or transparent
        // depth sorting is involved, and equal colors share a single mesh.
        Vector3D horizontal = (d - a) / width;
        Vector3D vertical = (b - a) / height;
        Vector3D normal = Vector3D.CrossProduct(vertical, horizontal);
        normal.Normalize();
        for (int row = 0; row < height; row++)
        {
            for (int column = 0; column < width; column++)
            {
                int textureRow = flipV ? height - 1 - row : row;
                int index = ((v + textureRow) * AtlasWidth + u + column) * 4;
                if (inflation > 0 && pixels[index + 3] < 128)
                    continue;

                var color = Color.FromRgb(pixels[index + 2], pixels[index + 1], pixels[index]);
                var key = (color, inflation > 0);
                if (!_pixelMeshes.TryGetValue(key, out var mesh))
                {
                    mesh = new MeshGeometry3D();
                    _pixelMeshes.Add(key, mesh);
                }

                // Neighbouring texels use exactly the same corner coordinates.
                // Explicit flat normals prevent unwanted smoothing between cube faces.
                int first = mesh.Positions.Count;
                mesh.Positions.Add(a + horizontal * column + vertical * row);
                mesh.Positions.Add(a + horizontal * column + vertical * (row + 1));
                mesh.Positions.Add(a + horizontal * (column + 1) + vertical * (row + 1));
                mesh.Positions.Add(a + horizontal * (column + 1) + vertical * row);
                for (int vertex = 0; vertex < 4; vertex++)
                {
                    mesh.Normals.Add(normal);
                }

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
