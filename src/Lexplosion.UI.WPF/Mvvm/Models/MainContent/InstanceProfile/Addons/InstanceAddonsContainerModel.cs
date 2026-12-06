using Lexplosion.Logic.Management.Addons;
using Lexplosion.Logic.Management.Instances;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Mvvm.Models.Mvvm.InstanceModel;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using System.Windows.Data;

namespace Lexplosion.UI.WPF.Mvvm.Models.MainContent.InstanceProfile
{
    public sealed class InstanceAddonsContainerModel : ViewModelBase
    {
        private static string[] _sortByList =
        {
            "Name", "Author", "FileName"
        };


        private BaseInstanceData _baseInstanceData;
        private readonly InstanceModelBase _instanceModelBase;
        private readonly BulkObservableCollection<InstanceAddon> _addonsList = new();
        private Task _loadTask;
        private AddonsManager _subscribedManager;
        private bool _detached;
        private readonly SemaphoreSlim _mutationLock = new(1, 1);

        private readonly Func<string> GetDirectoryPath;
        private readonly string _directoryPath;


        #region Properties


        public Action<IEnumerable<string>> ImportAction { get; }

        public bool IsBigImportLoading { get; private set; }

        public IEnumerable<string> AvailableImportFileExtensions { get; }

        public string[] SortByList => _sortByList;
        /// <summary>
        /// Тип аддонов.
        /// </summary>
        public AddonType Type { get; }
        /// <summary>
        /// Список установленных аддонов.
        /// </summary>
        public IReadOnlyCollection<InstanceAddon> AddonsList { get => _addonsList; }
        /// <summary>
        /// Прокси-сервер для CollectionView класса
        /// </summary>
        public CollectionViewSource InstanceAddonCollectionViewSource { get; } = new();
        /// <summary>
        /// Количетсво установленных адднов.
        /// </summary>
        public int AddonsCount => AddonsList.Count;
        /// <summary>
        /// Является ли лист пустым.
        /// Пустым - AddonsCount = 0, IsAddonsLoading = false. 
        /// </summary>
        public bool IsEmptyAddonsList { get => AddonsCount == 0 && !IsAddonsLoading; }

        /// <summary>
        /// Идет ли процесс загрузки аддонов.
        /// </summary>
        private bool _isAddonsLoaded = true;
        public bool IsAddonsLoading
        {
            get => _isAddonsLoaded; private set
            {
                _isAddonsLoaded = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsEmptyAddonsList));
            }
        }

        /// <summary>
        /// Включен ли поиск.
        /// </summary>
        private bool _isSearchEnabled = true;
        public bool IsSearchEnabled
        {
            get => _isSearchEnabled; set
            {
                _isSearchEnabled = value;
                OnPropertyChanged();
            }
        }
        /// <summary>
        /// Текст в поле поиска.
        /// </summary>
        private string _searchBoxText;
        public string SearchBoxText
        {
            get => _searchBoxText; set
            {
                _searchBoxText = value;
                OnPropertyChanged();
                OnSearchBoxTextChanged(value);
            }
        }

        private string _selectedSortByParam;
        public string SelectedSortByParam
        {
            get => _selectedSortByParam; set
            {
                _selectedSortByParam = value;
                OnPropertyChanged();
                OnSearchBoxTextChanged(_searchBoxText);
            }
        }


        #endregion Properties


        #region Constructors


        public InstanceAddonsContainerModel(AddonType type, InstanceModelBase instanceModelBase, Func<string> getDirectoryPath = null)
        {
            Type = type;
            _selectedSortByParam = SortByList[0];
            _instanceModelBase = instanceModelBase;

            string folderName = string.Empty;

            switch (type)
            {
                case AddonType.Mods:
                    {
                        folderName = "mods";
                        AvailableImportFileExtensions = [".jar"];
                    }
                    break;
                case AddonType.Resourcepacks:
                    {
                        folderName = "resourcepacks";
                        AvailableImportFileExtensions = [".zip"];
                    }
                    break;
                case AddonType.Maps:
                    {
                        folderName = "saves";
                        AvailableImportFileExtensions = [".zip"];
                    }
                    break;
                case AddonType.Shaders:
                    {
                        folderName = "shaderpacks";
                        AvailableImportFileExtensions = [".zip"];
                    }
                    break;
                default:
                    break;
            }
            ;

            GetDirectoryPath = getDirectoryPath;

            _directoryPath = $"{getDirectoryPath()}\\{folderName}";

            ImportAction = ImportAsync;
            _addonsList.CollectionChanged += (sender, args) =>
            {
                OnPropertyChanged(nameof(AddonsCount));
                OnPropertyChanged(nameof(IsEmptyAddonsList));
            };
        }

        /// <summary>
        /// Reads installed add-ons only when their tab is opened.
        /// Reuses the initial load for import and reload commands.
        /// </summary>
        public Task EnsureLoadedAsync(CancellationToken cancellationToken = default)
        {
            if (_detached)
                return Task.CompletedTask;

            if (_loadTask == null || _loadTask.IsFaulted || _loadTask.IsCanceled)
                _loadTask = LoadAsync(cancellationToken);

            return _loadTask;
        }

        private async Task LoadAsync(CancellationToken cancellationToken)
        {
            IsAddonsLoading = true;

            try
            {
                _baseInstanceData = _instanceModelBase.BaseData;
                var result = await Task.Run(() =>
                {
                    var manager = AddonsManager.GetManager(_baseInstanceData, Runtime.ServicesContainer);
                    var addons = manager.GetInstalledAddons(Type).ToArray();
                    return (Manager: manager, Addons: addons);
                }, cancellationToken);

                await Dispatcher.Yield(DispatcherPriority.Background);
                cancellationToken.ThrowIfCancellationRequested();

                if (_detached)
                    return;

                _addonsList.ReplaceAll(result.Addons);
                InstanceAddonCollectionViewSource.Source = _addonsList;
                OnSearchBoxTextChanged(_searchBoxText);
                OnPropertyChanged(nameof(AddonsList));

                _subscribedManager = result.Manager;
                result.Manager.AddonAdded += InstanceAddon_AddonAdded;
                result.Manager.AddonRemoved += InstanceAddon_AddonRemoved;
                await Task.Run(result.Manager.StartWathingDirecoty);
            }
            finally
            {
                if (!_detached)
                    IsAddonsLoading = false;
            }
        }

        internal void Detach()
        {
            _detached = true;
            if (_subscribedManager != null)
            {
                _subscribedManager.AddonAdded -= InstanceAddon_AddonAdded;
                _subscribedManager.AddonRemoved -= InstanceAddon_AddonRemoved;
                _subscribedManager = null;
            }

            var view = InstanceAddonCollectionViewSource.View;
            if (view != null)
                view.Filter = null;

            InstanceAddonCollectionViewSource.Source = null;
            _addonsList.Clear();
            _loadTask = null;
        }

        private async void ImportAsync(IEnumerable<string> files)
        {
            var paths = files.ToArray();
            await _mutationLock.WaitAsync();
            try
            {
                await EnsureLoadedAsync();
                if (paths.Length > 10)
                    IsAddonsLoading = true;

                var addons = await Task.Run(() =>
                {
                    AddonsManager.GetManager(_baseInstanceData, Runtime.ServicesContainer).AddAddons(paths, Type, out var result);
                    return result;
                });

                await Dispatcher.Yield(DispatcherPriority.Background);
                if (!_detached && addons != null)
                    _addonsList.ReplaceAll(addons);
            }
            catch (Exception error)
            {
                Runtime.DebugWrite("Addon import failed: " + error.GetType().Name);
            }
            finally
            {
                IsAddonsLoading = false;
                _mutationLock.Release();
            }
        }


        #endregion Constructors


        #region Public Methods


        public void OpenFolder()
        {

            try
            {
                if (Directory.Exists(_directoryPath))
                {
                    Process.Start("explorer", _directoryPath);
                }
                else
                {
                    Process.Start("explorer", GetDirectoryPath());
                }
            }
            catch
            {
                Process.Start("explorer", GetDirectoryPath());
            }
        }


        /// <summary>
        /// Добавляет новый аддон в конец списка.
        /// </summary>
        /// <param name="addon">Аддон которые мы желаем добавить.</param>
        public void SetAddon(InstanceAddon addon)
        {
            if (!_detached)
                _addonsList.Add(addon);
        }

        /// <summary>
        /// Добавляет новые аддоны в конец списка.
        /// </summary>
        /// <param name="addons">Коллекция с аддонами</param>
        public void SetAddons(IEnumerable<InstanceAddon> addons, bool isClearCollection = false, bool isDisableLoading = false)
        {
            App.Current.Dispatcher?.Invoke(() =>
            {
                if (_detached)
                    return;

                if (isClearCollection)
                {
                    _addonsList.ReplaceAll(addons);
                }
                else
                {
                    foreach (var addon in addons)
                    {
                        _addonsList.Add(addon);
                    }
                }

                if (isDisableLoading)
                    IsAddonsLoading = false;
            });
        }

        /// <summary>
        /// Перезагружает данные для AddonsList.
        /// </summary>
        public async void Reload()
        {
            await _mutationLock.WaitAsync();
            try
            {
                await EnsureLoadedAsync();
                IsAddonsLoading = true;
                var installedAddons = await Task.Run(() =>
                    AddonsManager.GetManager(_baseInstanceData, Runtime.ServicesContainer).GetInstalledAddonsWithoutCache(Type).ToArray());

                await Dispatcher.Yield(DispatcherPriority.Background);
                if (!_detached)
                    _addonsList.ReplaceAll(installedAddons);
            }
            catch (Exception error)
            {
                Runtime.DebugWrite("Addon reload failed: " + error.GetType().Name);
            }
            finally
            {
                IsAddonsLoading = false;
                _mutationLock.Release();
            }
        }

        /// <summary>
        /// Обновляет addon.
        /// </summary>
        /// <param name="instanceAddon">Addon который нужно обновить</param>
        public void UpdateAddon(object instanceAddon)
        {
            if (instanceAddon is InstanceAddon)
            {
                Runtime.TaskRun(() =>
                {
                    (instanceAddon as InstanceAddon).Update();
                });
            }
        }

        /// <summary>
        /// Удаляет addon.
        /// </summary>
        /// <param name="instanceAddon">Addon который нужно удалить</param>
        public void UninstallAddon(object instanceAddon)
        {
            if (instanceAddon is InstanceAddon addon)
            {
                Runtime.TaskRun(() =>
                {
                    addon.Delete();
                });
                _addonsList.Remove(addon);
            }
        }


        public void OpenExternalResource(InstanceAddon addon)
        {
            try
            {
                Process.Start(addon.WebsiteUrl);
            }
            catch (Exception ex)
            {
            }
        }


        #endregion Public Methods


        #region Private Methods


        /// <summary>
        /// Обновляется при изменении текста в searchbox. При выполнении фильтрует значение имени.
        /// </summary>
        /// <param name="value"></param
        private void OnSearchBoxTextChanged(string value)
        {
            if (_detached || InstanceAddonCollectionViewSource.View == null)
                return;

            value ??= string.Empty;
            if (SelectedSortByParam == "Name")
            {
                InstanceAddonCollectionViewSource.View.Filter = (m => (m as InstanceAddon).Name?.IndexOf(value, System.StringComparison.InvariantCultureIgnoreCase) > -1);
            }
            else if (SelectedSortByParam == "Author")
            {
                InstanceAddonCollectionViewSource.View.Filter = (m => (m as InstanceAddon).Author?.IndexOf(value, System.StringComparison.InvariantCultureIgnoreCase) > -1);
            }
            else if (SelectedSortByParam == "FileName")
            {
                InstanceAddonCollectionViewSource.View.Filter = (m => (m as InstanceAddon).FileName?.IndexOf(value, System.StringComparison.InvariantCultureIgnoreCase) > -1);
            }
        }

        private void InstanceAddon_AddonRemoved(InstanceAddon obj)
        {
            App.Current.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_detached)
                    _addonsList.Remove(obj);
            }), DispatcherPriority.Background);
        }

        private void InstanceAddon_AddonAdded(InstanceAddon obj)
        {
            if (obj.Type != Type)
            {
                return;
            }

            App.Current.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_detached && !_addonsList.Contains(obj))
                    _addonsList.Add(obj);
            }), DispatcherPriority.Background);
        }


        #endregion Private Methods
    }
}
