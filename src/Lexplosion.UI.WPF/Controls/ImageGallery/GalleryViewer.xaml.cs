using Lexplosion.UI.WPF.Core;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Lexplosion.UI.WPF.Controls
{
    /// <summary>
    /// Presents the application's gallery state without requiring window-specific
    /// image loading or navigation logic.
    /// </summary>
    public partial class GalleryViewer : UserControl
    {
        private IInputElement _previousFocus;
        private Window _owner;
        private Gallery Gallery => DataContext as Gallery;

        public GalleryViewer()
        {
            InitializeComponent();
            IsVisibleChanged += OnVisibilityChanged;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (IsVisible)
                AttachKeyboard();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            DetachKeyboard();
            _previousFocus = null;
        }

        private void AttachKeyboard()
        {
            var owner = Window.GetWindow(this);
            if (owner == null || ReferenceEquals(_owner, owner))
                return;

            DetachKeyboard();
            _owner = owner;
            _owner.PreviewKeyDown += OnPreviewKeyDown;
        }

        private void DetachKeyboard()
        {
            if (_owner == null)
                return;

            _owner.PreviewKeyDown -= OnPreviewKeyDown;
            _owner = null;
        }

        private void OnVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (IsVisible)
            {
                AttachKeyboard();
                _previousFocus = Keyboard.FocusedElement;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (IsVisible)
                        Keyboard.Focus(this);
                }), DispatcherPriority.Input);
            }
            else
            {
                DetachKeyboard();
                var previous = _previousFocus;
                _previousFocus = null;
                if (previous is UIElement element && element.IsVisible && element.IsEnabled)
                    Keyboard.Focus(previous);
            }
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (!IsVisible)
                return;

            switch (e.Key)
            {
                case Key.Left:
                    Gallery?.Prev();
                    break;
                case Key.Right:
                    Gallery?.Next();
                    break;
                case Key.Escape:
                    Gallery?.CloseImage();
                    break;
                default:
                    return;
            }

            e.Handled = true;
        }

        private void OnPrevClicked(object sender, RoutedEventArgs e)
        {
            Gallery?.Prev();
        }

        private void OnNextClicked(object sender, RoutedEventArgs e)
        {
            Gallery?.Next();
        }

        private void OnCloseClicked(object sender, RoutedEventArgs e)
        {
            Gallery?.CloseImage();
        }

        private void OnBackdropClicked(object sender, MouseButtonEventArgs e)
        {
            Gallery?.CloseImage();
            e.Handled = true;
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            e.Handled = true;
        }
    }
}
