using Lexplosion.Logic.Management.Instances;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Mvvm.Models.InstanceControllers;
using Lexplosion.UI.WPF.Mvvm.Models.MainContent.MainMenu;
using Lexplosion.UI.WPF.Mvvm.Models.Mvvm.InstanceModel;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Windows.Threading;

namespace Lexplosion.UI.WPF.Mvvm.Models.MainContent
{
    public sealed class LibraryModel : ViewModelBase
    {
        private readonly ILibraryInstanceController _instanceController;
        private readonly AppCore _appCore;
        private readonly InstancesGroup _defaultGroup;
        private DispatcherTimer? _favoriteOrderSaveTimer;


        #region Properties


        internal ILibraryInstanceController InstanceController { get; }
        public IEnumerable<string> AvailableImportFileExtensions { get; } = ["zip", "nwpk", "mrpack"];
        public Action<IEnumerable<string>> ImportAction { get; }

        public FiltableObservableCollection InstancesCollectionViewSource { get; } = new();

        /// <summary>
        /// Favorites from the entire library, independent of its selected group and filters.
        /// </summary>
        public ObservableCollection<InstanceModelBase> FavoriteInstances { get; } = new();
        /// <summary>
        /// Группы сборок.
        /// </summary>
        public FiltableObservableCollection Groups { get; } = new();
        /// <summary>
        /// Группа пустая?
        /// </summary>
        public bool IsEmpty { get; private set; }
        /// <summary>
        /// Выбранная группа.
        /// </summary>
        public InstancesGroup SelectedGroup { get => _instanceController.SelectedGroup; }
        /// <summary>
        /// Класс отвечающий за логику панели фильтрации.
        /// </summary>
        public LibraryFilterPanel FilterPanel { get; private set; }
        /// <summary>
        /// Открыто ли меню со списком групп
        /// </summary>
        private bool _isGroupDrawerOpen;
        public bool IsGroupDrawerOpen
        {
            get => _isGroupDrawerOpen; set
            {
                _isGroupDrawerOpen = value;
                IsGroupDrawerEnabled = !value;
                OnPropertyChanged();
            }
        }

        private bool _isGroupDrawerEnabled = true;
        public bool IsGroupDrawerEnabled
        {
            get => _isGroupDrawerEnabled; set
            {
                _isGroupDrawerEnabled = value;
                OnPropertyChanged();
            }
        }

        private bool _isModalOpened = false;
        public bool IsModalOpened
        {
            get => _isModalOpened; set
            {
                _isModalOpened = value;
                OnPropertyChanged();
            }
        }

        private string _searchText;
        /// <summary>
        /// Текст поиска для сборки
        /// </summary>
        public string SearchText
        {
            get => _searchText; set
            {
                if (string.Equals(_searchText ?? string.Empty, value ?? string.Empty, StringComparison.Ordinal))
                    return;

                _searchText = value;
                OnFilterChanged();
                OnPropertyChanged(nameof(SearchText));
            }
        }

        private string _groupSearchText;
        /// <summary>
        /// Текст поиска для групп сборок
        /// </summary>
        public string GroupSearchText
        {
            get => _groupSearchText; set
            {
                if (string.Equals(_groupSearchText ?? string.Empty, value ?? string.Empty, StringComparison.Ordinal))
                    return;

                _groupSearchText = value;
                OnGroupsFilterChanged();
            }
        }

        /// <summary>
        /// Reordering is only available in the unfiltered group so hidden
        /// instances cannot be moved indirectly by a drag operation.
        /// </summary>
        public bool CanReorderInstances => string.IsNullOrEmpty(SearchText) &&
            FilterPanel != null && (FilterPanel.SelectedVersion == null || FilterPanel.SelectedVersion.Id == "All") &&
            FilterPanel.SelectedSource.Value == InstanceSource.None && FilterPanel.SelectedCategories.Count == 0;

        public bool IsSelectedGroupDefault { get => SelectedGroup == null ? true : SelectedGroup.IsDefaultGroup; }


        #endregion Properties


        #region Constructors


        public LibraryModel(AppCore appCore, ImportStartFunc importStart, ClientsManager clientsManager, ILibraryInstanceController instanceController, string defaultGroupName = "default")
        {
            _appCore = appCore;
            _instanceController = instanceController;
            InstanceController = instanceController;

            if (defaultGroupName == "default")
            {
                // Предполагаем, что стандартная группа всегда первая.
                _defaultGroup = _instanceController.InstancesGroups.First();
            }
            else
            {
                _defaultGroup = _instanceController.InstancesGroups.FirstOrDefault(ig => ig.Name == defaultGroupName);
            }

            OpenInstanceGroup(_defaultGroup);

            InstancesCollectionViewSource.CollectionChanged += (sender, args) =>
            {
                if (args.Action != NotifyCollectionChangedAction.Move)
                    RefreshFavorites();
            };
            if (_defaultGroup.Clients is INotifyCollectionChanged allClients)
            {
                allClients.CollectionChanged += (sender, args) =>
                {
                    if (args.Action != NotifyCollectionChangedAction.Move)
                        _appCore.UiDispatcher.Invoke(RefreshFavorites);
                };
            }

            RefreshFavorites();

            ImportAction = (files) =>
            {
                Runtime.TaskRun(() =>
                {
                    foreach (var file in files)
                    {
                        importStart(file, false, null, null, null);
                    }
                });
            };
        }




        #endregion Constructors


        #region Public Methods


        public void OpenInstanceGroup(InstancesGroup instancesGroup)
        {
            if (ReferenceEquals(SelectedGroup, instancesGroup) && FilterPanel != null)
                return;

            if (FilterPanel != null)
            {
                FilterPanel.FilterChanged -= OnFilterChanged;
                FilterPanel.Detach();
            }

            InstancesCollectionViewSource.Filter = null;

            if (SelectedGroup != null && SelectedGroup.Clients is INotifyCollectionChanged oldNotifyChangeCollection)
            {
                oldNotifyChangeCollection.CollectionChanged -= OnInstancesCollectionChanged;
            }

            _instanceController.SelectGroup(instancesGroup);

            FilterPanel = new(_instanceController);
            FilterPanel.FilterChanged += OnFilterChanged;
            OnPropertyChanged(nameof(FilterPanel));


            if (instancesGroup.Clients is INotifyCollectionChanged notifyChangeCollection)
            {
                notifyChangeCollection.CollectionChanged += OnInstancesCollectionChanged;
            }

            OnPropertyChanged(nameof(SelectedGroup));

            Groups.Source = _instanceController.InstancesGroups;
            IsEmpty = _instanceController.Instances.Count == 0;
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(IsSelectedGroupDefault));
            InstancesCollectionViewSource.Source = _instanceController.Instances;
            OnFilterChanged();
        }

        /// <summary>
        /// Updates shortcuts without rebuilding the filtered instance list.
        /// Retains known favorites when another library group is selected.
        /// </summary>
        internal void RefreshFavorites()
        {
            var clients = _defaultGroup.Clients.ToArray();
            MigrateLegacyFavorites(clients);

            var order = _appCore.Settings.Core.FavoriteInstanceOrder ?? Array.Empty<string>();
            var positions = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < order.Length; i++)
            {
                if (!string.IsNullOrEmpty(order[i]) && !positions.ContainsKey(order[i]))
                    positions.Add(order[i], i);
            }

            var favorites = clients.Where(client => client.IsFavorite)
                .Select(_instanceController.GetOrCreate)
                .OrderBy(instance => positions.TryGetValue(instance.LocalId ?? string.Empty, out int index) ? index : int.MaxValue)
                .ToArray();

            if (FavoriteInstances.SequenceEqual(favorites))
                return;

            for (int i = FavoriteInstances.Count - 1; i >= 0; i--)
            {
                if (!favorites.Contains(FavoriteInstances[i]))
                    FavoriteInstances.RemoveAt(i);
            }

            for (int i = 0; i < favorites.Length; i++)
            {
                int index = FavoriteInstances.IndexOf(favorites[i]);
                if (index < 0)
                    FavoriteInstances.Insert(i, favorites[i]);
                else if (index != i)
                    FavoriteInstances.Move(index, i);
            }

            OnPropertyChanged(nameof(FavoriteInstances));
        }

        /// <summary>
        /// Changes only the shortcut order, leaving the library group order intact.
        /// </summary>
        internal bool MoveFavorite(InstanceModelBase source, InstanceModelBase target)
        {
            int oldIndex = FavoriteInstances.IndexOf(source);
            int newIndex = FavoriteInstances.IndexOf(target);
            if (oldIndex < 0 || newIndex < 0 || oldIndex == newIndex)
                return false;

            FavoriteInstances.Move(oldIndex, newIndex);
            var settings = _appCore.Settings;
            var ids = FavoriteInstances.Select(instance => instance.LocalId)
                .Where(id => !string.IsNullOrEmpty(id)).ToArray();
            // Retain order entries for favorites not loaded in the current view.
            settings.Core.FavoriteInstanceOrder = ids.Concat(settings.Core.FavoriteInstanceOrder ?? Array.Empty<string>())
                .Distinct(StringComparer.Ordinal).ToArray();
            ScheduleFavoriteOrderSave();
            return true;
        }

        /// <summary>
        /// Coalesces settings writes and keeps them out of the landing animation.
        /// </summary>
        private void ScheduleFavoriteOrderSave()
        {
            if (_favoriteOrderSaveTimer == null)
            {
                _favoriteOrderSaveTimer = new DispatcherTimer(DispatcherPriority.Background)
                {
                    Interval = TimeSpan.FromMilliseconds(250)
                };
                _favoriteOrderSaveTimer.Tick += (sender, args) =>
                {
                    _favoriteOrderSaveTimer.Stop();
                    _appCore.Settings.SaveCore();
                };
            }

            _favoriteOrderSaveTimer.Stop();
            _favoriteOrderSaveTimer.Start();
        }

        /// <summary>
        /// Transfers legacy favorites to instance assets once, retaining IDs
        /// for clients that have not been loaded yet.
        /// </summary>
        private void MigrateLegacyFavorites(IEnumerable<InstanceClient> instances)
        {
            var settings = _appCore.Settings;
            var ids = settings?.Core.FavoriteInstanceIds;
            if (settings == null || ids == null || ids.Length == 0)
                return;

            var legacyIds = new HashSet<string>(ids, StringComparer.Ordinal);
            bool changed = false;
            foreach (var instance in instances)
            {
                if (string.IsNullOrEmpty(instance.LocalId) || !legacyIds.Contains(instance.LocalId))
                    continue;

                if (!instance.IsFavorite)
                    instance.MakeFavorite();

                if (instance.IsFavorite)
                    changed |= settings.Core.SetFavoriteInstance(instance.LocalId, false);
            }

            if (changed)
                settings.SaveCore();
        }

        /// <summary>
        /// Открывает/закрывает меню со списком групп
        /// </summary>
        public void ChangeOpenStateGroupDrawer(bool state)
        {
            IsGroupDrawerOpen = state;
            OnPropertyChanged(nameof(IsGroupDrawerOpen));
        }

        ///
        public void AddGroup(InstancesGroup instancesGroup)
        {
            _instanceController.AddGroup(instancesGroup);
        }

        public void RemoveGroup(InstancesGroup instancesGroup)
        {
            if (SelectedGroup == instancesGroup)
            {
                OpenInstanceGroup(_defaultGroup);
            }
            _instanceController.RemoveGroup(instancesGroup);
        }

        #endregion Public Methods


        #region Private Methods

        private void OnInstancesCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            IsEmpty = SelectedGroup.Clients.Count == 0;

            OnPropertyChanged(nameof(IsEmpty));
        }

        private void OnFilterChanged()
        {
            InstancesCollectionViewSource.Filter = (i =>
            {
                var instanceModelBase = i as InstanceModelBase;
                var searchBoxRes = string.IsNullOrEmpty(SearchText) ? true : instanceModelBase.Name.IndexOf(SearchText, System.StringComparison.InvariantCultureIgnoreCase) > -1;
                var selectedVersionRes = false;


                // check versions
                if (FilterPanel.SelectedVersion == null)
                {
                    FilterPanel.SelectedVersion = FilterPanel.Versions[0];
                    FilterPanel.SelectedIndex = 0;
                    OnPropertyChanged(nameof(FilterPanel.SelectedIndex));
                }

                if (FilterPanel.SelectedVersion.Id == "All" || FilterPanel.SelectedVersion.Id == instanceModelBase.GameVersion.Id)
                {
                    selectedVersionRes = true;
                }
                else
                {
                    return false;
                }

                var selectedSourceRes = false;

                // check source
                if (FilterPanel.SelectedSource.Value == InstanceSource.None || FilterPanel.SelectedSource.Value == instanceModelBase.Source)
                {
                    selectedSourceRes = true;
                }
                else
                {
                    return false;
                }

                // categories with or/and operators

                // skip first element because its version.
                var categories = instanceModelBase.BaseData.Categories.Skip(0);

                var selectedCategoriesRes = false;
                if (FilterPanel.SelectedCategories.Count == 0)
                {
                    return selectedSourceRes && selectedVersionRes && searchBoxRes;
                }
                else if (FilterPanel.IsOperatorAnd)
                {
                    selectedCategoriesRes = categories.Union(FilterPanel.SelectedCategories).ToArray().Length == categories.Count();
                }
                else
                {
                    selectedCategoriesRes = categories.Intersect(FilterPanel.SelectedCategories).Any();
                }

                return selectedCategoriesRes && selectedSourceRes && selectedVersionRes && searchBoxRes;
            });
            OnPropertyChanged(nameof(CanReorderInstances));
        }


        private void OnGroupsFilterChanged()
        {
            Groups.Filter = (i =>
            {
                var group = i as InstancesGroup;

                if (string.IsNullOrEmpty(GroupSearchText))
                {
                    return true;
                }

                if (group.Name == "All")
                {
                    var defaultGroupCurrentLangName = _appCore.Resources["AllInstanceGroupName"] as string;
                    return defaultGroupCurrentLangName.IndexOf(GroupSearchText, System.StringComparison.InvariantCultureIgnoreCase) > -1;
                }



                return group.Name.IndexOf(GroupSearchText, System.StringComparison.InvariantCultureIgnoreCase) > -1;
            });
        }


        #endregion Private Methods
    }
}
