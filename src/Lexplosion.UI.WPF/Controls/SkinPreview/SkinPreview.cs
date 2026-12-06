using System;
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

    private readonly Model3DGroup _body = new();
    private readonly AxisAngleRotation3D _yaw = new(new Vector3D(0, 1, 0), -25);
    private readonly AxisAngleRotation3D _pitch = new(new Vector3D(1, 0, 0), 8);
    private readonly PerspectiveCamera _camera = new(new Point3D(0, 0, 64), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 38);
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
        Unloaded += (sender, args) => ReleaseMouseCapture();
    }

    private void UpdateCamera()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
            return;

        // Fit the model in both dimensions, regardless of the viewport aspect ratio.
        double aspect = ActualWidth / ActualHeight;
        double halfWidth = Math.Max(11, 18 * aspect);
        double distance = (halfWidth / Math.Tan(_camera.FieldOfView * Math.PI / 360) + 5) / _zoom;
        _camera.Position = new Point3D(0, 0, distance);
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
        _zoom = Math.Max(0.65, Math.Min(2.5, _zoom * Math.Pow(1.12, e.Delta / 120d)));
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
        _body.Children.Clear();
        var texture = Texture ?? SkinTexture.GetDefault(IsSlim);
        if (texture.PixelWidth != 64 || texture.PixelHeight != 64)
            return;

        int arm = IsSlim ? 3 : 4;
        AddPart(texture, 0, 0, 0, 12, 8, 8, 8);
        AddPart(texture, 16, 16, 0, 2, 8, 12, 4);
        AddPart(texture, 40, 16, -4 - arm / 2d, 2, arm, 12, 4);
        AddPart(texture, 32, 48, 4 + arm / 2d, 2, arm, 12, 4);
        AddPart(texture, 0, 16, -2, -10, 4, 12, 4);
        AddPart(texture, 16, 48, 2, -10, 4, 12, 4);

        AddPart(texture, 32, 0, 0, 12, 8, 8, 8, 0.5);
        AddPart(texture, 16, 32, 0, 2, 8, 12, 4, 0.25);
        AddPart(texture, 40, 32, -4 - arm / 2d, 2, arm, 12, 4, 0.25);
        AddPart(texture, 48, 48, 4 + arm / 2d, 2, arm, 12, 4, 0.25);
        AddPart(texture, 0, 32, -2, -10, 4, 12, 4, 0.25);
        AddPart(texture, 0, 48, 2, -10, 4, 12, 4, 0.25);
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

        AddFace(texture, u + depth, v + depth, width, height, new(l,t,front), new(l,b,front), new(r,b,front), new(r,t,front), inflation);
        AddFace(texture, u + depth * 2 + width, v + depth, width, height, new(r,t,back), new(r,b,back), new(l,b,back), new(l,t,back), inflation);
        AddFace(texture, u, v + depth, depth, height, new(l,t,back), new(l,b,back), new(l,b,front), new(l,t,front), inflation);
        AddFace(texture, u + depth + width, v + depth, depth, height, new(r,t,front), new(r,b,front), new(r,b,back), new(r,t,back), inflation);
        AddFace(texture, u + depth, v, width, depth, new(l,t,back), new(l,t,front), new(r,t,front), new(r,t,back), inflation);
        AddFace(texture, u + depth + width, v, width, depth, new(l,b,front), new(l,b,back), new(r,b,back), new(r,b,front), inflation);
    }

    private void AddFace(BitmapSource texture, int u, int v, int width, int height, Point3D a, Point3D b, Point3D c, Point3D d, double inflation)
    {
        var crop = SkinTexture.Crop(texture, u, v, width, height);
        var pixels = new byte[width * height * 4];
        crop.CopyPixels(pixels, width * 4, 0);
        if (inflation > 0)
        {
            bool visible = false;
            for (int i = 3; i < pixels.Length; i += 4)
            {
                visible |= pixels[i] != 0;
            }

            if (!visible)
                return;
        }

        // Expand the tiny texture before uploading it to WPF's filtered 3D sampler.
        const int Scale = 8;
        int stride = width * Scale * 4;
        var expanded = new byte[stride * height * Scale];
        for (int row = 0; row < height * Scale; row++)
        {
            for (int column = 0; column < width * Scale; column++)
            {
                int source = (row / Scale * width + column / Scale) * 4;
                int target = row * stride + column * 4;
                Buffer.BlockCopy(pixels, source, expanded, target, 4);
                if (inflation == 0)
                    expanded[target + 3] = 255;
            }
        }

        var image = BitmapSource.Create(width * Scale, height * Scale, 96, 96, PixelFormats.Bgra32, null, expanded, stride);
        image.Freeze();
        var mesh = new MeshGeometry3D
        {
            Positions = new Point3DCollection { a, b, c, d },
            TriangleIndices = new Int32Collection { 0, 1, 2, 0, 2, 3 },
            TextureCoordinates = new PointCollection { new(0, 0), new(0, 1), new(1, 1), new(1, 0) }
        };
        mesh.Freeze();
        var material = new DiffuseMaterial(new ImageBrush(image));
        material.Freeze();
        var model = new GeometryModel3D(mesh, material);
        model.Freeze();
        _body.Children.Add(model);
    }
}
