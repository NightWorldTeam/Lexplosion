using Lexplosion.UI.WPF.Core.Objects;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;

namespace Lexplosion.UI.WPF.Core
{
    public abstract class ContentLayoutViewModelBase : ViewModelBase
    {
        private readonly HashSet<TabItemModel> _subscribedTabs = new();

        #region Properties


        protected ObservableCollection<TabItemModel> _tabs = new ObservableCollection<TabItemModel>();
        public IEnumerable<TabItemModel> Tabs { get => _tabs; }

        protected int Count { get => _tabs.Count; }

        private string _headerKey;
        public string HeaderKey
        {
            get => _headerKey;
            set => RaiseAndSetIfChanged(ref _headerKey, value);
        }

        private TabItemModel? _selectedItem;
        public TabItemModel? SelectedItem
        {
            get => _selectedItem;
            set => RaiseAndSetIfChanged(ref _selectedItem, value);
        }


        #endregion Properties


        #region Public & Protected Methods


        protected void AddTabItem(TabItemModel tabItemModel)
        {
            _tabs.Add(tabItemModel);
        }

        public TabItemModel GetByTypeOfContent(Type type) 
        {
            return _tabs.FirstOrDefault(t => t.Content.GetType() == type);
        }

        public ContentLayoutViewModelBase()
        {
            _tabs.CollectionChanged += OnTabsChanged;
        }

        /// <summary>
        /// Keeps exactly one selection subscription per current tab, including
        /// collection resets which do not report removed items.
        /// </summary>
        private void OnTabsChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            foreach (var tab in _subscribedTabs.Except(_tabs).ToArray())
            {
                tab.SelectedChanged -= OnSelectedItemChanged;
                _subscribedTabs.Remove(tab);
            }

            if (SelectedItem != null && !_tabs.Contains(SelectedItem))
                SelectedItem = null;

            foreach (var tab in _tabs)
            {
                if (!_subscribedTabs.Add(tab))
                    continue;

                tab.SelectedChanged += OnSelectedItemChanged;
                if (tab.IsSelected)
                    OnSelectedItemChanged(tab);
            }
        }

        protected void OnSelectedItemChanged(TabItemModel tabItemModel, bool state = true)
        {
            if (state)
                SelectedItem = tabItemModel;
        }


        #endregion 
    }
}
