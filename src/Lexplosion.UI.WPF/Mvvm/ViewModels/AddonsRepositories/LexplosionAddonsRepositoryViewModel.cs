using Lexplosion.Logic.Management.Addons;
using Lexplosion.Logic.Objects;
using Lexplosion.UI.WPF.Commands;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Mvvm.Models.AddonsRepositories;
using Lexplosion.UI.WPF.Mvvm.Models.Mvvm.InstanceModel;
using Lexplosion.UI.WPF.Mvvm.ViewModels.MainContent.InstanceProfile;
using Lexplosion.UI.WPF.Stores;
using System;
using System.Collections.Generic;
using System.Windows.Input;

namespace Lexplosion.UI.WPF.Mvvm.ViewModels.AddonsRepositories
{
    public sealed class LexplosionAddonsRepositoryViewModel : ViewModelBase, IDisposable
    {
        private readonly INavigationStore _navigationStore;
        private readonly Gallery _gallery;

        private bool _disposed;


        public LexplosionAddonsRepositoryModel Model { get; private set; }

        public ViewModelBase _modsViewModel { get; set; }

        public bool IsLoading { get; private set; }

        private AddonDetailsViewModel _selectedAddonDetails;
        public AddonDetailsViewModel SelectedAddonDetails
        {
            get => _selectedAddonDetails;
            private set
            {
                if (ReferenceEquals(_selectedAddonDetails, value))
                {
                    return;
                }

                _selectedAddonDetails = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsAddonDetailsOpen));
                OnPropertyChanged(nameof(SelectedAddon));
            }
        }

        public InstanceAddon SelectedAddon => SelectedAddonDetails?.Model.Addon;
        public bool IsAddonDetailsOpen => SelectedAddonDetails != null;

        public void OpenAddonDetails(InstanceAddon addon)
        {
            if (addon == null)
            {
                return;
            }

            SelectedAddonDetails = new AddonDetailsViewModel(addon, InstallSelectedAddonVersion, InstallAddonCommand, UninstallAddonCommand, OpenExternalResourceCommand, CloseAddonDetailsCommand, _gallery);
        }

        public void CloseAddonDetails()
        {
            SelectedAddonDetails = null;
        }

        public void InstallSelectedAddonVersion(object version)
        {
            if (SelectedAddon != null && version != null && Model != null)
            {
                Model.InstallAddon(SelectedAddon, version);
            }
        }



        private int _selectedAddonsRepositoryIndex;
        public int SelectedAddonsRepositoryIndex
        {
            get => _selectedAddonsRepositoryIndex; set
            {
                if (_disposed || value < 0 || value >= _repositoriesList.Count)
                    return;

                var next = _repositoriesList[value];
                if (ReferenceEquals(Model, next))
                    return;

                CloseAddonDetails();
                _selectedAddonsRepositoryIndex = value;

                if (Model != null)
                {
                    Model.IsModelSelected = false;
                    next.SearchFilter = Model.SearchFilter;
                }

                Model = next;
                Model.IsModelSelected = true;
                UpdateCommands();
                OnPropertyChanged(nameof(Model));
                OnPropertyChanged();
                CommandManager.InvalidateRequerySuggested();
            }
        }

        public IEnumerable<ProjectSource> ProjectSources { get; }


        #region Commands


        public ICommand BackToInstanceProfileCommand { get; }

        private RelayCommand _openAddonDetailsCommand;
        public ICommand OpenAddonDetailsCommand
        {
            get => RelayCommand.GetCommand<InstanceAddon>(ref _openAddonDetailsCommand, OpenAddonDetails);
        }

        private RelayCommand _closeAddonDetailsCommand;
        public ICommand CloseAddonDetailsCommand
        {
            get => RelayCommand.GetCommand(ref _closeAddonDetailsCommand, CloseAddonDetails);
        }

        // paginator
        private RelayCommand _nextPageCommand;
        public ICommand NextPageCommand { get; private set; }

        private RelayCommand _prevPageCommand;
        public ICommand PrevPageCommand { get; private set; }

        private RelayCommand _toPageCommand;
        public ICommand ToPageCommand
        {
            get => RelayCommand.GetCommand(ref _toPageCommand, () => { });
        }

        // filters
        private RelayCommand _clearFiltersCommand;
        public ICommand ClearFiltersCommand
        {
            get => RelayCommand.GetCommand(ref _clearFiltersCommand, () => Model?.ClearFilters(), _ => Model != null);
        }

        private RelayCommand _searchCommand;
        public ICommand SearchCommand
        {
            get => RelayCommand.GetCommand(ref _searchCommand, obj => Model?.Search(obj?.ToString()));
        }

        private RelayCommand _searchBoxCommand;
        public ICommand SearchBoxCommand
        {
            get => RelayCommand.GetCommand(ref _searchBoxCommand, obj => Model?.Search((string)obj));
        }

        // instance manipulate
        private RelayCommand _installAddonCommand;
        public ICommand InstallAddonCommand
        {
            get => RelayCommand.GetCommand<InstanceAddon>(ref _installAddonCommand, addon => Model?.InstallAddonCurrentVersion(addon), _ => Model != null);
        }

        private RelayCommand _uninstallAddonCommand;
        public ICommand UninstallAddonCommand
        {
            get => RelayCommand.GetCommand<InstanceAddon>(ref _uninstallAddonCommand, addon => Model?.RemoveAddon(addon), _ => Model != null);
        }

        private RelayCommand _applySelectedCategoriesCommand;
        public ICommand ApplySelectedCategoriesCommand { get; private set; }

        private RelayCommand _selectCategoryCommand;
        public ICommand SelectCategoryCommand
        {
            get => RelayCommand.GetCommand<IProjectCategory>(ref _selectCategoryCommand, category => Model?.SelectCategory(category), _ => Model != null);
        }

        private RelayCommand _enableAddonCommand;
        public ICommand EnableAddonCommand
        {
            get => RelayCommand.GetCommand<InstanceAddon>(ref _enableAddonCommand, addon => Model?.EnableAddon(addon), _ => Model != null);
        }

        private RelayCommand _disableAddonCommand;
        public ICommand DisableAddonCommand
        {
            get => RelayCommand.GetCommand<InstanceAddon>(ref _disableAddonCommand, addon => Model?.DisableAddon(addon), _ => Model != null);
        }

        private RelayCommand _openExternalResourceCommand;
        public ICommand OpenExternalResourceCommand
        {
            get => RelayCommand.GetCommand<InstanceAddon>(ref _openExternalResourceCommand, addon => Model?.OpenWebsite(addon), _ => Model != null);
        }


        private List<LexplosionAddonsRepositoryModel> _repositoriesList = new();


        private RelayCommand _launchInstance;
        public ICommand LaunchInstanceCommand
        {
            get; private set;
        }

        private RelayCommand _stopProcessCommand;
        public ICommand StopProcessCommand
        {
            get; private set;
        }


        #endregion Commands


        #region Constructors


        public LexplosionAddonsRepositoryViewModel(AppCore appCore, InstanceModelBase instanceModelBase, AddonType addonType, ICommand backCommand, INavigationStore navigationStore)
        {
            IsLoading = true;

            BackToInstanceProfileCommand = new RelayCommand((obj) =>
            {
                AddonsManager.GetManager(instanceModelBase.BaseData, Runtime.ServicesContainer).ClearAddonsCatalogCache();
                backCommand.Execute(null);
            });
            _navigationStore = navigationStore;
            _gallery = appCore.GalleryManager;

            ProjectSources = [ProjectSource.Modrinth, ProjectSource.Curseforge];

            Runtime.TaskRun(() =>
            {
                var instanceData = instanceModelBase.BaseData;

                App.Current.Dispatcher.Invoke(() =>
                {
                    if (_disposed)
                        return;

                    if (addonType == AddonType.Maps)
                    {
                        _repositoriesList.Add(new LexplosionAddonsRepositoryModel(appCore, ProjectSource.Curseforge, instanceData, addonType, instanceModelBase, true));
                    }
                    else
                    {
                        _repositoriesList.Add(new LexplosionAddonsRepositoryModel(appCore, ProjectSource.Modrinth, instanceData, addonType, instanceModelBase, true));
                        _repositoriesList.Add(new LexplosionAddonsRepositoryModel(appCore, ProjectSource.Curseforge, instanceData, addonType, instanceModelBase));
                    }

                    SelectedAddonsRepositoryIndex = 0;
                    UpdateCommands();
                    IsLoading = false;
                    OnPropertyChanged(nameof(IsLoading));
                    OnPropertyChanged(nameof(ApplySelectedCategoriesCommand));
                });
            });


            _modsViewModel = new InstanceAddonsContainerViewModel(appCore, addonType, instanceModelBase);
        }


        #endregion Constructors


        #region Private Methods


        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            (_modsViewModel as InstanceAddonsContainerViewModel)?.Model.Detach();
            CloseAddonDetails();
            foreach (var repository in _repositoriesList)
            {
                repository.Dispose();
            }
        }

        private void UpdateCommands()
        {
            LaunchInstanceCommand = new RelayCommand((obj) => Model.LaunchInstance());
            StopProcessCommand = new RelayCommand((obj) => Model.StopInstanceProcess());
            ApplySelectedCategoriesCommand = new RelayCommand((obj) => Model.ApplyCategories());
            NextPageCommand = new RelayCommand((obj) => Model.Paginate((uint)obj));
            PrevPageCommand = new RelayCommand((obj) => Model.Paginate((uint)obj));
        }



        #endregion Private Methods
    }
}
