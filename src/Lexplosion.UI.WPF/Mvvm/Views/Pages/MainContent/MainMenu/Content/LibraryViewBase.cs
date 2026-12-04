using Lexplosion.UI.WPF.Extensions;
using Lexplosion.UI.WPF.Controls;
using Lexplosion.UI.WPF.Mvvm.ViewModels.MainContent.MainMenu;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Lexplosion.UI.WPF.Mvvm.Models.Mvvm.InstanceModel;
using System.Windows.Media;
using System.Collections.Specialized;
using System.ComponentModel;
#if DEBUG
using Lexplosion.UI.WPF.Core;
#endif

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

        /// <summary>
        /// Connects the named parts of either library presentation to the shared behavior.
        /// </summary>
        protected void InitializeLibraryView(ListBox instanceList, BackTop backTopButton, FrameworkElement dragDropField)
        {
            _instanceList = instanceList;
            _backTopButton = backTopButton;
            _dragDropField = dragDropField;
			DataContextChanged += OnDataContextChanged;
            Loaded += (sender, args) => AttachModel(DataContext as LibraryViewModel);
            Unloaded += (sender, args) => AttachModel(null);
            IsVisibleChanged += OnVisibilityChanged;
			_instanceList.Loaded += OnInstanceListLoaded;
			Runtime.DebugWrite("LibraryView ctor");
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

            if (_viewModel != null)
            {
                _viewModel.InstanceProfileOpened -= OnInstanceProfileOpened;
                _viewModel.Model.PropertyChanged -= OnModelPropertyChanged;
            }

            if (_observedInstances != null)
                _observedInstances.CollectionChanged -= OnInstanceListChanged;

            _viewModel = model;
            _observedInstances = _viewModel?.Model.InstanceController.Instances as INotifyCollectionChanged;

            if (_viewModel != null)
            {
                _viewModel.InstanceProfileOpened += OnInstanceProfileOpened;
                _viewModel.Model.PropertyChanged += OnModelPropertyChanged;
            }

            if (_observedInstances != null)
                _observedInstances.CollectionChanged += OnInstanceListChanged;
        }

        private void OnModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(_viewModel.Model.SelectedGroup))
            {
                posIndex = 0;
                if (_observedInstances != null)
                    _observedInstances.CollectionChanged -= OnInstanceListChanged;

                _observedInstances = _viewModel.Model.InstanceController.Instances as INotifyCollectionChanged;
                if (_observedInstances != null)
                    _observedInstances.CollectionChanged += OnInstanceListChanged;

                _instanceList.FindVisualDescendant<ScrollViewer>()?.ScrollToTop();
            }
        }

        private void OnVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!IsLoaded || !IsVisible || (_scrollRestored && _viewModel?.IsScrollToEnd != true))
                return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (IsLoaded && IsVisible)
                    OnInstanceListLoaded(_instanceList, null);
            }), DispatcherPriority.Background);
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

			Runtime.DebugWrite($"OnInstanceListLoaded", color: System.ConsoleColor.Red);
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
            if (ReferenceEquals(e.OriginalSource, scrollViewer) && !ReferenceEquals(_backTopButton.TargetScroll, scrollViewer))
                _backTopButton.TargetScroll = scrollViewer;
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

        protected void Grid_DragEnter(object sender, System.Windows.DragEventArgs e)
        {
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
