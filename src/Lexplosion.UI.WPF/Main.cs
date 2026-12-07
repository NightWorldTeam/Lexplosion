using DiscordRPC;
using Hardcodet.Wpf.TaskbarNotification;
using Lexplosion.Global;
using Lexplosion.Logic.Management;
using Lexplosion.Logic.Management.Accounts;
using Lexplosion.Logic.Management.Instances;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Notifications;
using Lexplosion.UI.WPF.Core.Tools;
using Lexplosion.UI.WPF.Extensions;
using Lexplosion.UI.WPF.Mvvm.Models.MainContent.Content.GeneralSettings;
using Lexplosion.UI.WPF.Mvvm.Models.MainContent.InstanceProfile.Settings;
using Lexplosion.UI.WPF.Mvvm.ViewModels;
using Lexplosion.UI.WPF.Mvvm.ViewModels.Authorization;
using Lexplosion.UI.WPF.Mvvm.Views.Windows;
using Lexplosion.UI.WPF.Properties;
using Lexplosion.UI.WPF.Core.Threading;
using Lexplosion.UI.WPF.TrayMenu;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media.Animation;

#if DEBUG
using Lexplosion.QA;
#endif

namespace Lexplosion.UI.WPF
{
    public enum HeaderState
    {
        Left,
        Right,
        Top,
    }

    internal static class RuntimeApp
    {
        internal const string ResourcePath = "pack://application:,,,/Resources/";
        internal const string AssetsPath = "pack://application:,,,/Assets/";
        internal const string ControlsPath = "pack://application:,,,/Controls/";

        internal static event Action MainWindowShowed;

        private static App _app = new App();

        private static double _leftPos;
        private static double _topPos;

        private static SplashWindow _splashWindow;
        private static double _splashWindowLeft;
        private static double _splashWindowTop;
        private static TaskbarIcon _nofityIcon;
        private static LaunchGame _activeGameManager;

        public static HeaderState HeaderState;
        public static event Action TrayMenuElementClicked;
        public static event Action TrayContextMenuOpened;
        internal static bool IsTrayMenuOpen => _nofityIcon?.ContextMenu?.IsOpen == true;

#if DEBUG
        private static UiStallMonitor _uiStallMonitor;
        private static UiInputLatencyMonitor _uiInputLatencyMonitor;
        private static UiDispatcherWorkMonitor _uiDispatcherWorkMonitor;
        private static UiFrameProbe _uiFrameProbe;
#endif
        internal static AppCore _appCore;
        internal static string[] ResourceNames;

        public static ICollection<INotification> Notification = new ObservableCollection<INotification>();

        [STAThread]
        internal static void Main()
        {
            //SetupTestEnviroment();
            //return;
            // Подписываемся на эвент для загрузки всех строенных dll'ников
            AppDomain.CurrentDomain.AssemblyResolve += AssemblyResolve;
            App.ApplyRenderingMode(Settings.Default.SoftwareRendering);
            App.Current.DispatcherUnhandledException += (sender, args) =>
            {
                Debug.WriteLine(args.Exception);
                Runtime.DebugWrite(args.Exception);
            };

#if DEBUG
            // Debug-only local telemetry; no code path starts probes in Release.
            // Local, opt-in QA telemetry. Never transmits data.
            bool qaEnabled = Environment.GetEnvironmentVariable("LEXPLOSION_QA") == "1";
            string qaPath = Path.Combine(
                LaunсherSettings.LauncherDataPath, "Diagnostics", "ui-performance.log");
            PerformanceTelemetry.Configure(qaEnabled, qaPath);
            if (qaEnabled)
                PerformanceTelemetry.Record("qa.launcher.start", 0);
            _uiStallMonitor = UiStallMonitor.Start(App.Current.Dispatcher);
            _uiInputLatencyMonitor = UiInputLatencyMonitor.Start(App.Current.Dispatcher);
            _uiDispatcherWorkMonitor = UiDispatcherWorkMonitor.Start(App.Current.Dispatcher);
            _uiFrameProbe = UiFrameProbe.Start();
#endif
            _appCore = new AppCore(new WpfUiDispatcher(App.Current.Dispatcher), new AppResources(App.Current.Resources), RestartApp);

            _app.Resources.MergedDictionaries.Add(new ResourceDictionary()
            {
                Source = new Uri(ResourcePath + "ThemesRegistry.xaml")
            });


            App.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            _splashWindow = new SplashWindow();
            _splashWindow.ChangeLoadingBoardPlaceholder();

            _splashWindowLeft = _splashWindow.Left;
            _splashWindowTop = _splashWindow.Top;

            _app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            Thread thread = new Thread(InitializedSystem);
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();

            App.Current.Run(_splashWindow);
        }

        private static void SetupTestEnviroment()
        {
            _app.Resources.MergedDictionaries.Add(new ResourceDictionary()
            {
                Source = new Uri(ControlsPath + "Controls.xaml")
            });

            _app.Resources.MergedDictionaries.Add(new ResourceDictionary()
            {
                Source = new Uri(ResourcePath + "ResourcesRegister.xaml")
            });

            _app.MainWindow = new TestWindow();
            _app.MainWindow.Show();
            _app.Run(_app.MainWindow);
        }

        public static string[] GetResourceNames()
        {
            var assembly = Assembly.GetExecutingAssembly();
            string resName = assembly.GetName().Name + ".g.resources";
            using (var stream = assembly.GetManifestResourceStream(resName))
            {
                using (var reader = new System.Resources.ResourceReader(stream))
                {
                    return reader.Cast<DictionaryEntry>().Select(entry =>
                             (string)entry.Key).ToArray();
                }
            }
        }

        public static void ChangeToolTipState(bool state)
        {
            Style style = (App.Current.Resources[state ? "DefaulToolTip" : "HiddenToolTip"] as Style);
            App.Current.Resources[typeof(ToolTip)] = style;
        }

        public static void ChangeSettingInitialShowDelay(int value)
        {
            App.Current.Resources["SettingInitialShowDelay"] = value;
        }

        public static void ChangeSettingBetweenShowDelay(int value)
        {
            App.Current.Resources["SettingBetweenShowDelay"] = value;
        }

        private static void SetMainWindow(bool firstLaunch = false)
        {
            ResourceNames = GetResourceNames();

            if (App.Current.MainWindow != null)
            {
                App.Current.MainWindow.Topmost = true;
            }

            // инициализируем mainViewModel.
            MainViewModel mainViewModel;
            if (!App.Current.Resources.TryGetValue("MainViewModel", out mainViewModel))
            {
                mainViewModel = new MainViewModel(_appCore);
                App.Current.Resources["MainViewModel"] = mainViewModel;
            }


            ViewModelBase viewmodel = mainViewModel;

            if (firstLaunch)
            {
                bool newUser = Runtime.IsFirtsLaunch;
                if (newUser)
                {
                    viewmodel = GetWelcomeViewModel(() => NavigateAfterWelcomePage(mainViewModel.ToMainMenu));
                }
                else
                {
                    NavigateAfterWelcomePage(mainViewModel.ToMainMenu);
                }
            }

            var mainWindow = new MainWindow(_appCore)
            {
                Left = App.Current.MainWindow.Left - 322,
                Top = App.Current.MainWindow.Top - 89,
                DataContext = viewmodel,
            };

            _leftPos = mainWindow.Left;
            _topPos = mainWindow.Top;

            if (firstLaunch)
            {
                Account.AccountDeleted += (account) =>
                {
                    if (Account.ListCount == 0)
                    {
                        mainWindow.DataContext = null;
                        mainWindow.DataContext = GetAuthorizationViewModel(mainViewModel.ToMainMenu);
                    }
                };

                // При первом запуске App.Current.MainWindow будет SplashWindow
                (App.Current.MainWindow as SplashWindow).SmoothClosing();
            }

            mainWindow.Show();
            App.Current.MainWindow = mainWindow;
        }

        private static void NavigateAfterWelcomePage(ICommand toMainMenu)
        {
            if (Account.List.Count() == 0)
            {
                GetAuthorizationViewModel(toMainMenu);
            }
            else
            {
                toMainMenu.Execute(null);
            }
        }

        private static ViewModelBase GetAuthorizationViewModel(ICommand toMainMenu)
        {
            ViewModelBase viewmodel = new AuthorizationMenuViewModel(_appCore, toMainMenu);
            _appCore.NavigationStore.CurrentViewModel = viewmodel;
            return viewmodel;
        }

        private static ViewModelBase GetWelcomeViewModel(Action navigate)
        {
            ViewModelBase welcomePageViewmodel = new WelcomeViewModel(_appCore, navigate);
            _appCore.NavigationStore.CurrentViewModel = welcomePageViewmodel;
            return welcomePageViewmodel;
        }

        private static void InitializedSystem()
        {
            ResourcesDictionariesRegister();

            App.Current.Dispatcher.Invoke(delegate ()
            {
                App.Current.Exit += Runtime.BeforeExit;
            });

            Runtime.ПереходВРежимЗавершения += CloseMainWindow;
            Runtime.OnExitEvent += ExitHandler;
            Runtime.OnUpdateStart += () => App.Current.Dispatcher.Invoke(() =>
            {
                //_splashWindow.ChangeLoadingBoardPlaceholder(true);
            });

            Runtime.OnLexplosionOpened += ShowMainWindow;

            Runtime.InitializedSystem((int)_splashWindowLeft, (int)_splashWindowTop);

            InitializedAccountSystem();

            _appCore.UIThread.Invoke(() =>
            {
                _appCore.Settings = new AppSettings(Runtime.ServicesContainer, GlobalData.GeneralSettings, _appCore.Resources);
            });

            // Выставляем язык
            LoadCurrentLanguage();
            // Встраеваем стили
            //App.Current.Dispatcher.Invoke(StylesInit);

            // инициализация окна уведомлений
            // InitializeNotificationWindow();

            var discordClient = InitDiscordApp();

            LaunchGame.OnGameProcessStarted += (LaunchGame gameManager) =>
            {
                _activeGameManager = gameManager;

                if (gameManager.ClientSettings.IsShowConsole == true)
                {
                    App.Current.Dispatcher.Invoke(() => ConsoleWindow.SetWindow(_appCore, gameManager));
                }
            };

            LaunchGame.OnGameStarted += (LaunchGame gameManager) => //подписываемся на эвент запуска игры
            {
                // если в настрйоках устанавлено что нужно скрывать лаунчер при запуске клиента, то скрывеам главное окно
                if (GlobalData.GeneralSettings.IsHiddenMode == true)
                {
                    CloseMainWindow();
                }

                // TODO: Translate
                discordClient?.SetPresence(new RichPresence()
                {
                    State = "Minecraft " + gameManager.GameVersion,
                    Details = string.Format((_appCore.Resources["InstanceDash_"] as string), gameManager.GameClientName),
                    Timestamps = Timestamps.Now,
                    Assets = new Assets()
                    {
                        LargeImageKey = "logo1"
                    }
                });
            };

            LaunchGame.OnGameStoped += (LaunchGame gameManager) => //подписываемся на эвент завершения игры
            {
                _activeGameManager = null;

                // если в настрйоках устанавлено что нужно скрывать лаунчер при запуске клиента, то показываем главное окно
                if (gameManager.ClientSettings.IsHiddenMode == true)
                {
                    ShowMainWindow();
                }

                discordClient?.SetPresence(new RichPresence()
                {
                    State = _appCore.Resources["MinecraftNotRunning"] as string,
                    Timestamps = Timestamps.Now,
                    Assets = new Assets()
                    {
                        LargeImageKey = "logo1"
                    }
                });
            };

            // Если в глобальных настройках включена консоль.
            GeneralSettingsModel.ConsoleParameterChanged += delegate (bool isShow)
            {
                if (isShow && _activeGameManager != null)
                {
                    App.Current.Dispatcher.Invoke(() => ConsoleWindow.SetWindow(_appCore, _activeGameManager));
                }
            };

            // Если в настройках сборки, включена консоль.
            InstanceProfileSettingsModel.ConsoleParameterChanged += delegate (bool isShow, string instanceId)
            {
                if (isShow && _activeGameManager != null && _activeGameManager.InstanceId == instanceId)
                {
                    App.Current.Dispatcher.Invoke(() => ConsoleWindow.SetWindow(_appCore, _activeGameManager));
                }
            };

            InstanceClient.LogoGenerator = ImageTools.GenerateRandomIcon;


            Thread.Sleep(800);

            _appCore.UIThread(() =>
            {
                App.Current.Resources["MainViewModel"] = new MainViewModel(_appCore);

                // Загружаем Интерфейс для tray
                _app.Resources.MergedDictionaries.Add(new ResourceDictionary()
                {
                    Source = new Uri(ResourcePath + "TrayView.xaml")
                });

                _nofityIcon = (TaskbarIcon)App.Current.FindResource("NofityIcon");
                _nofityIcon.PreviewTrayContextMenuOpen += OnPreviewTrayContextMenuOpen;

                SetMainWindow(true);
            });
        }

        /// <summary>
        /// Opens the tray menu using WPF mouse placement instead of the absolute
        /// coordinates supplied by the notification icon library.
        /// </summary>
        private static void OnPreviewTrayContextMenuOpen(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            var menu = _nofityIcon.ContextMenu;
            if (menu == null)
                return;

            var anchor = TrayMenuPlacement.GetAnchor(_nofityIcon);
            TrayContextMenuOpened?.Invoke();

            menu.UpdateDefaultStyle();
            menu.PlacementTarget = null;
            menu.Placement = PlacementMode.MousePoint;
            menu.PlacementRectangle = Rect.Empty;
            menu.HorizontalOffset = 0;
            menu.VerticalOffset = 0;
            TrayMenuPlacement.SetPointerGeometry(menu, null);
            menu.BeginAnimation(UIElement.OpacityProperty, null);
            var animate = AnimationPreferences.Enabled;
            menu.Opacity = animate ? 0 : 1;
            menu.IsOpen = true;
            menu.UpdateLayout();
            TrayMenuPlacement.TrackSize(menu, anchor);
            TrayMenuPlacement.Position(menu, anchor);

            if (animate)
            {
                menu.Opacity = 1;
                menu.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150))
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.Stop
                });
            }

            // The popup must receive foreground activation for outside clicks and Escape.
            if (PresentationSource.FromVisual(menu) is HwndSource source)
            {
                SetForegroundWindow(source.Handle);
            }

            menu.Focus();
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr window);

        private static void InitializedAccountSystem()
        {
            Runtime.TaskRun(() =>
            {
                var latestActiveAccount = Account.ActiveAccount;
                if (latestActiveAccount != null)
                {
                    var code = latestActiveAccount.Auth();
                    if (code != AuthCode.Successfully)
                    {
                        // TODO: тебе тут явно че-то делать надо
                    }
                    else
                    {
                        Account.SaveAll();
                    }
                }
            });
        }

        private static DiscordRpcClient InitDiscordApp()
        {
            DiscordRpcClient client = new DiscordRpcClient(LaunсherSettings.DiscordAppID);

            if (!client.Initialize())
            {
                return null;
            }

            client.SetPresence(new RichPresence()
            {
                State = _appCore.Resources["MinecraftNotRunning"] as string,
                Timestamps = Timestamps.Now,
                Assets = new Assets()
                {
                    LargeImageKey = "logo1"
                }
            });

            return client;
        }

        public static void ExitHandler()
        {
            App.Current.Dispatcher.Invoke(() =>
            {
                foreach (Window window in App.Current.Windows)
                {
                    window.Close();
                }

                _nofityIcon.Dispose();
            });
        }

        /// <summary>
        /// Открывает консоль текущего игрового процесса из меню трея.
        /// </summary>
        internal static void ShowGameConsole()
        {
            var gameManager = _activeGameManager;
            if (gameManager != null)
            {
                ConsoleWindow.SetWindow(_appCore, gameManager);
            }
        }

        public static void ShowMainWindow()
        {
            Runtime.CancelingExit();
            App.Current.Dispatcher.Invoke(() =>
            {

                if (App.Current.MainWindow == null)
                {
                    SetMainWindow(false);
                }
                else
                {
                    Lexplosion.Tools.NativeMethods.ShowProcessWindows(Runtime.CurrentProcess.MainWindowHandle);
                }
            });
        }

        public static void CloseMainWindow()
        {
            App.Current.Dispatcher.Invoke(() =>
            {
                if (App.Current.MainWindow != null)
                {
                    try
                    {
                        _leftPos = App.Current.MainWindow.Left;
                        _topPos = App.Current.MainWindow.Top;
                    }
                    catch { }

                    try
                    {
                        App.Current.MainWindow.Close();
                        App.Current.MainWindow = null;
                    }
                    catch { }
                }
            });
        }


		internal const string LangPath = AssetsPath + "langs/";

        // Не интерфейс, так как нужно переключать язык в рантайме
        internal static WpfLocalizationService _wpfLocalizationService;

		/// <summary>
		/// Создаёт <see cref="WpfLocalizationService"/>, загружает язык и регистрирует сервис
		/// в <see cref="Runtime.ServicesContainer"/>.
		/// </summary>
		public static void LoadCurrentLanguage()
		{
			_wpfLocalizationService = new WpfLocalizationService(
				Runtime.ServicesContainer.DataFilesService);

			Runtime.ServicesContainer.SetLocalizationService(_wpfLocalizationService);
		}

		private static void ResourcesDictionariesRegister()
		{
            _app.Resources.MergedDictionaries.Add(new ResourceDictionary()
            {
                Source = new Uri("pack://application:,,,/MarkdownWPF;component/Themes/MarkdownDefaultTheme.xaml")
            });
            _app.Resources.MergedDictionaries.Add(new ResourceDictionary()
            {
                Source = new Uri(ResourcePath + "MarkdownStyles.xaml")
            });
            // Languages //
            _app.Resources.MergedDictionaries.Add(new ResourceDictionary()
			{
				Source = new Uri(AssetsPath + "LanguagesRegister.xaml")
			});
			// TODO: Избавить Control от зависимости от цветов тем.
			// Controls //
			_app.Resources.MergedDictionaries.Add(new ResourceDictionary()
			{
				Source = new Uri(ControlsPath + "Controls.xaml")
			});
			// Resources //
			_app.Resources.MergedDictionaries.Add(new ResourceDictionary()
			{
				Source = new Uri(ResourcePath + "ResourcesRegister.xaml")
			});
			// DataTemplates //
			_app.Resources.MergedDictionaries.Add(new ResourceDictionary()
			{
				Source = new Uri("pack://application:,,,/DataTemplates.xaml")
			});
		}

        public static void TrayMenuElementClickExecute()
        {
            TrayMenuElementClicked?.Invoke();
        }

        private static void RestartApp()
        {
            try
            {
                Process.Start(Application.ResourceAssembly.Location);
                Runtime.KillApp();
            }
            catch (Exception e)
            {
                throw new Exception("Restart Launcher Error. " + e);
            }
        }

        private static Assembly AssemblyResolve(object sender, ResolveEventArgs args)
        {
            if (args.Name.Contains("Lexplosion.Core"))
            {
                return Assembly.Load(UnzipBytesArray(Resources.LexplosionCore));
            }

            if (args.Name.Contains("Newtonsoft.Json"))
            {
                return Assembly.Load(UnzipBytesArray(Resources.NewtonsoftJson));
            }

            if (args.Name.Contains("LumiSoft.Net"))
            {
                return Assembly.Load(UnzipBytesArray(Resources.LumiSoftNet));
            }

            if (args.Name.Contains("Tommy"))
            {
                return Assembly.Load(UnzipBytesArray(Resources.Tommy));
            }

            if (args.Name.Contains("Hardcodet.Wpf.TaskbarNotification"))
            {
                return Assembly.Load(UnzipBytesArray(Resources.TaskbarNotification));
            }

            if (args.Name.Contains("DiscordRPC"))
            {
                return Assembly.Load(UnzipBytesArray(Resources.DiscordRPC));
            }

            if (args.Name.Contains("VirtualizingWrapPanel"))
            {
                return Assembly.Load(UnzipBytesArray(Resources.VirtualizingWrapPanel));
            }

			if (args.Name.Contains("HtmlAgilityPack"))
			{
				return Assembly.Load(UnzipBytesArray(Resources.HtmlAgilityPack));
			}

			if (args.Name.Contains("Markdig"))
			{
				return Assembly.Load(UnzipBytesArray(Resources.Markdig));
			}

			if (args.Name.Contains("MarkdownWPF.Html"))
			{
				return Assembly.Load(UnzipBytesArray(Resources.MarkdownWPFHtml));
			}

			if (args.Name.Contains("MarkdownWPF"))
			{
				return Assembly.Load(UnzipBytesArray(Resources.MarkdownWPF));
			}

			if (args.Name.Contains("System.Linq.Dynamic.Core"))
			{
				return Assembly.Load(UnzipBytesArray(Resources.SystemLinqDynamicCore));
			}

			if (args.Name.Contains("System.Memory"))
			{
				return Assembly.Load(UnzipBytesArray(Resources.SystemMemory));
			}

			if (args.Name.Contains("System.Numerics.Vectors"))
			{
				return Assembly.Load(UnzipBytesArray(Resources.SystemNumericsVectors));
			}

			if (args.Name.Contains("System.Runtime.CompilerServices.Unsafe"))
			{
				return Assembly.Load(UnzipBytesArray(Resources.SystemRuntimeCompilerServicesUnsafe));
			}

			if (args.Name.Contains("System.Buffers"))
			{
				return Assembly.Load(UnzipBytesArray(Resources.SystemBuffers));
			}

			if (args.Name.Contains("System.IO.Compression"))
			{
				return Assembly.Load(Resources.Compression);
			}

            return null;
        }

        private static byte[] UnzipBytesArray(byte[] zipBytes)
        {
            // TODO: Использовать MemeryStream?
            using (Stream archivedBytes = new MemoryStream(zipBytes))
            {
                using (var zip = new ZipArchive(archivedBytes, ZipArchiveMode.Read))
                {
                    var entry = zip.Entries[0];
                    using (Stream stream = entry.Open())
                    {
                        using (MemoryStream fileBytes = new MemoryStream())
                        {
                            stream.CopyTo(fileBytes);
                            return fileBytes.ToArray();
                        }
                    }
                }
            }
        }

    }
}
