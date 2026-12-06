using Lexplosion.Logic.Management.Addons;
using Lexplosion.Logic.Management.Instances;
using Lexplosion.Logic.Objects;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Objects;
using Lexplosion.UI.WPF.Core.Objects.TranslatableObjects;
using Lexplosion.UI.WPF.Mvvm.Models.AddonsRepositories.Groups;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Lexplosion.UI.WPF.Mvvm.Models.AddonsRepositories
{
    public abstract class AddonsRepositoryModelBase : ViewModelBase
    {
        protected static readonly SimpleCategory AllCategory = new SimpleCategory()
        {
            Id = "-1",
            Name = "All",
            ClassId = string.Empty,
            ParentCategoryId = string.Empty
        };

        private bool _isInitialized;
        private bool _loadPending;
        private int _loadVersion;
        protected bool IsDisposed { get; private set; }

        protected BaseInstanceData _instanceData;
        protected readonly ProjectSource _projectSource;
        protected readonly AddonType _addonType;

        protected readonly ObservableCollection<CategoryWrapper> _categories = new();
        protected readonly ObservableCollection<IProjectCategory> _selectedCategories = new();
        protected ObservableCollection<InstanceAddon> _addonsList = new();
        protected ObservableCollection<CategoryGroup> _categoriesGroups = new();
        protected ObservableCollection<Core.Objects.Modloader> _modloaders = new();
        protected ObservableCollection<Core.Objects.Modloader> _selectedModloaders = new();


        protected bool _isClearFilters = false;


        #region Properties


        public abstract ReadOnlyCollection<int> PageSizes { get; }


        public IEnumerable<CategoryWrapper> Categories { get => _categories; }
        public IEnumerable<IProjectCategory> SelectedCategories { get => _selectedCategories; }
        public IEnumerable<InstanceAddon> AddonsList { get => _addonsList; }

        /// <summary>
        /// Keeps previous results out of the visual list while a new page is loading.
        /// </summary>
        public IEnumerable<InstanceAddon> VisibleAddonsList => IsLoading ? null : _addonsList;
        public IEnumerable<CategoryGroup> CategoriesGroups { get => _categoriesGroups; }
        public IEnumerable<Core.Objects.Modloader> Modloaders { get => _modloaders; }
        public IEnumerable<Core.Objects.Modloader> SelectedModloaders { get => _selectedModloaders; }


        public IEnumerable<SortByParamObject> SortByParams { get; protected set; }


        private bool _isModelSelected = false;
        public bool IsModelSelected
        {
            get => _isModelSelected;
            set
            {
                _isModelSelected = value;
                if (_isModelSelected && _isInitialized)
                    LoadContent();
            }
        }


        private uint _pageCount = 1;
        public uint PageCount
        {
            get => _pageCount; set
            {
                _pageCount = value;
                OnPropertyChanged();
            }
        }


        private string _searchFilter = string.Empty;
        public string SearchFilter
        {
            get => _searchFilter; set
            {
                if (_searchFilter == value)
                    return;

                _searchFilter = value;
                OnSearchFilterChanged();
            }
        }

        private short _selectedSortByIndex = 0;
        public short SelectedSortByIndex
        {
            get => _selectedSortByIndex; set
            {
                if (_selectedSortByIndex == value)
                    return;

                _selectedSortByIndex = value;
                OnSortByChanged();
            }
        }

        private int _pageSize = 10;
        public int PageSize
        {
            get => _pageSize; set
            {
                if (_pageSize == value)
                    return;

                _pageSize = value;
                OnPageSizeChanged();
            }
        }

        private uint _currentPageIndex;
        public uint CurrentPageIndex
        {
            get => _currentPageIndex; set
            {
                _currentPageIndex = value;
                OnPropertyChanged();
            }
        }

        private bool _isLoading;
        public bool IsLoading
        {
            get => _isLoading; set
            {
                _isLoading = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(VisibleAddonsList));
            }
        }


        #endregion Properties


        #region Constructors


        protected AddonsRepositoryModelBase(ProjectSource projectSource, BaseInstanceData instanceData, AddonType addonType, bool isDefaultSelected = false)
        {
            _projectSource = projectSource;
            _instanceData = instanceData;
            _addonType = addonType;

            IsModelSelected = isDefaultSelected;

            foreach (Modloader value in Enum.GetValues(typeof(Modloader)))
            {
                Core.Objects.Modloader modloader = new(value.ToString(), value);

                modloader.SelectedChanged += OnModloaderSelectedChanged;

                if (instanceData.Modloader != ClientType.Vanilla && (int)instanceData.Modloader == (int)value)
                {
                    modloader.IsSelected = true;
                    modloader.CanBeSelected = false;
                    //_selectedModloaders.Add(modloader);
                }
                _modloaders.Add(modloader);
            }

            _isInitialized = true;
        }


        #endregion Constructors


        #region Public & Protected Methods


        protected abstract ISearchParams BuildSearchParams();
        protected abstract List<IProjectCategory> GetCategories();


        protected virtual void OnModloaderSelectedChanged(Core.Objects.Modloader modloader, bool isSelected)
        {
            if (isSelected && !_selectedModloaders.Contains(modloader))
            {
                _selectedModloaders.Add(modloader);
            }
            else
            {
                _selectedModloaders.Remove(modloader);
            }
        }

        /// <summary>
        /// Allows an explicit search to retry even when the filter is unchanged.
        /// </summary>
        public void Search(string filter)
        {
            if (SearchFilter == filter)
            {
                LoadContent();
                return;
            }

            SearchFilter = filter;
        }

        public void Paginate(uint scrollTo)
        {
            CurrentPageIndex = scrollTo;
            LoadContent();
        }

        /// <summary>
        /// Coalesces requests generated by bindings and keeps only the latest search result.
        /// The synchronous core API cannot cancel a request already in progress.
        /// </summary>
        protected void LoadContent()
        {
            if (IsDisposed || !IsModelSelected)
                return;

            _loadVersion++;
            IsLoading = true;
            if (_loadPending)
                return;

            _loadPending = true;
            App.Current.Dispatcher.BeginInvoke(new Action(LoadLatestAsync), DispatcherPriority.Background);
        }

        private async void LoadLatestAsync()
        {
            try
            {
                while (!IsDisposed && IsModelSelected)
                {
                    int version = _loadVersion;
                    int pageSize = PageSize;
                    var search = BuildSearchParams();
                    var catalog = await Task.Run(() => AddonsManager.GetManager(_instanceData, Runtime.ServicesContainer)
                        .GetAddonsCatalog(_projectSource, _addonType, search));

                    if (IsDisposed || !IsModelSelected)
                        return;

                    if (version != _loadVersion)
                        continue;

                    _addonsList.Clear();
                    foreach (var addon in catalog)
                    {
                        _addonsList.Add(addon);
                    }

                    PageCount = (uint)(catalog.TotalCount / pageSize);
                    break;
                }
            }
            catch (Exception exception)
            {
                Runtime.DebugWrite("Addon catalog request failed: " + exception);
            }
            finally
            {
                _loadPending = false;
                if (!IsDisposed)
                    IsLoading = false;
            }
        }

        protected void ReleaseCatalog()
        {
            IsDisposed = true;
            foreach (var modloader in _modloaders)
            {
                modloader.SelectedChanged -= OnModloaderSelectedChanged;
            }

            _addonsList.Clear();
        }

        public void ClearFilters()
        {
            /*            _isClearFilters = true;
                        foreach (var category in Categories)
                        {
                            category.IsSelected = false;
                        }
                        _isClearFilters = false;
                        LoadPage();*/
        }

        public void InstallAddon(InstanceAddon instanceAddon)
        {
            //instanceAddon.InstallLatestVersion();
        }


        #endregion Public & Protected Methods 


        #region Private Methods


        protected virtual void OnSelectedCategoryChanged(IProjectCategory category, bool isSelected)
        {
            if (isSelected)
            {
                _selectedCategories.Add(category);
            }
            else
            {
                _selectedCategories.Remove(category);
            }
        }

        private void OnSortByChanged()
        {
            OnPropertyChanged(nameof(SelectedSortByIndex));
            LoadContent();
        }

        private void OnSearchFilterChanged()
        {
            OnPropertyChanged(nameof(SearchFilter));
            LoadContent();
        }

        private void OnCurrentPageIndexChanged()
        {
            OnPropertyChanged(nameof(CurrentPageIndex));
            LoadContent();
        }

        private void OnPageSizeChanged()
        {
            OnPropertyChanged(nameof(PageSize));
            LoadContent();
        }


        #endregion Private Methods
    }

}
