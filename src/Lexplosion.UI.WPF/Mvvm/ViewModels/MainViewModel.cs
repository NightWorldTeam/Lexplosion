using Lexplosion.Global;
using Lexplosion.Logic.Management;
using Lexplosion.Logic.Management.Accounts;
using Lexplosion.Logic.Management.Instances;
using Lexplosion.Logic.Network;
using Lexplosion.Tools;
using Lexplosion.UI.WPF.Commands;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Modal;
using Lexplosion.UI.WPF.Mvvm.Models;
using Lexplosion.UI.WPF.Mvvm.Models.InstanceControllers;
using Lexplosion.UI.WPF.Mvvm.Models.Mvvm.InstanceModel;
using Lexplosion.UI.WPF.Mvvm.ViewModels.MainContent.MainMenu;
using Lexplosion.UI.WPF.Mvvm.ViewModels.Modal;
using Lexplosion.UI.WPF.Mvvm.ViewModels.ModalFactory;
using Lexplosion.UI.WPF.Mvvm.ViewModels.Profile;
using Lexplosion.UI.WPF.Mvvm.Views.Windows;
using Lexplosion.UI.WPF.Stores;
using Lexplosion.UI.WPF.TrayMenu;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Input;
using System.Windows.Threading;
using System.Threading.Tasks;

namespace Lexplosion.UI.WPF.Mvvm.ViewModels
{
    public sealed class MainViewModel : ViewModelBase
    {
        public static event Action AllVersionsLoaded;

        private readonly MainMenuLayoutViewModel _mainMenuLayoutViewModel;
        private readonly ClientsManager _clientsManager = Runtime.ClientsManager;

        public AppCore AppCore { get; private set; }


        #region Properties


        public MainModel Model { get; }

        /// <summary>
        /// Навигационное хранилище, хранит активный viewmodel для окна.
        /// </summary>
        internal INavigationStore NavigationStore { get; } = new NavigationStore();

        /// <summary>
        /// Выбранный в данный момент viewmodel для окна. 
        /// </summary>
        public ViewModelBase CurrentViewModel => NavigationStore.CurrentViewModel;

        internal ModalNavigationStore ModalNavigationStore { get => AppCore.ModalNavigationStore; }

        /// <summary>
        /// Выбранный в данный момент viewmodel для модального окна.
        /// </summary>
        public IModalViewModel CurrentModalViewModel => ModalNavigationStore.CurrentViewModel;

        /// <summary>
        /// Открыто ли модальное окно.
        /// </summary>
        public bool IsModalOpen { get => ModalNavigationStore.CurrentViewModel != null; }
        public ThemeManagerViewModel SuspendedThemeManager => ModalNavigationStore.SuspendedViewModel as ThemeManagerViewModel;
        public bool IsThemePreviewing => SuspendedThemeManager != null;


        public NavigateCommand<ViewModelBase> ToMainMenu { get; }


        // Данное свойство содержит в себе версии игры.
        // Является static, т.к эксемпляр MainViewModel создаётся в единственном эксемляре, в начале запуска лаунчер, до появляния начального окна.

        /// <summary>
        /// Все версии без снапшотов.
        /// </summary>
        public static MinecraftVersion[] ReleaseGameVersions { get; private set; }

        /// <summary>
        /// Все версии включая снапшоты.
        /// </summary>
        public static MinecraftVersion[] AllGameVersions { get; private set; }


        private GlobalLoadingArgs _globalLoadingArgs;
        public GlobalLoadingArgs GlobalLoadingArgs
        {
            get => _globalLoadingArgs; set
            {
                _globalLoadingArgs = value;
                OnPropertyChanged();
            }
        }


        #endregion Properties


        #region Commands


        private RelayCommand _showMainWindowCommand;
        public ICommand ShowMainWindowCommand
        {
            get => RelayCommand.GetCommand(ref _showMainWindowCommand, (obj) =>
            {
                RuntimeApp.ShowMainWindow();
                InitTrayComponents();
            });
        }


        #endregion Commands


        public ICommand ViewProfileCommand { get; }


        #region Constructors


        static MainViewModel()
        {
            PreLoadGameVersions();
        }

        public MainViewModel(AppCore appCore)
        {
            AppCore = appCore;

            appCore.GlobalLoadingStarted += (val) =>
            {
                GlobalLoadingArgs = val;
            };

            Model = new MainModel(appCore, _clientsManager);

            SubscribeToOpenModpackEvent();

            NavigationStore = appCore.NavigationStore;

            // так как грузится в отдельном потоке, может загрузится позже чем создатся экземпляр класса InstanceFactory!!!
            ModalNavigationStore.CurrentViewModelChanged += Instance_CurrentViewModelChanged;
            NavigationStore.CurrentViewModelChanged += NavigationStore_CurrentViewModelChanged;

            _mainMenuLayoutViewModel = new MainMenuLayoutViewModel(appCore, Model, _clientsManager);
            Model.SetToAuthorization(_mainMenuLayoutViewModel.OpenAccountFactory);

            // Register Modal Window Contents
            ModalNavigationStore.RegisterAbstractFactory(
                typeof(InstanceFactoryViewModel),
                new ModalInstanceCreatorFactory(appCore,
                    Model.StartImport,
                    Model.GetActiveImports,
                    (Model.LibraryController as LibraryController)!,
                    Model.InstanceSharesController, 
                    _mainMenuLayoutViewModel.OpenAccountFactory));

            ToMainMenu = new NavigateCommand<ViewModelBase>(NavigationStore, () => _mainMenuLayoutViewModel);

            ViewProfileCommand = _mainMenuLayoutViewModel.LeftPanel.ViewFriendsCommand;

            InitTrayComponents();
            RuntimeApp.TrayMenuElementClicked += InitTrayComponents;
            // Обновляем элементы меню, так как ContextMenu находится в другом визуальном дереве
            // и через DynamicResource обновление просто не сделать
            RuntimeApp.TrayContextMenuOpened += InitTrayComponents;
            RuntimeApp.TrayContextMenuOpened += RefreshTrayServerStatus;
            Model.TrayInstancesChanged += OnTrayInstancesChanged;
            Properties.Settings.Default.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName?.StartsWith("TrayShow", StringComparison.Ordinal) == true)
                {
                    OnTrayInstancesChanged();
                }
            };

            //ModalNavigationStore.Open(new ErrorViewerViewModel(["test/test.org not found", "test-pc/test-pc.org not found"]));
        }


        #endregion Constructors


        private void Instance_CurrentViewModelChanged()
        {
            OnPropertyChanged(nameof(CurrentModalViewModel));
            OnPropertyChanged(nameof(IsModalOpen));
            OnPropertyChanged(nameof(SuspendedThemeManager));
            OnPropertyChanged(nameof(IsThemePreviewing));
        }

        private void NavigationStore_CurrentViewModelChanged()
        {
            OnPropertyChanged(nameof(CurrentViewModel));
        }


        #region Private Methods


        /// <summary>
        /// Метод в отдельном потоке загружает данные о версии игры.
        /// После данные заносятся в статичный неизменяемый лист [ImmutableList] - _releaseGameVersions. 
        /// </summary>
        private static void PreLoadGameVersions()
        {
            Lexplosion.Runtime.TaskRun(() =>
            {
                var versionsList = Runtime.ServicesContainer.MinecraftService.GetVersionsList();
                var releaseOnlyVersions = new List<MinecraftVersion>();
                var allVersions = new MinecraftVersion[versionsList.Count];
                var i = 0;

                foreach (var version in versionsList)
                {
                    if (version.type == "release")
                    {
                        var minecraftVersion = new MinecraftVersion(version.id, MinecraftVersion.VersionType.Release);
                        allVersions[i] = minecraftVersion;
                        releaseOnlyVersions.Add(minecraftVersion);
                    }
                    else
                    {
                        allVersions[i] = new MinecraftVersion(version.id, MinecraftVersion.VersionType.Snapshot);
                    }
                    i++;

                }
                ReleaseGameVersions = releaseOnlyVersions.ToArray();
                AllGameVersions = allVersions;

                AllVersionsLoaded?.Invoke();
            });
        }


        private void SubscribeToOpenModpackEvent()
        {
            CommandReceiver.OpenModpackPage += delegate (string modpackId)
            {
                InstanceClient instanceClient = _clientsManager.GetInstance(InstanceSource.Nightworld, modpackId);
                if (instanceClient != null)
                {
                    InstanceModelBase viewModel = Model.LibraryController.Instances.FirstOrDefault(i => i.CheckInstanceClient(instanceClient));
                    if (viewModel == null)
                    {
                        viewModel = Model.CatalogController.Instances.FirstOrDefault(i => i.CheckInstanceClient(instanceClient));

                        if (viewModel == null)
                        {
                            var args = new InstanceModelArgs(AppCore, instanceClient, Model.Export, Model.SetRunningGame);
                            viewModel = new InstanceModelBase(args);
                        }
                    }
                    _mainMenuLayoutViewModel.ToInstanceProfile(viewModel);
                    NativeMethods.ShowProcessWindows(Runtime.CurrentProcess.MainWindowHandle);
                }
            };
        }


        #endregion Private Methods


        internal void InitTrayComponents()
        {
            App.Current.Dispatcher.Invoke(() =>
            {
                RefreshTrayComponents(true);
            });
        }

        private int _trayRefreshPending;

        /// <summary>
        /// Coalesces instance state changes on the UI dispatcher without rebuilding
        /// the menu for progress updates or while the popup is closed.
        /// </summary>
        private void OnTrayInstancesChanged()
        {
            if (System.Threading.Interlocked.Exchange(ref _trayRefreshPending, 1) != 0)
                return;

            App.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                System.Threading.Interlocked.Exchange(ref _trayRefreshPending, 0);
                if (!RuntimeApp.IsTrayMenuOpen)
                    return;

                RefreshTrayComponents(false);
            }));
        }

        /// <summary>
        /// Updates all tray sections from a single snapshot of active instances.
        /// </summary>
        private void RefreshTrayComponents(bool rebuildMenu)
        {
            var settings = Properties.Settings.Default;
            var activeDownloads = Model.FindDownloadingGames();
            var activeGame = Model.FindRunningGame();
            var downloads = settings.TrayShowDownloads ? activeDownloads : Array.Empty<InstanceModelBase>();

            if (!TrayDownloads.SequenceEqual(downloads))
            {
                TrayDownloads = downloads;
                OnPropertyChanged(nameof(TrayDownloads));
                OnPropertyChanged(nameof(TrayHasMultipleDownloads));
            }

            var running = settings.TrayShowRunningGame ? activeGame : null;
            if (rebuildMenu || !ReferenceEquals(TrayRunningGame, running))
            {
                InitTrayComponentsInternal(running);
            }

            RefreshTrayQuickLaunch(activeGame == null && activeDownloads.Length == 0);
        }

        public ObservableCollection<TrayComponentBase> TrayComponents { get; } = new();

        public InstanceModelBase[] TrayDownloads { get; private set; } = Array.Empty<InstanceModelBase>();

        public bool TrayHasMultipleDownloads => TrayDownloads.Length > 1;

        public InstanceModelBase[] TrayRecentGames { get; private set; } = Array.Empty<InstanceModelBase>();
        public InstanceModelBase[] TrayFavoriteGames { get; private set; } = Array.Empty<InstanceModelBase>();
        public InstanceModelBase TrayLastGame => TrayRecentGames.FirstOrDefault();
        public InstanceModelBase[] TrayOtherRecentGames => TrayRecentGames.Skip(1).ToArray();
        public bool TrayHasRecentGames => TrayRecentGames.Length > 0;
        public bool TrayHasOtherRecentGames => TrayRecentGames.Length > 1;
        public bool TrayHasFavoriteGames => TrayFavoriteGames.Length > 0;
        public bool TrayHasQuickLaunch => TrayHasRecentGames || TrayHasFavoriteGames;

        /// <summary>
        /// Keeps quick-launch controls out of the menu while an instance is busy,
        /// even if its active status block is disabled in preferences.
        /// </summary>
        private void RefreshTrayQuickLaunch(bool idle)
        {
            var recent = idle && Properties.Settings.Default.TrayShowRecent ? Model.FindTrayGames(false) : Array.Empty<InstanceModelBase>();
            var favorites = idle && Properties.Settings.Default.TrayShowFavorites ? Model.FindTrayGames(true) : Array.Empty<InstanceModelBase>();

            if (!TrayRecentGames.SequenceEqual(recent))
            {
                TrayRecentGames = recent;
                OnPropertyChanged(nameof(TrayRecentGames));
                OnPropertyChanged(nameof(TrayLastGame));
                OnPropertyChanged(nameof(TrayOtherRecentGames));
                OnPropertyChanged(nameof(TrayHasRecentGames));
                OnPropertyChanged(nameof(TrayHasOtherRecentGames));
                OnPropertyChanged(nameof(TrayHasQuickLaunch));
            }

            if (!TrayFavoriteGames.SequenceEqual(favorites))
            {
                TrayFavoriteGames = favorites;
                OnPropertyChanged(nameof(TrayFavoriteGames));
                OnPropertyChanged(nameof(TrayHasFavoriteGames));
                OnPropertyChanged(nameof(TrayHasQuickLaunch));
            }
        }

        private RelayCommand _trayLaunchCommand;
        public ICommand TrayLaunchCommand
        {
            get => RelayCommand.GetCommand<InstanceModelBase>(ref _trayLaunchCommand, LaunchTrayInstance);
        }

        private void LaunchTrayInstance(InstanceModelBase instance)
        {
            if (instance == null || !instance.InLibrary || instance.State != StateType.Default ||
                instance.AnyProcessActive || Model.FindRunningGame() != null || Model.FindDownloadingGames().Length != 0)
                return;

            RuntimeApp.TrayMenuElementClickExecute();

            if (!instance.IsInstalled)
            {
                instance.Download();
                return;
            }

            instance.Run();
        }

        private RelayCommand _cancelTrayDownloadCommand;
        public ICommand CancelTrayDownloadCommand
        {
            get => RelayCommand.GetCommand<InstanceModelBase>(ref _cancelTrayDownloadCommand, CancelTrayDownload);
        }

        private static void CancelTrayDownload(InstanceModelBase instance)
        {
            if (instance == null || instance.DownloadCancelling || instance.State == StateType.DownloadInCancellation)
                return;

            if (instance.ImportData.HasValue || instance.IsShareDownloading)
            {
                instance.CancelByImportData();
            }

            instance.CancelDownload();
        }

        public InstanceModelBase TrayRunningGame { get; private set; }

        public bool TrayHasRunningGame => TrayRunningGame != null;

        private bool? _trayServerOnline;
        private bool _trayServerCheckInProgress;
        private DateTime _trayServerCheckedAt;

        /// <summary>
        /// Доступность API NightWorld. Null означает, что проверка ещё не выполнена.
        /// </summary>
        public bool? TrayServerOnline
        {
            get => _trayServerOnline;
            private set
            {
                if (_trayServerOnline == value)
                    return;

                _trayServerOnline = value;
                OnPropertyChanged();
            }
        }

        private async void RefreshTrayServerStatus()
        {
            if (_trayServerCheckInProgress || DateTime.UtcNow - _trayServerCheckedAt < TimeSpan.FromSeconds(30))
                return;

            _trayServerCheckInProgress = true;

            try
            {
                TrayServerOnline = await Task.Run(() => Runtime.ServicesContainer.NwApi.ServerIsOnline());
            }
            catch (Exception ex)
            {
                Runtime.DebugWrite("NightWorld status check failed: " + ex.GetType().Name);
                TrayServerOnline = null;
            }
            finally
            {
                _trayServerCheckedAt = DateTime.UtcNow;
                _trayServerCheckInProgress = false;
            }
        }

        private void InitTrayComponentsInternal(InstanceModelBase instanceModel)
        {
            App.Current.Dispatcher.Invoke(() =>
            {
                var resources = AppCore.Resources;

                TrayRunningGame = instanceModel;
                OnPropertyChanged(nameof(TrayRunningGame));
                OnPropertyChanged(nameof(TrayHasRunningGame));
                TrayComponents.Clear();

                if (instanceModel != null)
                {
                    TrayComponents.Add(new TrayButton(8, (string)resources["Console"], RuntimeApp.ShowGameConsole, "Console")
                    {
                        IsEnabled = true
                    });
                    TrayComponents.Add(new TrayButton(9, (string)resources["TrayOpenInstanceFolder"], instanceModel.OpenFolder, "Folder")
                    {
                        IsEnabled = true
                    });
                    TrayComponents.Add(new TrayButton(0, (string)resources["CloseInstance"], instanceModel.Close, "Close")
                    {
                        IsEnabled = true
                    });
                }

                TrayComponents.Add(new TrayButton(1, (string)resources["TrayHideLauncher"], RuntimeApp.CloseMainWindow)
                {
                    IsEnabled = App.Current.MainWindow?.GetType() == typeof(MainWindow)
                });
                TrayComponents.Add(new TrayButton(2, (string)resources["MaximizeLauncher"], RuntimeApp.ShowMainWindow)
                {
                    IsEnabled = App.Current.MainWindow?.GetType() != typeof(MainWindow)
                });
                TrayComponents.Add(new TrayButton(3, (string)resources["TrayReloadMultiplayer"], LaunchGame.RebootOnlineGame)
                {
                    IsEnabled = Account.ActiveAccount != null && Account.ActiveAccount.AccountType == AccountType.NightWorld
                });
                TrayComponents.Add(new TrayButton(4, (string)resources["ContactSupport"], ContentSupport)
                {
                    IsEnabled = true
                });
                TrayComponents.Add(new TrayButton(6, (string)resources["TrayOpenLauncherFolder"], OpenLauncherFolder)
                {
                    IsEnabled = true
                });
                TrayComponents.Add(new TrayButton(5, (string)resources["Close"], Runtime.KillApp)
                {
                    IsEnabled = true
                });
            });
        }

        /// <summary>
        /// Открывает настроенную директорию лаунчера в проводнике.
        /// </summary>
        private void OpenLauncherFolder()
        {
            try
            {
                var path = GlobalData.GeneralSettings.GamePath;
                Directory.CreateDirectory(path);
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Runtime.DebugWrite("Unable to open launcher folder: " + ex);
                AppCore.MessageService.Error("TrayOpenLauncherFolderFailed", true);
            }
        }

        void ContentSupport()
        {
            try
            {
                Process.Start(Constants.VKGroupToChatUrl);
            }
            catch
            {

            }
        }
    }
}
