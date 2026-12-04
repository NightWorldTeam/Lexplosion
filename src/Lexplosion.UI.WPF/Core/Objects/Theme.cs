using Lexplosion.UI.WPF.Core.ViewModel;
using Lexplosion.UI.WPF.Core.Resources.Theme;
using System;
using System.Windows;
using System.Windows.Media;

namespace Lexplosion.UI.WPF.Core.Objects
{
    public class Theme : ObservableObject
    {
        public const string DefaultThemesResourcePath = "pack://application:,,,/Lexplosion;component/Resources/Themes/";

        public event Action<Theme, bool> SelectedEvent = null;

        private readonly ResourceDictionary _dictionary;


        #region Properties


        public string Name { get; private set; }
        public ResourceDictionary ResourceDictionary { get => _dictionary; }
        public Uri? DictionaryUri { get; private set; }
        public CustomThemeDefinition CustomDefinition { get; internal set; }
        internal string CustomThemePath { get; set; }

        // colors
        public SolidColorBrush PrimaryBrush { get; }
        public SolidColorBrush SecondaryBrush { get; }
        public SolidColorBrush SeparateBrush { get; }
        public Color DefaultActivityColor { get; }

        private SolidColorBrush _activityBrush = null;
        public SolidColorBrush ActivityBrush
        {
            get => _activityBrush; private set
            {
                _activityBrush = value;
                OnPropertyChanged();
            }
        }

        public bool IsPresetColor { get; private set; } = false;


        private bool _isSelected = false;
        public bool IsSelected
        {
            get => _isSelected; set
            {
                if (_isSelected == value)
                    return;

                _isSelected = value;
                OnSelectedChanged(value);
                OnPropertyChanged();
            }
        }

        private bool _isFavorite;
        public bool IsFavorite
        {
            get => _isFavorite; internal set
            {
                if (_isFavorite == value)
                    return;

                _isFavorite = value;
                OnPropertyChanged();
            }
        }

        public bool HasChangeAnimation { get; set; } = true;


        #endregion Properties


        #region Constructors


        public Theme(string name, string fileName) : this(new() { Source = new Uri(DefaultThemesResourcePath + fileName) })
        {
            Name = name;
            DictionaryUri = new Uri(DefaultThemesResourcePath + fileName);


        }

        public Theme(ResourceDictionary dictionary)
        {
            _dictionary = dictionary;
            Name = dictionary["__Name"] as string;
            ThemeResources.ApplyPalette(dictionary);

            PrimaryBrush = (SolidColorBrush)dictionary["PrimarySolidColorBrush"];
            SecondaryBrush = (SolidColorBrush)dictionary["SecondarySolidColorBrush"];
            SeparateBrush = (SolidColorBrush)dictionary["SeparateSolidColorBrush"];
            DefaultActivityColor = (Color)dictionary["ActivityColor"];

            if (!IsPresetColor)
            {
                ActivityBrush = (SolidColorBrush)dictionary["ActivitySolidColorBrush"];
            }
        }


        #endregion Constructors


        public void ChangeActivityBrush(SolidColorBrush brush)
        {
            if (IsPresetColor)
                return;

            ActivityBrush = brush;
        }


        #region Private Methods


        private void OnSelectedChanged(bool val)
        {
            SelectedEvent?.Invoke(this, val);
        }


        #endregion Private Methods
    }
}
