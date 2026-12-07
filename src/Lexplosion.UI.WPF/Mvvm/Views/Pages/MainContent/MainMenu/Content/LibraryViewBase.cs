using Lexplosion.UI.WPF.Extensions;
using Lexplosion.UI.WPF.Controls;
using Lexplosion.UI.WPF.Mvvm.ViewModels.MainContent.MainMenu;
using System;
using System.Linq;
using Lexplosion.Logic.Management.Instances;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Lexplosion.UI.WPF.Mvvm.Models.Mvvm.InstanceModel;
using System.Windows.Media;
using System.Collections.Specialized;
using System.ComponentModel;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Animations;

namespace Lexplosion.UI.WPF.Mvvm.Views.Pages.MainContent.MainMenu
{
	/// <summary>
	/// Логика взаимодействия для LibraryView.xaml
	/// </summary>
	public class LibraryViewBase : UserControl
	{
		LibraryViewModel _viewModel;
		static int posIndex = 0;
        private INotifyCollectionChanged _observedInstances;
        private bool _scrollRestored;

        private ListBox _instanceList;
        private BackTop _backTopButton;
        private FrameworkElement _dragDropField;
        private InstanceModelBase? _draggedInstance;
        private Point _dragStart;
        private bool _isDragging;
        private InstancesGroup? _dragGroup;
        private LibraryDragScrollController? _dragScroll;
        private bool _dragInvalidated;
        private LibraryDragPreview? _dragPreview;
        private RadioButton? _groupDropTarget;
        private bool _dragCancelledByEscape;
        private DisintegrationEffect? _deletionEffect;

        /// <summary>
        /// Connects the named parts of either library presentation to the shared behavior.
        /// </summary>
        protected void InitializeLibraryView(ListBox instanceList, BackTop backTopButton, FrameworkElement dragDropField)
        {
            _instanceList = instanceList;
            _dragScroll = new LibraryDragScrollController(instanceList, UpdateDragScrollPreview);
            _backTopButton = backTopButton;
            _dragDropField = dragDropField;
            _instanceList.AllowDrop = true;
            _instanceList.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(OnInstanceDragStart), true);
            _instanceList.AddHandler(UIElement.PreviewMouseMoveEvent, new MouseEventHandler(OnInstanceDragMove), true);
            _instanceList.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler(OnInstanceDragEnd), true);
            _instanceList.AddHandler(UIElement.PreviewDragOverEvent, new DragEventHandler(OnInstanceDragOver), true);
            _instanceList.PreviewDrop += OnInstanceDrop;
            _instanceList.PreviewDragLeave += OnInstanceDragLeave;
            _instanceList.QueryContinueDrag += OnQueryContinueInstanceDrag;
            _instanceList.PreviewMouseWheel += OnInstanceDragWheel;
			DataContextChanged += OnDataContextChanged;
            Loaded += (sender, args) => AttachModel(DataContext as LibraryViewModel);
            Unloaded += (sender, args) => AttachModel(null);
            IsVisibleChanged += OnVisibilityChanged;
			_instanceList.Loaded += OnInstanceListLoaded;
		}

		private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
		{
            _scrollRestored = false;
            if (IsLoaded)
                AttachModel(e.NewValue as LibraryViewModel);
		}

        /// <summary>
        /// A detached library view must not be retained by its model or receive collection updates.
        /// </summary>
        private void AttachModel(LibraryViewModel model)
        {
            if (ReferenceEquals(_viewModel, model))
                return;

            InvalidateDrag();
            ClearDeletionEffect();

            if (_viewModel != null)
            {
                InstanceModelBase.GlobalDeletingEvent -= OnInstanceDeleting;
                _viewModel.InstanceProfileOpened -= OnInstanceProfileOpened;
                _viewModel.Model.PropertyChanged -= OnModelPropertyChanged;
            }

            _viewModel = model;
            ObserveInstances(_viewModel?.Model.InstanceController.Instances as INotifyCollectionChanged);

            if (_viewModel != null)
            {
                InstanceModelBase.GlobalDeletingEvent += OnInstanceDeleting;
                _viewModel.InstanceProfileOpened += OnInstanceProfileOpened;
                _viewModel.Model.PropertyChanged += OnModelPropertyChanged;
            }

        }

        /// <summary>
        /// Keeps the collection subscription paired when the model or selected group changes.
        /// </summary>
        private void ObserveInstances(INotifyCollectionChanged? instances)
        {
            if (ReferenceEquals(_observedInstances, instances))
                return;

            if (_observedInstances != null)
                _observedInstances.CollectionChanged -= OnInstanceListChanged;

            _observedInstances = instances;
            if (_observedInstances != null)
                _observedInstances.CollectionChanged += OnInstanceListChanged;
        }

        private void OnModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(_viewModel.Model.SelectedGroup))
            {
                InvalidateDrag();
                ClearDeletionEffect();
                posIndex = 0;
                ObserveInstances(_viewModel.Model.InstanceController.Instances as INotifyCollectionChanged);

                _instanceList.FindVisualDescendant<ScrollViewer>()?.ScrollToTop();
            }
        }

        private void OnVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
#if DEBUG
            using var trace = UiDebugTrace.Measure(IsVisible ? "library.activate" : "library.deactivate", 0);
#endif
            if (!IsVisible)
            {
                InvalidateDrag();
                ClearDeletionEffect();
            }

            if (!IsLoaded || !IsVisible || (_scrollRestored && _viewModel?.IsScrollToEnd != true))
                return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (IsLoaded && IsVisible)
                    OnInstanceListLoaded(_instanceList, null);
            }), DispatcherPriority.Background);
        }

        private void OnInstanceDeleting(InstanceModelBase instance)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.Invoke(() => OnInstanceDeleting(instance));
                return;
            }

            if (!IsLoaded || !IsVisible || !AnimationPreferences.Enabled || _isDragging)
                return;

            if (_instanceList.ItemContainerGenerator.ContainerFromItem(instance) is not ListBoxItem card)
                return;

            var viewport = _instanceList.FindVisualDescendant<ScrollViewer>();
            if (viewport == null || !viewport.IsAncestorOf(card))
                return;

            var bounds = new Rect(card.TranslatePoint(new Point(), viewport), card.RenderSize);
            if (!new Rect(viewport.RenderSize).IntersectsWith(bounds))
                return;

            ClearDeletionEffect();
            var effect = DisintegrationEffect.TryStart(card, viewport);
            if (effect == null)
                return;

            _deletionEffect = effect;
            instance.DeletionAnimation = effect.Completion;
            instance.DeletionAnimationCleanup = () =>
            {
                if (ReferenceEquals(_deletionEffect, effect))
                    ClearDeletionEffect();
            };
        }

        private void ClearDeletionEffect()
        {
            var effect = _deletionEffect;
            _deletionEffect = null;
            effect?.Dispose();
        }

        private void OnInstanceProfileOpened(InstanceModelBase model)
        {
            RememberScrollPosition();
        }

        /// <summary>
        /// Transfers the visible list position when switching library presentations.
        /// </summary>
        internal void RememberScrollPosition()
        {
            if (!IsVisible || _instanceList == null)
                return;

            int index = GetFirstVisibleItemIndex();
            if (index >= 0)
                posIndex = index;
        }

        private void OnInstanceListChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
			if (IsVisible && e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Add)
			{
                var scrollViewer = _instanceList.FindVisualDescendant<ScrollViewer>();
                if (scrollViewer != null)
                {
                    scrollViewer.ScrollToBottom();
                }
            }
        }


        /// <summary>
        /// The wide layout may prepend a collage to the instance collection.
        /// Saved scroll indices always refer to instances, not visual headers.
        /// </summary>
        private int InstanceIndexOffset => _instanceList.Items.Count > 0 && _instanceList.Items[0] is FavoriteInstancesView ? 1 : 0;

		private int GetFirstVisibleItemIndex()
		{
#if DEBUG
            using (UiDebugTrace.Measure("library.visible-index.scan", 3))
#endif
            {
			var scrollViewer = _instanceList.FindVisualDescendant<ScrollViewer>();
			if (scrollViewer == null) return -1;

			// Получаем первый видимый элемент
			for (int i = 0; i < _instanceList.Items.Count; i++)
			{
				var container = _instanceList.ItemContainerGenerator.ContainerFromIndex(i) as FrameworkElement;
				if (container != null && scrollViewer.IsAncestorOf(container) && container.TransformToVisual(scrollViewer).Transform(new Point(0, 0)).Y >= 0)
				{
					return Math.Max(0, i - InstanceIndexOffset);
				}
			}

			return -1; // Если ничего не найдено
            }
		}

		private void OnInstanceListLoaded(object sender, System.Windows.RoutedEventArgs e)
		{
#if DEBUG
            using var trace = UiDebugTrace.Measure("library.items-loaded", 3);
#endif
            if (!IsVisible)
                return;

			if (_instanceList.Items.Count > 0)
			{
				if (_viewModel != null)
				{
					if (_viewModel.IsScrollToEnd)
					{
                        _viewModel.IsScrollToEnd = false;
                        _scrollRestored = true;
						var lastItem = _instanceList.Items[_instanceList.Items.Count - 1];
						_instanceList.ScrollIntoView(lastItem);
						return;
					}
				}

                if (_scrollRestored)
                    return;

                _scrollRestored = true;

                int index = posIndex + InstanceIndexOffset;
				if (posIndex > 0 && index < _instanceList.Items.Count)
				{
					var item = _instanceList.Items[Math.Min(index + 2, _instanceList.Items.Count - 1)];
					_instanceList.ScrollIntoView(item);

					// Ожидание рендеринга элемента
					_instanceList.Dispatcher.BeginInvoke(new Action(() =>
					{
						var container = _instanceList.ItemContainerGenerator.ContainerFromIndex(index) as FrameworkElement;
						if (container != null)
						{
							container.BringIntoView();
						}
					}), DispatcherPriority.Render);
				}
			}
		}

		protected void ListBox_ScrollChanged(object sender, ScrollChangedEventArgs e)
		{
            // The collage has its own horizontal ScrollViewer. BackTop must
            // always target the main ListBox rather than a nested scroller.
            var scrollViewer = _instanceList.FindVisualDescendant<ScrollViewer>();
            if (ReferenceEquals(e.OriginalSource, scrollViewer) && scrollViewer != null)
            {
                if (!ReferenceEquals(_backTopButton.TargetScroll, scrollViewer))
                    _backTopButton.TargetScroll = scrollViewer;

                if (FindName("LibraryScrollFade") is Border fade)
                    fade.Opacity = Math.Min(1, Math.Max(0, scrollViewer.VerticalOffset / fade.Height));
            }

            if (_isDragging && !_dragInvalidated)
                _dragScroll?.OnScrollChanged(e);
		}


		protected void Grid_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            _viewModel?.Model.ChangeOpenStateGroupDrawer(false);
        }

        private void CloseContextMenuWhenButtonClicked() 
		{
			(Resources["GroupItemContextMenu"] as ContextMenu).IsOpen = false;
        }


        protected void Remove_Click(object sender, RoutedEventArgs e)
        {
			CloseContextMenuWhenButtonClicked();
        }
		
		protected void Edit_Click(object sender, RoutedEventArgs e)
        {
            CloseContextMenuWhenButtonClicked();
        }

        /// <summary>
        /// Records only actual library cards, excluding headers and favorite shortcuts.
        /// </summary>
        private InstanceModelBase? GetInstanceAt(object source)
        {
            if (source is not DependencyObject element)
                return null;

            return (ItemsControl.ContainerFromElement(_instanceList, element) as ListBoxItem)?.DataContext as InstanceModelBase;
        }

        private void UpdateDragScrollPreview(bool showGap)
        {
            if (!_dragInvalidated && _dragScroll != null)
                _dragPreview?.Update(_dragScroll.Position, showGap);
        }

        private void OnInstanceDragStart(object sender, MouseButtonEventArgs e)
        {
            if (_isDragging)
                return;

            ClearDragPreview();
            _draggedInstance = null;
            if (_viewModel?.Model.CanReorderInstances != true)
                return;

            if (e.OriginalSource is DependencyObject origin &&
                ItemsControl.ContainerFromElement(_instanceList, origin) is ListBoxItem container &&
                container.Content is FavoriteInstancesView)
                return;

            _draggedInstance = GetInstanceAt(e.OriginalSource);
            _dragStart = e.GetPosition(_instanceList);
            _dragGroup = _viewModel?.Model.SelectedGroup;

            // Interactive controls keep their own click and drag behavior.
            for (var element = e.OriginalSource as DependencyObject; element is Visual; element = VisualTreeHelper.GetParent(element))
            {
                if (element is ListBoxItem)
                    break;

                if (element is System.Windows.Controls.Primitives.ButtonBase || element is System.Windows.Controls.Primitives.ScrollBar || element is TextBox)
                {
                    _draggedInstance = null;
                    break;
                }
            }
        }

        private void OnInstanceDragEnd(object sender, MouseButtonEventArgs e)
        {
            if (!_isDragging)
                _draggedInstance = null;
        }

        private void OnQueryContinueInstanceDrag(object sender, QueryContinueDragEventArgs e)
        {
            if (!_isDragging)
                return;

            if (e.EscapePressed)
            {
                _dragCancelledByEscape = true;
                e.Action = DragAction.Cancel;
                e.Handled = true;
                return;
            }

            if (_dragInvalidated || !IsLoaded || !IsVisible || !CanReorderCurrentGroup())
            {
                e.Action = DragAction.Cancel;
                e.Handled = true;
            }
        }

        private void OnInstanceDragMove(object sender, MouseEventArgs e)
        {
            if (_isDragging || _dragScroll == null || _draggedInstance == null || e.LeftButton != MouseButtonState.Pressed || !CanReorderCurrentGroup())
                return;

            var position = e.GetPosition(_instanceList);
            if (Math.Abs(position.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(position.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
                return;

            var instance = _draggedInstance;
            var group = _dragGroup;
            _dragCancelledByEscape = false;
            _dragInvalidated = false;
            _isDragging = true;
            var scrollViewer = _instanceList.FindVisualDescendant<ScrollViewer>();
            double initialOffset = scrollViewer?.VerticalOffset ?? 0;
            var result = DragDropEffects.None;
            bool completed = false;
            try
            {
                _dragScroll.Start(scrollViewer, position);
                _dragPreview = LibraryDragPreview.Create(_instanceList, instance, _dragStart);
                _dragPreview?.Update(position);
                using var wheel = new LibraryDragWheel(_dragScroll.QueueWheel);
                result = DragDrop.DoDragDrop(_instanceList, new DataObject(typeof(InstanceModelBase), instance), DragDropEffects.Move | DragDropEffects.Copy);
                completed = true;
            }
            finally
            {
                _dragScroll.Stop();
                ClearGroupDropTarget();
                _isDragging = false;
                _draggedInstance = null;
                _dragGroup = null;

                bool returnToSource = completed && !_dragInvalidated && result == DragDropEffects.None && _dragCancelledByEscape &&
                    IsLoaded && IsVisible && _viewModel != null && ReferenceEquals(group, _viewModel.Model.SelectedGroup) &&
                    _instanceList.Items.Contains(instance);
                _dragCancelledByEscape = false;

                if (returnToSource && scrollViewer != null && Math.Abs(scrollViewer.VerticalOffset - initialOffset) > 0.1)
                {
                    ReturnToDragSource(scrollViewer, initialOffset, instance);
                }
                else if (completed && !_dragInvalidated && IsLoaded && IsVisible)
                {
                    SettleDragPreview(result == DragDropEffects.Move);
                }
                else
                {
                    ClearDragPreview();
                }
            }
        }

        /// <summary>
        /// Restores the original viewport asynchronously before landing the
        /// floating card. No synchronous layout pass is needed on Escape.
        /// </summary>
        private void ReturnToDragSource(ScrollViewer viewer, double offset, InstanceModelBase instance)
        {
            var preview = _dragPreview;
            preview?.PrepareDrop();
            _dragScroll?.ReturnTo(viewer, offset, instance, () =>
            {
                if (preview != null && ReferenceEquals(_dragPreview, preview) && IsLoaded && IsVisible)
                    SettleDragPreview(false);
            });
        }

        private void SettleDragPreview(bool moved)
        {
            var preview = _dragPreview;
            if (preview == null)
                return;

            preview.Settle(moved, () =>
            {
                if (ReferenceEquals(_dragPreview, preview))
                    ClearDragPreview();
            });
        }

        private void OnInstanceDragOver(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(typeof(InstanceModelBase)))
                return;

            e.Handled = true;
            e.Effects = DragDropEffects.None;
            if (_dragScroll == null || !CanHandleInstanceDrag(e))
                return;

            ClearGroupDropTarget();
            _dragScroll.Position = e.GetPosition(_instanceList);
            _dragScroll.IsOverList = new Rect(_instanceList.RenderSize).Contains(_dragScroll.Position);
            var target = _dragPreview != null ? _dragPreview.Update(_dragScroll.Position, showInsertionGap: !_dragScroll.IsScrolling) : GetInstanceAt(e.OriginalSource);
            e.Effects = _isDragging && ReferenceEquals(_dragGroup, _viewModel?.Model.SelectedGroup) && target != null && !ReferenceEquals(target, _draggedInstance)
                ? DragDropEffects.Move
                : DragDropEffects.None;
        }

        private void OnInstanceDragLeave(object sender, DragEventArgs e)
        {
            if (!_isDragging || _dragInvalidated || _dragScroll == null)
                return;

            // Moving between item containers also raises DragLeave.
            // Only leaving the actual list should stop edge scrolling.
            _dragScroll.IsOverList = new Rect(_instanceList.RenderSize).Contains(e.GetPosition(_instanceList));
        }

        private void OnInstanceDragWheel(object sender, MouseWheelEventArgs e)
        {
            if (_dragScroll?.QueueWheel(e.Delta) == true)
                e.Handled = true;
        }

        private void OnInstanceDrop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(typeof(InstanceModelBase)))
                return;

            e.Handled = true;
            e.Effects = DragDropEffects.None;

            if (_dragScroll == null || _draggedInstance == null || !CanHandleInstanceDrag(e))
                return;

            var target = _dragPreview != null ? _dragPreview.Update(e.GetPosition(_instanceList), showInsertionGap: !_dragScroll.IsScrolling) : GetInstanceAt(e.OriginalSource);
            if (target == null || ReferenceEquals(target, _draggedInstance))
                return;

            _dragScroll.IsOverList = false;
            _dragPreview?.PrepareDrop(moving: true);
            if (_viewModel.Model.InstanceController.Insert(_draggedInstance, target))
                e.Effects = DragDropEffects.Move;
        }

        /// <summary>
        /// Reordering remains valid only while the original group is selected and unfiltered.
        /// </summary>
        private bool CanReorderCurrentGroup()
        {
            return _viewModel?.Model.CanReorderInstances == true && ReferenceEquals(_dragGroup, _viewModel.Model.SelectedGroup);
        }

        /// <summary>
        /// Validates the active drag against the current group and its original payload.
        /// </summary>
        private bool CanHandleInstanceDrag(DragEventArgs e)
        {
            return _isDragging && !_dragInvalidated && CanReorderCurrentGroup() &&
                ReferenceEquals(e.Data.GetData(typeof(InstanceModelBase)), _draggedInstance);
        }

        /// <summary>
        /// Group targets are available only in the wide library presentation.
        /// Adding membership never removes the instance from its original group.
        /// </summary>
        private bool CanDropIntoGroup(RadioButton button, DragEventArgs e)
        {
            return _draggedInstance != null && e.Data.GetDataPresent(typeof(InstanceModelBase)) &&
                CanHandleInstanceDrag(e) &&
                button.DataContext is InstancesGroup group && !group.IsDefaultGroup &&
                !group.Clients.Contains(_draggedInstance.InstanceClient);
        }

        protected void Group_DragOver(object sender, DragEventArgs e)
        {
            if (!_isDragging || _dragInvalidated || _dragScroll == null || !e.Data.GetDataPresent(typeof(InstanceModelBase)))
                return;

            _dragScroll.IsOverList = false;
            _dragPreview?.Update(e.GetPosition(_instanceList));
            var button = (RadioButton)sender;
            bool allowed = CanDropIntoGroup(button, e);

            if (!ReferenceEquals(_groupDropTarget, button) || !allowed)
                ClearGroupDropTarget();

            if (allowed)
            {
                _groupDropTarget = button;
                button.Tag = "DropTarget";
            }

            e.Effects = allowed ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        protected void Group_DragLeave(object sender, DragEventArgs e)
        {
            var button = (RadioButton)sender;
            if (ReferenceEquals(_groupDropTarget, button) && !new Rect(button.RenderSize).Contains(e.GetPosition(button)))
                ClearGroupDropTarget();
        }

        protected void Group_Drop(object sender, DragEventArgs e)
        {
            if (!_isDragging || _dragInvalidated || !e.Data.GetDataPresent(typeof(InstanceModelBase)))
                return;

            var button = (RadioButton)sender;
            e.Handled = true;
            e.Effects = DragDropEffects.None;
            ClearGroupDropTarget();

            if (_draggedInstance == null || !CanDropIntoGroup(button, e))
                return;

            var group = (InstancesGroup)button.DataContext;
            group.AddIfNotExists(_draggedInstance.InstanceClient);
            group.SaveGroupInfo();
            e.Effects = DragDropEffects.Copy;
        }

        private void ClearGroupDropTarget()
        {
            if (_groupDropTarget == null)
                return;

            _groupDropTarget.ClearValue(FrameworkElement.TagProperty);
            _groupDropTarget = null;
        }

        /// <summary>
        /// Invalidates the current OLE drag before releasing visual state.
        /// </summary>
        private void InvalidateDrag()
        {
            _dragInvalidated = true;
            _dragScroll?.Stop();
            ClearGroupDropTarget();
            ClearDragPreview();
            if (!_isDragging)
                _draggedInstance = null;
        }

        /// <summary>
        /// Detaches the preview before restoring containers to prevent reentrant scroll updates.
        /// </summary>
        private void ClearDragPreview()
        {
            var preview = _dragPreview;
            _dragPreview = null;
            _dragScroll?.StopReturn();
            preview?.Dispose();
        }

        protected void Grid_DragEnter(object sender, System.Windows.DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
                _dragDropField.Visibility = System.Windows.Visibility.Visible;
        }

        protected void DragDropField_DragLeave(object sender, System.Windows.DragEventArgs e)
        {
            _dragDropField.Visibility = System.Windows.Visibility.Collapsed;
        }

        protected void DragDropField_Drop(object sender, System.Windows.DragEventArgs e)
        {
            var fe = sender as FrameworkElement;

            fe.Visibility = System.Windows.Visibility.Collapsed;
        }
    }
}
