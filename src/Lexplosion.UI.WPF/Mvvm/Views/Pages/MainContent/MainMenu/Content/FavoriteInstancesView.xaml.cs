using Lexplosion.UI.WPF.Mvvm.Models.Mvvm.InstanceModel;
using Lexplosion.UI.WPF.Mvvm.ViewModels.MainContent.MainMenu;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Lexplosion.UI.WPF.Mvvm.Views.Pages.MainContent.MainMenu
{
    public partial class FavoriteInstancesView : UserControl
    {
        private InstanceModelBase? _source;
        private Point _start;
        private LibraryDragPreview? _preview;
        private bool _dragging;

        public FavoriteInstancesView()
        {
            InitializeComponent();
            FavoriteList.AddHandler(PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(OnDragStart), true);
            FavoriteList.AddHandler(PreviewMouseMoveEvent, new MouseEventHandler(OnDragMove), true);
            FavoriteList.AddHandler(PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler(OnDragEnd), true);
            FavoriteList.LostMouseCapture += OnLostMouseCapture;
            FavoriteList.PreviewKeyDown += OnPreviewKeyDown;
            Unloaded += (_, _) => CancelDrag();
            IsVisibleChanged += (_, _) =>
            {
                if (!IsVisible)
                    CancelDrag();
            };
        }

        private void OnDragStart(object sender, MouseButtonEventArgs e)
        {
            if (_dragging)
                return;

            ClearPreview();
            _source = null;

            for (var element = e.OriginalSource as DependencyObject; element is Visual; element = VisualTreeHelper.GetParent(element))
            {
                if (element is ButtonBase || element is ScrollBar || element is TextBox)
                    return;

                if (element is ListBoxItem card && ReferenceEquals(ItemsControl.ItemsControlFromItemContainer(card), FavoriteList))
                {
                    _source = card.DataContext as InstanceModelBase;
                    _start = e.GetPosition(FavoriteList);
                    return;
                }
            }
        }

        private void OnDragMove(object sender, MouseEventArgs e)
        {
            if (_source == null || e.LeftButton != MouseButtonState.Pressed)
                return;

            var position = e.GetPosition(FavoriteList);
            if (!_dragging)
            {
                if (Math.Abs(position.X - _start.X) < SystemParameters.MinimumHorizontalDragDistance)
                    return;

                _preview = LibraryDragPreview.Create(FavoriteList, _source, _start);
                if (_preview == null)
                    return;

                if (!FavoriteList.CaptureMouse())
                {
                    ClearPreview();
                    return;
                }

                _dragging = true;
            }

            e.Handled = true;
            _preview?.Update(position);
        }

        private void OnDragEnd(object sender, MouseButtonEventArgs e)
        {
            if (!_dragging)
            {
                _source = null;
                return;
            }

            e.Handled = true;
            bool moved = false;
            var position = e.GetPosition(FavoriteList);
            if (new Rect(FavoriteList.RenderSize).Contains(position) && _source != null &&
                DataContext is LibraryViewModel model)
            {
                var target = _preview?.Update(position);
                if (target != null && !ReferenceEquals(target, _source))
                {
                    _preview?.PrepareDrop(moving: true);
                    moved = model.Model.MoveFavorite(_source, target);
                }
            }

            FinishDrag(moved);
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_dragging && e.Key == Key.Escape)
            {
                e.Handled = true;
                FinishDrag(false);
            }
        }

        private void OnLostMouseCapture(object sender, MouseEventArgs e)
        {
            if (_dragging && !FavoriteList.IsMouseCaptured)
                FinishDrag(false);
        }

        /// <summary>
        /// Releases local mouse capture before handing the floating card to
        /// the shared landing animation.
        /// </summary>
        private void FinishDrag(bool moved)
        {
            ReleaseDrag();

            var preview = _preview;
            if (preview != null && IsLoaded && IsVisible)
            {
                preview.Settle(moved, () =>
                {
                    if (ReferenceEquals(_preview, preview))
                        ClearPreview();
                });
            }
            else
            {
                ClearPreview();
            }
        }

        private void CancelDrag()
        {
            ReleaseDrag();
            ClearPreview();
        }

        /// <summary>
        /// Clears drag state before releasing capture, which can raise LostMouseCapture.
        /// </summary>
        private void ReleaseDrag()
        {
            _dragging = false;
            _source = null;
            if (FavoriteList.IsMouseCaptured)
                FavoriteList.ReleaseMouseCapture();
        }

        private void ClearPreview()
        {
            var preview = _preview;
            _preview = null;
            preview?.Dispose();
        }
    }
}
