using Lexplosion.Logic.Management.Instances;
using Lexplosion.UI.WPF.Commands;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Mvvm.Models;
using Lexplosion.UI.WPF.Mvvm.Models.Mvvm.InstanceModel;
using Lexplosion.UI.WPF.Mvvm.ViewModels.Args;
using Lexplosion.UI.WPF.Mvvm.ViewModels.Limited;
using Lexplosion.UI.WPF.Mvvm.ViewModels.Profile;
using Lexplosion.UI.WPF.Mvvm.ViewModels.Profile.Friends;
using System;

namespace Lexplosion.UI.WPF.Mvvm.ViewModels.MainContent.MainMenu
{
    public sealed class MainMenuLayoutViewModel : ViewModelBase, ILayoutViewModel
    {
        private readonly ViewModelBase _catalogViewModel;
        private readonly ViewModelBase _libraryViewModel;
        private readonly ViewModelBase _multiplayerLayoutViewModel;
        private readonly ViewModelBase _friendsLayoutViewModel;
        private readonly ViewModelBase _generalSettingsLayoutViewModel;
        private readonly HomeViewModel _homeViewModel;


        #region Properties


        private LeftPanelViewModel _leftPanel;
        public LeftPanelViewModel LeftPanel
        {
            get => _leftPanel; set
            {
                _leftPanel = value;
                OnPropertyChanged();
            }
        }

        public ViewModelBase Content { get; private set; }

        public HomeViewModel Home => _homeViewModel;
        public LibraryViewModel Library => (LibraryViewModel)_libraryViewModel;

        public Action<InstanceModelBase> ToInstanceProfile { get; }


        public LatestNewsViewModel LatestNewsViewModel { get; } = new();


        #endregion Properties


        #region Constructors


        public MainMenuLayoutViewModel(AppCore appCore, MainModel mainModel, ClientsManager clientsManager)
        {
            var ToMainMenuLayoutCommand = new NavigateCommand<ViewModelBase>(appCore.NavigationStore, () => this);

            // Catalog Section
            _catalogViewModel = new CatalogViewModel(appCore, ToMainMenuLayoutCommand, mainModel.CatalogController);

            // Library Section
            _libraryViewModel = new LibraryViewModel(appCore, mainModel.StartImport, clientsManager, ToMainMenuLayoutCommand, mainModel.LibraryController, OpenCatalog);
            var toLibraryCommand = new NavigateCommand<ViewModelBase>(appCore.NavigationStore, () => _libraryViewModel);

            _homeViewModel = new HomeViewModel((CatalogViewModel)_catalogViewModel, (LibraryViewModel)_libraryViewModel, mainModel.FeaturedCatalogController);

            // Multiplayer Section
            var selectInstanceForServerArgs = new SelectInstanceForServerArgs(() => mainModel.LibraryController.Instances, (ic) => 
            {
                var instanceModel = mainModel.LibraryController.Get(ic);
                var item = LeftPanel.SelectItem(1);
                (item.Content as LibraryViewModel)!.IsScrollToEnd = true;
                return instanceModel;
            });
            var multiplayerLayoutArgs = new MultiplayerLayoutArgs(OpenAccountFactory, selectInstanceForServerArgs);
            _multiplayerLayoutViewModel = new NightWorldLimitedContentLayoutViewModel(new MultiplayerLayoutViewModel(appCore, ToMainMenuLayoutCommand, multiplayerLayoutArgs), OpenAccountFactory);

            // Friends Section
            _friendsLayoutViewModel = new NightWorldLimitedContentLayoutViewModel(new FriendsLayoutViewModel(appCore), OpenAccountFactory);

            // Settings Section
            _generalSettingsLayoutViewModel = new GeneralSettingsLayoutViewModel(appCore);

            Content = _catalogViewModel;

            var settings = (GeneralSettingsLayoutViewModel)_generalSettingsLayoutViewModel;
            var accounts = (AccountsSettingsViewModel)settings.GetByTypeOfContent(typeof(AccountsSettingsViewModel)).Content;
            var toAccountSettings = new RelayCommand(_ => OpenAccountSettings());
            var profile = new ProfileLayoutViewModel(_friendsLayoutViewModel, ToMainMenuLayoutCommand);
            var toFriends = new NavigateCommand<ViewModelBase>(appCore.NavigationStore, () => profile);

            LeftPanel = new LeftPanelViewModel(appCore, ToMainMenuLayoutCommand, accounts.DoAccountLauncherCommand, toAccountSettings, toFriends);
            LeftPanel.SelectedItemChanged += OnLeftPanelSelectedItemChanged;

            ToInstanceProfile = (instanceModel) => (_libraryViewModel as LibraryViewModel)!.OpenInstanceProfileMenuCommand.Execute(instanceModel);

            InitDefaultLeftPanelTabs();
        }


        #endregion Constructors


        #region Private Methods


        private void InitDefaultLeftPanelTabs()
        {
            LeftPanel.AddTabItem("Catalog", "Catalog", _catalogViewModel);
            LeftPanel.AddTabItem("Library", "Library", _libraryViewModel);
            LeftPanel.AddTabItem("Multiplayer", "Multiplayer", _multiplayerLayoutViewModel);
            LeftPanel.AddTabItem("Friends", "Friends", _friendsLayoutViewModel, 18, 20);
            LeftPanel.AddTabItem("Settings", "Settings", _generalSettingsLayoutViewModel);
            LeftPanel.SelectFirst();
        }

        private void OnLeftPanelSelectedItemChanged(ViewModelBase content)
        {
            Content = content;
            OnPropertyChanged(nameof(Content));
        }

        public void OpenAccountFactory()
        {
            OpenAccountSettings()?.OpenAccountFactoryCommand.Execute(null);
        }

        private AccountsSettingsViewModel OpenAccountSettings()
        {
            LeftPanel.GetByContentType(typeof(GeneralSettingsLayoutViewModel)).IsSelected = true;
            var generalSettingsLayout = _generalSettingsLayoutViewModel as GeneralSettingsLayoutViewModel;
            var accountsSettingsTIM = generalSettingsLayout.GetByTypeOfContent(typeof(AccountsSettingsViewModel));
            accountsSettingsTIM.IsSelected = true;
            return accountsSettingsTIM.Content as AccountsSettingsViewModel;
        }

        private void OpenCatalog() 
        {
            LeftPanel.GetByContentType(typeof(CatalogViewModel)).IsSelected = true;
        }


        #endregion Private Methods
    }
}
