using Hardcodet.Wpf.TaskbarNotification;
using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using NotifyIconData = Hardcodet.Wpf.TaskbarNotification.Interop.NotifyIconData;

namespace Lexplosion.UI.WPF.TrayMenu;

/// <summary>
/// Anchors the independent menu HWND to the notification icon in screen pixels.
/// </summary>
public static class TrayMenuPlacement
{
    private const int Gap = 4;
    private const double PointerDepth = 8;
    private const double PointerHalfWidth = 8;
    private const double CornerClearance = 19;

    public static readonly DependencyProperty PointerGeometryProperty = DependencyProperty.RegisterAttached(
        "PointerGeometry", typeof(Geometry), typeof(TrayMenuPlacement), new PropertyMetadata(null));

    public static Geometry GetPointerGeometry(DependencyObject element)
    {
        return (Geometry)element.GetValue(PointerGeometryProperty);
    }

    public static void SetPointerGeometry(DependencyObject element, Geometry value)
    {
        element.SetValue(PointerGeometryProperty, value);
    }
    private const uint PreserveWindowState = 0x0015; // NOSIZE | NOZORDER | NOACTIVATE

    // Hardcodet 1.0.5 does not expose the shell registration identifier.
    private static readonly FieldInfo _iconDataField = typeof(TaskbarIcon).GetField("iconData", BindingFlags.Instance | BindingFlags.NonPublic);

    /// <summary>
    /// Resolves the shell icon rectangle, falling back to the click position
    /// when Explorer reports an unavailable or collapsed overflow icon.
    /// </summary>
    internal static Rect GetAnchor(TaskbarIcon icon)
    {
        var cursor = Forms.Cursor.Position;
        var point = new Point(cursor.X, cursor.Y);

        if (_iconDataField?.GetValue(icon) is NotifyIconData data)
        {
            var identifier = new NotifyIconIdentifier
            {
                Size = (uint)Marshal.SizeOf(typeof(NotifyIconIdentifier)),
                Window = data.WindowHandle,
                Id = data.TaskbarIconId,
                Guid = data.TaskbarIconGuid
            };

            if (Shell_NotifyIconGetRect(ref identifier, out var native) == 0 &&
                native.Right > native.Left && native.Bottom > native.Top)
            {
                var bounds = new Rect(native.Left, native.Top, native.Right - native.Left, native.Bottom - native.Top);
                if (bounds.Contains(point))
                    return bounds;
            }
        }

        return new Rect(point, new Size(0, 0));
    }

    /// <summary>
    /// Keeps the popup attached to its original icon when its content changes size.
    /// Subscriptions are scoped to a single opening.
    /// </summary>
    internal static void TrackSize(ContextMenu menu, Rect anchor)
    {
        DispatcherOperation pending = null;

        SizeChangedEventHandler sizeChanged = (sender, args) =>
        {
            if (pending?.Status == DispatcherOperationStatus.Pending)
                return;

            pending = menu.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                pending = null;
                if (menu.IsOpen)
                {
                    Position(menu, anchor);
                }
            }));
        };

        RoutedEventHandler closed = null;
        closed = (sender, args) =>
        {
            menu.SizeChanged -= sizeChanged;
            menu.Closed -= closed;
            pending?.Abort();
        };

        menu.SizeChanged += sizeChanged;
        menu.Closed += closed;
    }

    /// <summary>
    /// Moves the measured popup without mixing WPF DIPs and screen coordinates.
    /// </summary>
    internal static void Position(ContextMenu menu, Rect anchor)
    {
        if (!(PresentationSource.FromVisual(menu) is HwndSource source) ||
            !GetWindowRect(source.Handle, out var window))
            return;

        var center = new System.Drawing.Point((int)(anchor.Left + anchor.Width / 2), (int)(anchor.Top + anchor.Height / 2));
        var work = Forms.Screen.FromPoint(center).WorkingArea;
        var bounds = new Rect(work.X, work.Y, work.Width, work.Height);
        var size = new Size(window.Right - window.Left, window.Bottom - window.Top);
        var scale = source.CompositionTarget.TransformToDevice;
        var position = Calculate(bounds, anchor, size, Gap * scale.M11);

        if (!SetWindowPos(source.Handle, IntPtr.Zero, (int)Math.Round(position.X), (int)Math.Round(position.Y), 0, 0, PreserveWindowState))
            return;

        // Convert the anchor into the actual popup's local coordinates after moving it.
        var target = menu.PointFromScreen(new Point(center.X, center.Y));
        var geometry = CalculatePointer(menu.RenderSize, target, anchor.Right <= bounds.Left, anchor.Left >= bounds.Right);
        SetPointerGeometry(menu, geometry);
    }

    /// <summary>
    /// Centers above the icon by default, opens inward from a side taskbar,
    /// and clamps the popup to the work area of the icon's monitor.
    /// All coordinates and dimensions must use the same screen units.
    /// </summary>
    public static Point Calculate(Rect work, Rect anchor, Size menu, double gap)
    {
        double x = anchor.Left + (anchor.Width - menu.Width) / 2;
        double y = anchor.Top - menu.Height - gap;

        if (anchor.Right <= work.Left)
        {
            x = anchor.Right + gap;
            y = anchor.Top + (anchor.Height - menu.Height) / 2;
        }
        else if (anchor.Left >= work.Right)
        {
            x = anchor.Left - menu.Width - gap;
            y = anchor.Top + (anchor.Height - menu.Height) / 2;
        }
        else if (y < work.Top && anchor.Bottom + gap + menu.Height <= work.Bottom)
        {
            y = anchor.Bottom + gap;
        }

        x = Math.Max(work.Left, Math.Min(x, work.Right - menu.Width));
        y = Math.Max(work.Top, Math.Min(y, work.Bottom - menu.Height));

        return new Point(x, y);
    }

    /// <summary>
    /// Builds a rounded pointer on the edge facing the tray icon. The template
    /// reserves eight DIPs around the body so moving the pointer cannot resize the popup.
    /// </summary>
    public static Geometry CalculatePointer(Size size, Point target, bool leftTaskbar, bool rightTaskbar)
    {
        if (size.Width < 2 * (PointerDepth + CornerClearance) ||
            size.Height < 2 * (PointerDepth + CornerClearance))
            return Geometry.Empty;

        bool horizontal = !leftTaskbar && !rightTaskbar;
        double length = horizontal ? size.Width : size.Height;
        double center = horizontal ? target.X : target.Y;
        center = Math.Max(PointerDepth + CornerClearance, Math.Min(center, length - PointerDepth - CornerClearance));

        bool nearEdge = horizontal ? target.Y < size.Height / 2 : leftTaskbar;
        double edge = nearEdge ? PointerDepth : (horizontal ? size.Height : size.Width) - PointerDepth;
        double direction = nearEdge ? -1 : 1;

        Point OnEdge(double offset, double depth)
        {
            double along = center + offset;
            double across = edge + direction * depth;
            return horizontal ? new Point(along, across) : new Point(across, along);
        }

        // The base overlaps the body border. Only the two exposed sides are stroked.
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(OnEdge(-PointerHalfWidth, -1), true, false);
            context.LineTo(OnEdge(-2, PointerDepth - 1.5), true, false);
            context.QuadraticBezierTo(OnEdge(0, PointerDepth), OnEdge(2, PointerDepth - 1.5), true, false);
            context.LineTo(OnEdge(PointerHalfWidth, -1), true, false);
        }

        geometry.Freeze();
        return geometry;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NotifyIconIdentifier
    {
        public uint Size;
        public IntPtr Window;
        public uint Id;
        public Guid Guid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("shell32.dll")]
    private static extern int Shell_NotifyIconGetRect(ref NotifyIconIdentifier identifier, out NativeRect bounds);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr window, out NativeRect bounds);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
}
