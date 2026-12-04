using Lexplosion.Core.Extensions;
using Lexplosion.UI.WPF.Core.ViewModel;
using System;
using System.Windows.Media;

namespace Lexplosion.UI.WPF.Core.Objects
{
    public class ActivityColor : ObservableObject
    {
        public event Action<ActivityColor, bool> SelectedEvent = null;

        public SolidColorBrush Brush { get; }

        private bool _isSelected = false;
        public bool IsSelected
        {
            get => _isSelected; set
            {
                if (_isSelected == value)
                    return;

                _isSelected = value;
                OnIsSelectedChanged();
            }
        }


        #region Constructors


        public ActivityColor(SolidColorBrush brush, bool isSelected = false) : this(isSelected)
        {
            Brush = brush;
        }

        public ActivityColor(Color color, bool isSelected) : this(isSelected) 
        {
            Brush = new SolidColorBrush(color);
        }

        public ActivityColor(string hexColor, bool isSelected = false) : this(isSelected)
        {
            hexColor = hexColor.Contains("#") ? hexColor : $"#{hexColor}";

            Brush = (SolidColorBrush)new BrushConverter().ConvertFrom(hexColor);
        }

        protected ActivityColor(bool isSelected = false)
        {
            IsSelected = isSelected;
        }


        #endregion Constructors


        private void OnIsSelectedChanged()
        {
            SelectedEvent?.Invoke(this, IsSelected);
            OnPropertyChanged();
        }

        public static bool TryCreateColor(string value, out ActivityColor? color) 
        {
            color = null;
            if (string.IsNullOrWhiteSpace(value))
                return false;

            try
            {
                string input = value.Trim();
                if (input.IsHexColor() && !input.StartsWith("#", StringComparison.Ordinal))
                    input = "#" + input;

                if (new BrushConverter().ConvertFrom(input) is not SolidColorBrush brush)
                    return false;

                color = new ActivityColor(Color.FromRgb(brush.Color.R, brush.Color.G, brush.Color.B), false);
                return true;
            }
            catch
            {
                return false;
            }
        } 
    }
}
