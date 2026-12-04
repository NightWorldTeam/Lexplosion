using Lexplosion.UI.WPF.NWColorTools;
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Lexplosion.UI.WPF.Controls
{
    /// <summary>
    /// Reusable opaque RGB picker. The popup edits a local HSV draft;
    /// SelectedColor changes only when the user applies it.
    /// </summary>
    public partial class ColorPicker : UserControl
    {
        public static readonly DependencyProperty SelectedColorProperty = DependencyProperty.Register(
            nameof(SelectedColor), typeof(Color), typeof(ColorPicker),
            new FrameworkPropertyMetadata(Color.FromRgb(22, 127, 252), FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

        private static readonly Random Random = new();
        private double _hue;
        private double _saturation;
        private double _value;
        private Color _draftColor;
        private bool _updating;

        public Color SelectedColor
        {
            get => (Color)GetValue(SelectedColorProperty);
            set => SetValue(SelectedColorProperty, value);
        }

        public ColorPicker()
        {
            InitializeComponent();
        }

        private void OpenPicker(object sender, RoutedEventArgs e)
        {
            if (PalettePopup.IsOpen)
            {
                PalettePopup.IsOpen = false;
                return;
            }

            SetDraft(SelectedColor);
            PalettePopup.IsOpen = true;
        }

        private void SetDraft(Color color)
        {
            var hsv = new HSV(new ColorModel(color.R, color.G, color.B));
            _hue = hsv.Hue;
            _saturation = hsv.Saturation;
            _value = hsv.Value;
            UpdateDraft(true);
        }

        private void UpdateDraft(bool updateHex)
        {
            if (_updating || ColorArea == null || HexInput == null || ApplyButton == null)
                return;

            _updating = true;
            try
            {
                var rgb = new HSV(_hue, _saturation, _value).ToRGBTuple();
                _draftColor = Color.FromRgb(rgb.Item1, rgb.Item2, rgb.Item3);
                var hueRgb = new HSV(_hue, 1, 1).ToRGBTuple();
                ColorArea.Background = new SolidColorBrush(Color.FromRgb(hueRgb.Item1, hueRgb.Item2, hueRgb.Item3));
                DraftSwatch.Background = new SolidColorBrush(_draftColor);
                HueSlider.Value = _hue;
                UpdateMarker();
                if (updateHex)
                    HexInput.Text = $"#{_draftColor.R:X2}{_draftColor.G:X2}{_draftColor.B:X2}";

                ApplyButton.IsEnabled = true;
            }
            finally
            {
                _updating = false;
            }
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
            UpdateDraft(true);
        }

        private void ReadColorArea(Point point)
        {
            if (ColorArea.ActualWidth <= 0 || ColorArea.ActualHeight <= 0)
                return;

            _saturation = Math.Max(0, Math.Min(1, point.X / ColorArea.ActualWidth));
            _value = 1 - Math.Max(0, Math.Min(1, point.Y / ColorArea.ActualHeight));
            UpdateDraft(true);
        }

        private void OnColorAreaDown(object sender, MouseButtonEventArgs e)
        {
            ColorArea.CaptureMouse();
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
            if (_updating || ApplyButton == null)
                return;

            string text = HexInput.Text.Trim().TrimStart('#');
            bool valid = text.Length == 6 && uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _);
            ApplyButton.IsEnabled = valid;
            if (!valid)
                return;

            uint rgb = uint.Parse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var hsv = new HSV(new ColorModel((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
            _hue = hsv.Hue;
            _saturation = hsv.Saturation;
            _value = hsv.Value;
            UpdateDraft(false);
        }

        private void RandomColor(object sender, RoutedEventArgs e)
        {
            _hue = Random.NextDouble() * 360;
            _saturation = 0.65 + Random.NextDouble() * 0.35;
            _value = 0.75 + Random.NextDouble() * 0.25;
            UpdateDraft(true);
        }

        private void ApplyColor(object sender, RoutedEventArgs e)
        {
            SetCurrentValue(SelectedColorProperty, _draftColor);
            PalettePopup.IsOpen = false;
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
