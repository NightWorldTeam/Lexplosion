using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Animations;
using Lexplosion.UI.WPF.Mvvm.Models.Mvvm.InstanceModel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Lexplosion.UI.WPF.Mvvm.Views.Pages.MainContent.MainMenu;

/// <summary>
/// Displays the dragged card independently from the virtualized list and previews
/// the new order without changing the underlying collection.
/// </summary>
internal sealed class LibraryDragPreview : Adorner, IDisposable
{
    private readonly ListBox _list;
    private readonly AdornerLayer _layer;
    private readonly Panel _panel;
    private readonly InstanceModelBase _instance;
    private readonly ContentPresenter _preview;
    private readonly DrawingVisual _decoration = new();
    private readonly DrawingVisual _horizontalShadow = new();
    private readonly TranslateTransform _previewPosition = new();
    private readonly Vector _pointerOffset;
    private readonly double _sourceTop;
    private readonly Size _cardSize;
    private readonly double _slotLength;
    private readonly bool _horizontal;
    private readonly Dictionary<ListBoxItem, CardMotion> _motions = new();
    private readonly Brush _accent;
    private readonly Brush _shadowBrush = CreateShadowBrush();
    private readonly WpfMotionTimeline _settleMotion = new();
    private Rect _previewBounds;
    private Rect _destination = Rect.Empty;
    private bool _showInsertionGap = true;
    private bool _disposed;
    private bool _settling;
    private bool _waitingForLanding;
    private DispatcherTimer? _landingFallback;

    private LibraryDragPreview(ListBox list, AdornerLayer layer, Panel panel, ListBoxItem source, InstanceModelBase instance, DataTemplate template, Point start) : base(list)
    {
        _list = list;
        _layer = layer;
        _panel = panel;
        _instance = instance;
        _cardSize = source.RenderSize;
        _horizontal = panel is VirtualizingStackPanel stack && stack.Orientation == Orientation.Horizontal;
        var slot = LayoutInformation.GetLayoutSlot(source);
        _slotLength = _horizontal ? slot.Width : slot.Height;
        var sourceOrigin = source.TranslatePoint(new Point(), list);
        _pointerOffset = start - sourceOrigin;
        _sourceTop = sourceOrigin.Y;
        _accent = list.TryFindResource("ActivitySolidColorBrush") as Brush ?? SystemColors.HighlightBrush;

        // A separate presenter owns its visual tree for the whole drag.
        // Recycling or hiding the source container cannot affect this card.
        _preview = new ContentPresenter
        {
            Content = instance,
            ContentTemplate = template,
            IsHitTestVisible = false,
            RenderTransform = _previewPosition
        };

        AddVisualChild(_decoration);
        if (_horizontal)
        {
            using (var context = _horizontalShadow.RenderOpen())
            {
                DrawShadow(context, new Rect(_cardSize));
            }

            _horizontalShadow.Transform = _previewPosition;
            AddVisualChild(_horizontalShadow);
        }

        AddVisualChild(_preview);
        AddLogicalChild(_preview);

        IsHitTestVisible = false;
        ClipToBounds = false;
    }

    public static LibraryDragPreview? Create(ListBox list, InstanceModelBase instance, Point start)
    {
        var source = list.ItemContainerGenerator.ContainerFromItem(instance) as ListBoxItem;
        var layer = AdornerLayer.GetAdornerLayer(list);
        if (source == null || layer == null || source.ActualWidth <= 0 || source.ActualHeight <= 0 ||
            VisualTreeHelper.GetParent(source) is not Panel panel)
            return null;

        var template = source.ContentTemplate ?? list.ItemTemplate ?? list.TryFindResource(new DataTemplateKey(typeof(InstanceModelBase))) as DataTemplate;
        if (template == null)
            return null;

        var preview = new LibraryDragPreview(list, layer, panel, source, instance, template, start);
        layer.Add(preview);
        return preview;
    }

    /// <summary>
    /// Uses untransformed layout slots for hit testing so animated cards cannot
    /// change the target merely by sliding underneath the cursor.
    /// </summary>
    public InstanceModelBase? Update(Point position, bool showInsertionGap = true)
    {
        if (_disposed || _settling)
            return null;

        if (!showInsertionGap)
            return UpdateScrollPreview(position);

        var oldBounds = _previewBounds;
        var oldDestination = _destination;
        bool changedMode = !_showInsertionGap;
        MovePreview(position);
        _showInsertionGap = true;
        _destination = Rect.Empty;
        int sourceIndex = _list.Items.IndexOf(_instance);
        int targetIndex = sourceIndex;
        InstanceModelBase? target = null;

        var cards = _panel.Children.OfType<ListBoxItem>()
            .Where(card => card.DataContext is InstanceModelBase)
            .Select(card => (Card: card, Index: _list.ItemContainerGenerator.IndexFromContainer(card), Slot: GetSlot(card)))
            .Where(card => card.Index >= 0)
            .ToArray();

        if (sourceIndex >= 0)
        {
            foreach (var card in cards)
            {
                if (!card.Slot.Contains(position))
                    continue;

                targetIndex = card.Index;
                target = card.Card.DataContext as InstanceModelBase;
                if (targetIndex != sourceIndex)
                {
                    var slot = card.Slot;
                    _destination = _horizontal
                        ? new Rect(targetIndex > sourceIndex ? slot.Right - _slotLength : slot.Left, slot.Y, _slotLength, slot.Height)
                        : new Rect(slot.X, targetIndex > sourceIndex ? slot.Bottom - _slotLength : slot.Top, slot.Width, _slotLength);
                }

                break;
            }
        }

        foreach (var card in _motions.Keys.ToArray())
        {
            if (!cards.Any(item => ReferenceEquals(item.Card, card)) || !_motions[card].Matches(card))
                Restore(card);
        }

        foreach (var card in cards)
        {
            bool isSource = ReferenceEquals(card.Card.DataContext, _instance);
            double offset = 0;

            if (targetIndex > sourceIndex && card.Index > sourceIndex && card.Index <= targetIndex)
                offset = -_slotLength;
            else if (targetIndex < sourceIndex && card.Index >= targetIndex && card.Index < sourceIndex)
                offset = _slotLength;

            if (!isSource && offset == 0 && !_motions.ContainsKey(card.Card))
                continue;

            GetMotion(card.Card).Update(card.Card, offset, isSource);
        }

        if (changedMode || (!_horizontal && oldBounds != _previewBounds) || oldDestination != _destination)
            RedrawDecoration();

        return target;
    }

    /// <summary>
    /// While scrolling, keep the normal list geometry and inspect only the
    /// realized slots. Do not create animation tracks for passing cards.
    /// </summary>
    private InstanceModelBase? UpdateScrollPreview(Point position)
    {
        var oldBounds = _previewBounds;
        var oldDestination = _destination;
        bool changedMode = _showInsertionGap;
        if (changedMode)
        {
            _showInsertionGap = false;
            RestoreCards();
        }

        MovePreview(position);
        _destination = Rect.Empty;
        InstanceModelBase? target = null;

        var source = _list.ItemContainerGenerator.ContainerFromItem(_instance) as ListBoxItem;
        if (source != null && _list.IsAncestorOf(source))
            GetMotion(source).Update(source, 0, true);

        foreach (var card in _panel.Children)
        {
            if (card is not ListBoxItem item || item.DataContext is not InstanceModelBase instance)
                continue;

            var slot = GetSlot(item);
            if (!slot.Contains(position))
                continue;

            target = instance;
            if (!ReferenceEquals(instance, _instance))
            {
                int sourceIndex = _list.Items.IndexOf(_instance);
                int targetIndex = _list.ItemContainerGenerator.IndexFromContainer(item);
                _destination = _horizontal
                    ? new Rect(targetIndex > sourceIndex ? slot.Right : slot.Left, slot.Y, 0, slot.Height)
                    : new Rect(slot.X, targetIndex > sourceIndex ? slot.Bottom : slot.Top, slot.Width, 0);
            }

            break;
        }

        if (changedMode || oldBounds != _previewBounds || oldDestination != _destination)
            RedrawDecoration();

        return target;
    }

    private Rect GetSlot(ListBoxItem card)
    {
        var slot = LayoutInformation.GetLayoutSlot(card);
        return new Rect(_panel.TranslatePoint(slot.TopLeft, _list), slot.Size);
    }

    /// <summary>
    /// Redraws the indicator and shadow without invalidating the adorner's
    /// measure or arrange pass while the virtualized list is scrolling.
    /// </summary>
    private void RedrawDecoration()
    {
        using var drawingContext = _decoration.RenderOpen();
        if (_settling)
        {
            _horizontalShadow.Opacity = 0;
            return;
        }

        if (!_destination.IsEmpty && (_horizontal ? _destination.Height : _destination.Width) > 4)
        {
            if (_showInsertionGap && (_horizontal ? _destination.Width : _destination.Height) > 4)
            {
                var rect = _destination;
                rect.Inflate(-3, -3);
                drawingContext.PushOpacity(0.45);
                drawingContext.DrawRoundedRectangle(null, new Pen(_accent, 1.5) { DashStyle = DashStyles.Dash }, rect, 6, 6);
                drawingContext.Pop();
            }
            else if (!_showInsertionGap)
            {
                var start = _horizontal ? new Point(_destination.Left, _destination.Top + 3) : new Point(_destination.Left + 3, _destination.Top);
                var end = _horizontal ? new Point(_destination.Left, _destination.Bottom - 3) : new Point(_destination.Right - 3, _destination.Top);
                drawingContext.DrawLine(new Pen(_accent, 2), start, end);
            }
        }

        if (!_horizontal)
            DrawShadow(drawingContext, _previewBounds);
    }

    private void DrawShadow(DrawingContext context, Rect bounds)
    {
        for (int spread = 8; spread >= 2; spread -= 2)
        {
            var shadow = bounds;
            shadow.Inflate(spread, spread);
            shadow.Offset(0, 3);
            context.DrawRoundedRectangle(_shadowBrush, null, shadow, 8, 8);
        }
    }

    private static Brush CreateShadowBrush()
    {
        var brush = new SolidColorBrush(Color.FromArgb(12, 0, 0, 0));
        brush.Freeze();
        return brush;
    }

    protected override int VisualChildrenCount => _horizontal ? 3 : 2;

    protected override Visual GetVisualChild(int index)
    {
        switch (index)
        {
            case 0:
                return _decoration;
            case 1:
                return _horizontal ? (Visual)_horizontalShadow : _preview;
            case 2 when _horizontal:
                return _preview;
            default:
                throw new ArgumentOutOfRangeException(nameof(index));
        }
    }

    protected override Size MeasureOverride(Size constraint)
    {
        _preview.Measure(_cardSize);
        return base.MeasureOverride(constraint);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _preview.Arrange(new Rect(_cardSize));
        return finalSize;
    }

    /// <summary>
    /// Positions the independent card without invalidating the list layout.
    /// </summary>
    private void MovePreview(Point position)
    {
        var origin = position - _pointerOffset;
        origin.X = Math.Max(0, Math.Min(origin.X, _list.ActualWidth - _cardSize.Width));
        origin.Y = _horizontal ? _sourceTop : Math.Max(0, Math.Min(origin.Y, _list.ActualHeight - _cardSize.Height));

        var bounds = new Rect(origin, _cardSize);
        if (_previewBounds == bounds)
            return;

        _previewBounds = bounds;
        _previewPosition.X = origin.X;
        _previewPosition.Y = origin.Y;
    }

    /// <summary>
    /// Clears temporary offsets before the collection changes. The floating
    /// presenter remains alive until it reaches the newly arranged card.
    /// </summary>
    public void PrepareDrop(bool moving = false)
    {
        _settling = true;
        _destination = Rect.Empty;
        RedrawDecoration();

        if (moving && AnimationPreferences.Enabled)
        {
            _waitingForLanding = true;
            _list.LayoutUpdated += OnLandingLayoutUpdated;

            foreach (var card in _motions.Keys.ToArray())
            {
                if (!ReferenceEquals(card.DataContext, _instance))
                    Restore(card);
            }

            HideLandingContainer();
        }
        else
        {
            RestoreCards();
        }
    }

    private void OnLandingLayoutUpdated(object? sender, EventArgs e)
    {
        HideLandingContainer();
    }

    private void HideLandingContainer()
    {
        if (!_waitingForLanding || _disposed)
            return;

        if (_list.ItemContainerGenerator.ContainerFromItem(_instance) is ListBoxItem card && _list.IsAncestorOf(card))
            GetMotion(card).Update(card, 0, true);
    }

    /// <summary>
    /// Animates to the actual realized container after a drop, or returns to
    /// the original slot on cancellation. An off-screen card fades out
    /// instead of changing the user's scroll position.
    /// </summary>
    public void Settle(bool moved, Action completed)
    {
        if (_disposed || !AnimationPreferences.Enabled)
        {
            completed();
            return;
        }

        _settling = true;
        _destination = Rect.Empty;
        RedrawDecoration();

        if (moved)
        {
            // Let WPF arrange the moved container in its normal layout pass
            // instead of blocking the drop handler with a synchronous layout.
            HideLandingContainer();
            _list.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_disposed)
                    AnimateToContainer(completed);
            }), DispatcherPriority.Loaded);
            return;
        }

        foreach (var pair in _motions.ToArray())
        {
            pair.Value.Update(pair.Key, 0, ReferenceEquals(pair.Key.DataContext, _instance));
        }

        AnimateToContainer(completed);
    }

    private void AnimateToContainer(Action completed)
    {
        var card = _list.ItemContainerGenerator.ContainerFromItem(_instance) as ListBoxItem;
        var duration = TimeSpan.FromMilliseconds(160);
        if (card != null && card.IsVisible && card.ActualHeight > 0 && _list.IsAncestorOf(card))
        {
            var origin = card.TranslatePoint(new Point(), _list);
            var bounds = new Rect(origin, card.RenderSize);

            if (new Rect(_list.RenderSize).IntersectsWith(bounds))
            {
                GetMotion(card).Update(card, 0, true);
                AnimateLanding(origin, completed);
                return;
            }
        }

        _settleMotion.Add(_preview, OpacityProperty, CreateSettleAnimation(1, 0, duration));
        _settleMotion.Begin(this, completed);
    }

    /// <summary>
    /// Moves the floating presenter to the real container using direct clocks.
    /// The actual card stays transparent until the overlay reaches its slot.
    /// </summary>
    private void AnimateLanding(Point origin, Action completed)
    {
        var duration = TimeSpan.FromMilliseconds(180);
        var x = CreateSettleAnimation(_previewPosition.X, origin.X, duration);
        var y = CreateSettleAnimation(_previewPosition.Y, origin.Y, duration);
        bool finished = false;
        Action finish = () =>
        {
            if (finished || _disposed)
                return;

            finished = true;
            completed();
        };

        y.Completed += (_, _) => finish();
        _landingFallback = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = duration + TimeSpan.FromMilliseconds(50)
        };
        _landingFallback.Tick += (_, _) => finish();
        _landingFallback.Start();

        _previewPosition.BeginAnimation(TranslateTransform.XProperty, x);
        _previewPosition.BeginAnimation(TranslateTransform.YProperty, y);
    }

    private static DoubleAnimation CreateSettleAnimation(double from, double to, TimeSpan duration)
    {
        return new DoubleAnimation(from, to, duration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
    }

    /// <summary>
    /// Tracks temporary container properties only while the container belongs to the preview.
    /// </summary>
    private CardMotion GetMotion(ListBoxItem card)
    {
        if (!_motions.TryGetValue(card, out var motion))
        {
            motion = new CardMotion(card, _horizontal);
            _motions.Add(card, motion);
            card.DataContextChanged += OnCardRecycled;
            card.Unloaded += OnCardUnloaded;
        }

        return motion;
    }

    private void OnCardUnloaded(object sender, RoutedEventArgs e)
    {
        Restore((ListBoxItem)sender);
    }

    private void OnCardRecycled(object sender, DependencyPropertyChangedEventArgs e)
    {
        var card = (ListBoxItem)sender;
        Restore(card);

        if (_waitingForLanding && !_disposed && ReferenceEquals(e.NewValue, _instance))
            GetMotion(card).Update(card, 0, true);
    }

    private void Restore(ListBoxItem card)
    {
        if (!_motions.TryGetValue(card, out var motion))
            return;

        card.DataContextChanged -= OnCardRecycled;
        card.Unloaded -= OnCardUnloaded;
        _motions.Remove(card);
        motion.Restore(card);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _waitingForLanding = false;
        _list.LayoutUpdated -= OnLandingLayoutUpdated;
        _landingFallback?.Stop();
        _landingFallback = null;
        try
        {
            _previewPosition.BeginAnimation(TranslateTransform.XProperty, null);
            _previewPosition.BeginAnimation(TranslateTransform.YProperty, null);
            _preview.BeginAnimation(OpacityProperty, null);
            _settleMotion.Cancel();
            _layer.Remove(this);
        }
        finally
        {
            RestoreCards();
            _preview.Content = null;
            RemoveLogicalChild(_preview);
        }
    }

    private void RestoreCards()
    {
        foreach (var card in _motions.Keys.ToArray())
        {
            Restore(card);
        }
    }

    /// <summary>
    /// Restores container properties before recycling or completing the drag.
    /// Only render transforms are animated; layout and virtualization stay intact.
    /// </summary>
    private sealed class CardMotion
    {
        private readonly object _item;
        private readonly Transform _originalTransform;
        private readonly TranslateTransform _translation = new();
        private bool _hidden;
        private double _offset;
        private readonly DependencyProperty _axis;

        public CardMotion(ListBoxItem card, bool horizontal)
        {
            _axis = horizontal ? TranslateTransform.XProperty : TranslateTransform.YProperty;
            _item = card.DataContext;
            _originalTransform = card.RenderTransform;

            var transforms = new TransformGroup();
            transforms.Children.Add(_originalTransform);
            transforms.Children.Add(_translation);
            card.SetCurrentValue(RenderTransformProperty, transforms);
        }

        public bool Matches(ListBoxItem card)
        {
            return ReferenceEquals(_item, card.DataContext);
        }

        public void Update(ListBoxItem card, double offset, bool isSource)
        {
            if (isSource && !_hidden)
            {
                // Never change the base opacity of a recyclable container.
                card.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 0, TimeSpan.Zero));
                _hidden = true;
            }

            if (_offset == offset)
                return;

            _offset = offset;
            var from = (double)_translation.GetValue(_axis);
            _translation.BeginAnimation(_axis, null);
            _translation.SetValue(_axis, offset);

            if (AnimationPreferences.Enabled)
            {
                var animation = new DoubleAnimation(from, offset, TimeSpan.FromMilliseconds(160))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.Stop
                };
                _translation.BeginAnimation(_axis, animation);
            }
        }

        public void Restore(ListBoxItem card)
        {
            _translation.BeginAnimation(_axis, null);
            card.SetCurrentValue(RenderTransformProperty, _originalTransform);
            if (_hidden)
                card.BeginAnimation(OpacityProperty, null);
        }
    }
}
