using Lexplosion.UI.WPF.Core.ViewModel;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Lexplosion.UI.WPF.Core
{
    public class Gallery : ObservableObject
    {
        public event Action StateChanged;

        private List<object> _imageSources = new();
        private int _imageSourceIndex = -1;

        public IReadOnlyCollection<object> ImageSources => _imageSources.AsReadOnly();
        public object SelectedImageSource { get; private set; }
        public bool HasNext => _imageSourceIndex >= 0 && _imageSourceIndex < _imageSources.Count - 1;
        public bool HasPrev => _imageSourceIndex > 0;
        public bool HasSelectedImage => SelectedImageSource != null;
        public int ImageCount => _imageSourceIndex >= 0 || !HasSelectedImage ? _imageSources.Count : 1;
        public int SelectedImageNumber => _imageSourceIndex >= 0 ? _imageSourceIndex + 1 : HasSelectedImage ? 1 : 0;

        public void CloseImage()
        {
            ChangeContext(Array.Empty<object>());
        }

        public void ChangeContext(IEnumerable<object> imageSources)
        {
            _imageSources = imageSources?.Where(source => source != null).ToList() ?? new List<object>();
            _imageSourceIndex = -1;
            SelectedImageSource = null;
            UpdateState();
        }

        /// <summary>
        /// Replaces the gallery and opens the selected image with one notification.
        /// </summary>
        public void ChangeContext(IEnumerable<object> imageSources, object initialImage)
        {
            _imageSources = new List<object>(imageSources);
            SelectImage(initialImage);
        }

        public void SelectImage(object imageSource)
        {
            _imageSourceIndex = _imageSources.FindIndex(source => ReferenceEquals(source, imageSource));
            if (_imageSourceIndex < 0)
                _imageSourceIndex = _imageSources.FindIndex(source => ImagesEqual(source, imageSource));
            SelectedImageSource = _imageSourceIndex >= 0 ? _imageSources[_imageSourceIndex] : imageSource;
            UpdateState();
        }

        public void Next()
        {
            if (!HasNext)
                return;

            SelectedImageSource = _imageSources[++_imageSourceIndex];
            UpdateState();
        }

        public void Prev()
        {
            if (!HasPrev)
                return;

            SelectedImageSource = _imageSources[--_imageSourceIndex];
            UpdateState();
        }

        private void UpdateState()
        {
            OnPropertyChanged(null);
            StateChanged?.Invoke();
        }

        private static bool ImagesEqual(object left, object right)
        {
            if (Equals(left, right))
                return true;

            return left is IEnumerable<byte> first && right is IEnumerable<byte> second && first.SequenceEqual(second);
        }
    }
}
