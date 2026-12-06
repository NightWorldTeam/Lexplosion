using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Objects;
using Lexplosion.UI.WPF.NWColorTools;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lexplosion.Global;

namespace Lexplosion.UI.WPF.Controls
{
    /// <summary>
    /// Reusable HSV/RGBA picker. Preview edits remain local until applied or saved.
    /// The owner supplies the palette and its persistence command.
    /// </summary>
    public partial class ColorPicker : UserControl
    {
        public static readonly DependencyProperty SelectedColorProperty = DependencyProperty.Register(
            nameof(SelectedColor), typeof(Color), typeof(ColorPicker),
            new FrameworkPropertyMetadata(Color.FromRgb(22, 127, 252), FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

        public static readonly DependencyProperty PaletteColorsProperty = DependencyProperty.Register(
            nameof(PaletteColors), typeof(IEnumerable<ActivityColor>), typeof(ColorPicker));

        public static readonly DependencyProperty SaveColorCommandProperty = DependencyProperty.Register(
            nameof(SaveColorCommand), typeof(ICommand), typeof(ColorPicker));

        private Window _owner;
        private double _hue;
        private double _saturation;
        private double _value;
        private byte _alpha = 255;
        private Color _draftColor;
        private bool _updating;
        private bool _hexValid = true;
        private bool _alphaValid = true;

        public Color SelectedColor
        {
            get => (Color)GetValue(SelectedColorProperty);
            set => SetValue(SelectedColorProperty, value);
        }

        public IEnumerable<ActivityColor> PaletteColors
        {
            get => (IEnumerable<ActivityColor>)GetValue(PaletteColorsProperty);
            set => SetValue(PaletteColorsProperty, value);
        }

        public ICommand SaveColorCommand
        {
            get => (ICommand)GetValue(SaveColorCommandProperty);
            set => SetValue(SaveColorCommandProperty, value);
        }

        public ColorPicker()
        {
            InitializeComponent();
            PalettePopup.CustomPopupPlacementCallback = PlacePopup;
            SavedColorsList.SetBinding(ItemsControl.ItemsSourceProperty,
                new System.Windows.Data.Binding(nameof(PaletteColors)) { Source = this });
        }

        private CustomPopupPlacement[] PlacePopup(Size popup, Size target, Point offset)
        {
            if (WindowToolTipPlacement.TryGetWindowBounds(Swatch, out var bounds, out var targetSize))
            {
                var point = WindowToolTipPlacement.Calculate(bounds, popup, targetSize, new Point());
                return new[] { new CustomPopupPlacement(point, PopupPrimaryAxis.None) };
            }

            return new[] { new CustomPopupPlacement(new Point(0, target.Height + 6), PopupPrimaryAxis.None) };
        }

        private void OpenPicker(object sender, RoutedEventArgs e)
        {
            if (PalettePopup.IsOpen)
            {
                PalettePopup.IsOpen = false;
                return;
            }

            if (!WindowToolTipPlacement.TryGetWindowBounds(Swatch, out var bounds, out _))
                return;

            PaletteFrame.MaxWidth = bounds.Width;
            PaletteFrame.MaxHeight = bounds.Height;
            SetDraft(SelectedColor);
            ShowCustom(null, null);
            AttachOwner();
            PalettePopup.IsOpen = true;
        }

        private void AttachOwner()
        {
            _owner = Window.GetWindow(this);
            if (_owner == null)
                return;

            _owner.PreviewMouseDown += OnOwnerMouseDown;
            _owner.PreviewKeyDown += OnPopupKeyDown;
            _owner.Deactivated += OnOwnerChanged;
            _owner.LocationChanged += OnOwnerChanged;
            _owner.SizeChanged += OnOwnerSizeChanged;
        }

        private void OnOwnerMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (!Swatch.IsMouseOver && !PaletteFrame.IsMouseOver && !PaletteFrame.IsMouseCaptureWithin)
                PalettePopup.IsOpen = false;
        }

        private void OnOwnerChanged(object sender, EventArgs e)
        {
            PalettePopup.IsOpen = false;
        }

        private void OnOwnerSizeChanged(object sender, SizeChangedEventArgs e)
        {
            PalettePopup.IsOpen = false;
        }

        private void OnPopupOpened(object sender, EventArgs e)
        {
            PaletteFrame.Focus();
        }

        private void OnPopupClosed(object sender, EventArgs e)
        {
            if (ColorArea.IsMouseCaptured)
                ColorArea.ReleaseMouseCapture();

            if (_owner == null)
                return;

            _owner.PreviewMouseDown -= OnOwnerMouseDown;
            _owner.PreviewKeyDown -= OnPopupKeyDown;
            _owner.Deactivated -= OnOwnerChanged;
            _owner.LocationChanged -= OnOwnerChanged;
            _owner.SizeChanged -= OnOwnerSizeChanged;
            _owner = null;
        }

        private void OnPopupKeyDown(object sender, KeyEventArgs e)
        {
            if (!PalettePopup.IsOpen || e.Key != Key.Escape)
                return;

            PalettePopup.IsOpen = false;
            e.Handled = true;
        }

        private void SetDraft(Color color)
        {
            var hsv = new HSV(new ColorModel(color.R, color.G, color.B));
            _hue = hsv.Hue;
            _saturation = hsv.Saturation;
            _value = hsv.Value;
            _alpha = color.A;
            UpdateDraft(true, true);
        }

        private void UpdateDraft(bool updateHex, bool updateAlpha)
        {
            if (_updating || ApplyButton == null || SaveButton == null)
                return;

            _updating = true;
            try
            {
                var rgb = new HSV(_hue, _saturation, _value).ToRGBTuple();
                _draftColor = Color.FromArgb(_alpha, rgb.Item1, rgb.Item2, rgb.Item3);
                var hueRgb = new HSV(_hue, 1, 1).ToRGBTuple();
                var hueBrush = new SolidColorBrush(Color.FromRgb(hueRgb.Item1, hueRgb.Item2, hueRgb.Item3));
                var opaqueColor = Color.FromRgb(rgb.Item1, rgb.Item2, rgb.Item3);
                HueSurface.Background = hueBrush;
                HueSlider.Foreground = hueBrush;
                Marker.Fill = new SolidColorBrush(opaqueColor);
                DraftSwatch.Background = new SolidColorBrush(_draftColor);
                AlphaSlider.Foreground = DraftSwatch.Background;
                AlphaSlider.Background = new LinearGradientBrush(Color.FromArgb(0, rgb.Item1, rgb.Item2, rgb.Item3),
                    opaqueColor, new Point(0, 0), new Point(1, 0));
                HueSlider.Value = _hue;
                AlphaSlider.Value = _alpha;
                UpdateMarker();

                if (updateHex)
                {
                    HexInput.Text = $"#{rgb.Item1:X2}{rgb.Item2:X2}{rgb.Item3:X2}";
                    _hexValid = true;
                }

                if (updateAlpha)
                {
                    AlphaInput.Text = $"{Math.Round(_alpha * 100d / 255)}%";
                    _alphaValid = true;
                }

                UpdateActions();
            }
            finally
            {
                _updating = false;
            }
        }

        private void UpdateActions()
        {
            ApplyButton.IsEnabled = _hexValid && _alphaValid;
            SaveButton.Visibility = SaveColorCommand == null ? Visibility.Collapsed : Visibility.Visible;
            SaveButton.IsEnabled = ApplyButton.IsEnabled && SaveColorCommand?.CanExecute(_draftColor) == true;
        }

        private void UpdateMarker()
        {
            Canvas.SetLeft(Marker, Math.Max(0, ColorArea.ActualWidth - Marker.Width) * _saturation);
            Canvas.SetTop(Marker, Math.Max(0, ColorArea.ActualHeight - Marker.Height) * (1 - _value));
        }

        private void OnColorAreaSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (Marker != null)
                UpdateMarker();
        }

        private void OnHueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_updating)
                return;

            _hue = e.NewValue;
            UpdateDraft(true, false);
        }

        private void OnAlphaChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_updating)
                return;

            _alpha = (byte)Math.Round(e.NewValue);
            UpdateDraft(false, true);
        }

        private void ReadColorArea(Point point)
        {
            double width = Math.Max(1, ColorArea.ActualWidth - Marker.Width);
            double height = Math.Max(1, ColorArea.ActualHeight - Marker.Height);
            _saturation = Math.Max(0, Math.Min(1, (point.X - Marker.Width / 2) / width));
            _value = 1 - Math.Max(0, Math.Min(1, (point.Y - Marker.Height / 2) / height));
            UpdateDraft(true, false);
        }

        private void OnColorAreaDown(object sender, MouseButtonEventArgs e)
        {
            if (!ColorArea.CaptureMouse())
                return;

            ReadColorArea(e.GetPosition(ColorArea));
            e.Handled = true;
        }

        private void OnColorAreaMove(object sender, MouseEventArgs e)
        {
            if (ColorArea.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed)
                ReadColorArea(e.GetPosition(ColorArea));
        }

        private void OnColorAreaUp(object sender, MouseButtonEventArgs e)
        {
            if (ColorArea.IsMouseCaptured)
                ColorArea.ReleaseMouseCapture();

            e.Handled = true;
        }

        private void OnHexChanged(object sender, TextChangedEventArgs e)
        {
            if (_updating || ApplyButton == null || SaveButton == null)
                return;

            string text = HexInput.Text.Trim().TrimStart('#');
            _hexValid = text.Length == 6 && uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _);
            if (!_hexValid)
            {
                UpdateActions();
                return;
            }

            uint rgb = uint.Parse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var hsv = new HSV(new ColorModel((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
            _hue = hsv.Hue;
            _saturation = hsv.Saturation;
            _value = hsv.Value;
            UpdateDraft(false, false);
        }

        private void OnAlphaTextChanged(object sender, TextChangedEventArgs e)
        {
            if (_updating || ApplyButton == null || SaveButton == null)
                return;

            _alphaValid = int.TryParse(AlphaInput.Text.Trim().TrimEnd('%'), out int percent) &&
                percent >= 0 && percent <= 100;

            if (!_alphaValid)
            {
                UpdateActions();
                return;
            }

            _alpha = (byte)Math.Round(percent * 255d / 100);
            UpdateDraft(false, false);
        }

        private void ShowCustom(object sender, RoutedEventArgs e)
        {
            bool changed = CustomPanel.Visibility != Visibility.Visible;
            CustomPanel.Visibility = Visibility.Visible;
            LibraryPanel.Visibility = Visibility.Collapsed;
            EditorActions.Visibility = Visibility.Visible;
            if (changed)
                AnimatePanel(CustomPanel);
            CustomTab.SetResourceReference(BackgroundProperty, "PrimarySolidColorBrush");
            LibraryTab.Background = Brushes.Transparent;
            CustomTab.SetResourceReference(ForegroundProperty, "PrimaryForegroundSolidColorBrush");
            LibraryTab.SetResourceReference(ForegroundProperty, "SecondaryForegroundSolidColorBrush");
            UpdateActions();
        }

        private void ShowLibrary(object sender, RoutedEventArgs e)
        {
            if (LibraryPanel.Visibility == Visibility.Visible)
                return;

            CustomPanel.Visibility = Visibility.Collapsed;
            LibraryPanel.Visibility = Visibility.Visible;
            EditorActions.Visibility = Visibility.Collapsed;
            AnimatePanel(LibraryPanel);
            LibraryTab.SetResourceReference(BackgroundProperty, "PrimarySolidColorBrush");
            CustomTab.Background = Brushes.Transparent;
            LibraryTab.SetResourceReference(ForegroundProperty, "PrimaryForegroundSolidColorBrush");
            CustomTab.SetResourceReference(ForegroundProperty, "SecondaryForegroundSolidColorBrush");
        }

        /// <summary>
        /// Fades in the active tab without animating layout or popup placement.
        /// </summary>
        private static void AnimatePanel(FrameworkElement panel)
        {
            panel.BeginAnimation(OpacityProperty, null);
            if (!AnimationPreferences.Enabled)
                return;

            panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140))
            {
                FillBehavior = FillBehavior.Stop
            });
        }

        private void SelectSavedColor(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement element && element.DataContext is ActivityColor color)
            {
                SetDraft(color.Brush.Color);
                SetCurrentValue(SelectedColorProperty, color.Brush.Color);
            }
        }

        private void SaveColor(object sender, RoutedEventArgs e)
        {
            if (!_hexValid || !_alphaValid || SaveColorCommand?.CanExecute(_draftColor) != true)
                return;

            SaveColorCommand.Execute(_draftColor);
            UpdateActions();
        }

        private void ApplyColor(object sender, RoutedEventArgs e)
        {
            if (!_hexValid || !_alphaValid)
                return;

            SetCurrentValue(SelectedColorProperty, _draftColor);
        }

        private void CancelColor(object sender, RoutedEventArgs e)
        {
            PalettePopup.IsOpen = false;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            PalettePopup.IsOpen = false;
        }
    }
}
