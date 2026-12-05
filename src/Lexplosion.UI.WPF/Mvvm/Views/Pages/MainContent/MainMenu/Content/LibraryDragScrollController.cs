using Lexplosion.UI.WPF.Core;
using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Lexplosion.UI.WPF.Mvvm.Views.Pages.MainContent.MainMenu;

/// <summary>
/// Owns the scroll timers for one library presentation. Inertia and edge
/// scrolling share a clock; returning to the source uses a separate,
/// cancellable transition after the OLE drag operation ends.
/// </summary>
internal sealed class LibraryDragScrollController(ListBox list, Action<bool> updatePreview)
{
    private ScrollViewer? _viewer;
    private DispatcherTimer? _dragTimer;
    private DispatcherTimer? _returnTimer;
    private EventHandler? _returnTick;
    private DispatcherOperation? _returnCompletion;
    private double _wheelOffset;
    private double _wheelTarget;
    private bool _wheelScrolling;
    private long _lastScroll;
    private long _lastTick;

    public Point Position { get; set; }
    public bool IsOverList { get; set; }
    public bool IsScrolling { get; private set; }

    public void Start(ScrollViewer? viewer, Point position)
    {
        Stop();
        _viewer = viewer;
        Position = position;
        IsOverList = true;
        _lastTick = Stopwatch.GetTimestamp();
        _dragTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _dragTimer.Tick += OnDragScroll;
        _dragTimer.Start();
    }

    public void Stop()
    {
        if (_dragTimer != null)
        {
            _dragTimer.Stop();
            _dragTimer.Tick -= OnDragScroll;
            _dragTimer = null;
        }

        StopReturn();
        _viewer = null;
        _wheelOffset = 0;
        _wheelScrolling = false;
        IsOverList = false;
        IsScrolling = false;
    }

    public void OnScrollChanged(ScrollChangedEventArgs e)
    {
        if (_viewer == null || !IsOverList || !ReferenceEquals(e.OriginalSource, _viewer) || e.VerticalChange == 0)
            return;

        IsScrolling = true;
        _lastScroll = Stopwatch.GetTimestamp();
        updatePreview(false);
    }

    public bool QueueWheel(int delta)
    {
        if (!IsOverList || _viewer == null || !list.IsVisible)
            return false;

        const double WheelNotch = 120;
        const double ScrollDistance = 96;
        _wheelOffset -= delta / WheelNotch * ScrollDistance;
        return true;
    }

    private void OnDragScroll(object? sender, EventArgs e)
    {
        long now = Stopwatch.GetTimestamp();
        double elapsed = Math.Min(0.05, (now - _lastTick) / (double)Stopwatch.Frequency);
        _lastTick = now;

        var viewer = _viewer;
        if (!IsOverList || viewer == null || !list.IsVisible)
        {
            _wheelOffset = 0;
            _wheelScrolling = false;
            return;
        }

        if (_wheelOffset != 0)
        {
            double origin = _wheelScrolling ? _wheelTarget : viewer.VerticalOffset;
            _wheelTarget = Math.Max(0, Math.Min(viewer.ScrollableHeight, origin + _wheelOffset));
            _wheelOffset = 0;
            _wheelScrolling = true;
        }

        if (_wheelScrolling)
        {
            double remaining = _wheelTarget - viewer.VerticalOffset;
            double step = Math.Sign(remaining) * Math.Min(Math.Abs(remaining), Math.Max(1, Math.Abs(remaining) * (1 - Math.Exp(-elapsed * 24))));
            if (Math.Abs(remaining) <= 1)
                _wheelScrolling = false;

            if (Scroll(viewer, step))
                return;

            _wheelScrolling = false;
        }

        var pointer = list.TranslatePoint(Position, viewer);
        double height = viewer.ActualHeight;
        if (pointer.X < 0 || pointer.X > viewer.ActualWidth || pointer.Y < 0 || pointer.Y > height)
            return;

        double edgeSize = Math.Min(64, height / 3);
        if (edgeSize <= 0)
            return;

        double speed = 0;
        if (pointer.Y < edgeSize)
            speed = -(edgeSize - pointer.Y) / edgeSize;
        else if (pointer.Y > height - edgeSize)
            speed = (pointer.Y - height + edgeSize) / edgeSize;

        if (speed != 0 && Scroll(viewer, speed * 690 * elapsed))
            return;

        if (IsScrolling && (Stopwatch.GetTimestamp() - _lastScroll) / (double)Stopwatch.Frequency >= 0.15)
        {
            IsScrolling = false;
            updatePreview(true);
        }
    }

    private bool Scroll(ScrollViewer viewer, double distance)
    {
        double offset = viewer.VerticalOffset;
        double nextOffset = Math.Max(0, Math.Min(viewer.ScrollableHeight, offset + distance));
        if (Math.Abs(nextOffset - offset) <= 0.1)
            return false;

        _lastScroll = Stopwatch.GetTimestamp();
        if (!IsScrolling)
        {
            IsScrolling = true;
            updatePreview(false);
        }

        viewer.ScrollToVerticalOffset(nextOffset);
        return true;
    }

    public void ReturnTo(ScrollViewer viewer, double offset, object instance, Action completed)
    {
        StopReturn();
        double target = Math.Max(0, Math.Min(viewer.ScrollableHeight, offset));
        if (!AnimationPreferences.Enabled)
        {
            viewer.ScrollToVerticalOffset(target);
            list.ScrollIntoView(instance);
            completed();
            return;
        }

        double start = viewer.VerticalOffset;
        double milliseconds = Math.Min(420, 180 + Math.Abs(target - start) * 0.12);
        var clock = Stopwatch.StartNew();
        _returnTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _returnTick = (sender, args) =>
        {
            double progress = Math.Min(1, clock.Elapsed.TotalMilliseconds / milliseconds);
            double eased = progress * progress * (3 - 2 * progress);
            viewer.ScrollToVerticalOffset(start + (target - start) * eased);

            if (progress < 1)
                return;

            StopReturn();
            list.ScrollIntoView(instance);
            _returnCompletion = list.Dispatcher.BeginInvoke(new Action(() =>
            {
                _returnCompletion = null;
                completed();
            }), DispatcherPriority.Loaded);
        };
        _returnTimer.Tick += _returnTick;
        _returnTimer.Start();
    }

    public void StopReturn()
    {
        _returnCompletion?.Abort();
        _returnCompletion = null;

        if (_returnTimer != null)
        {
            _returnTimer.Stop();
            _returnTimer.Tick -= _returnTick;
        }

        _returnTimer = null;
        _returnTick = null;
    }
}
