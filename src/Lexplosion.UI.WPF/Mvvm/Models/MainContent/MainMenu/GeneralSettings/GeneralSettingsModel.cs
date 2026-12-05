using Lexplosion.Core.Tools;
using Lexplosion.Global;
using Lexplosion.Logic.FileSystem;
using Lexplosion.Logic.Management.Instances;
using Lexplosion.Tools;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Notifications;
using Lexplosion.UI.WPF.Core.Services;
using Lexplosion.UI.WPF.Core.Tools;
using Lexplosion.UI.WPF.Mvvm.ViewModels.Modal;
using Microsoft.VisualBasic.Devices;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net.Http.Headers;
using System.Windows.Forms;

namespace Lexplosion.UI.WPF.Mvvm.Models.MainContent.Content.GeneralSettings
{
	public sealed class GeneralSettingsModel : ObservableModelBase
	{
		public static event Action<bool> ConsoleParameterChanged;

		public override event Action<object> Notify;

		private readonly AppCore _appCore;
		private readonly ComputerInfo ci = new ComputerInfo();
		private readonly ClientsManager _clientsManager = Runtime.ClientsManager;
		private readonly DataFilesManager _dataFilesManager = Runtime.ServicesContainer.DataFilesService;
		private readonly WithDirectory _withDirectory = Runtime.ServicesContainer.DirectoryService;

		public IEnumerable<string> Resolutions { get; }


		#region Resolution


		public string SelectedResolution
		{
			get => $"{WindowWidth}x{WindowHeight}"; set
			{
				if (!WindowsResolutionTools.TryParseResolution(value, out var width, out var height))
					return;

				var settings = GlobalData.GeneralSettings;
				if (settings.WindowWidth == width && settings.WindowHeight == height)
					return;

				settings.WindowWidth = width;
				settings.WindowHeight = height;
				_dataFilesManager.SaveSettings(settings);

				OnPropertyChanged(nameof(WindowWidth));
				OnPropertyChanged(nameof(WindowHeight));
				OnPropertyChanged();
			}
		}


		#endregion Resolution


		#region Ram


		public ulong TotalPhysicalMemoryMb { get; }

		public ulong RamStep { get; }


		#endregion Ram


		#region Properties


		public string SystemPath
		{
			get => GlobalData.GeneralSettings.GamePath.Replace('\\', '/'); set
			{
				var isCorrectPath = DirectoryHelper.DirectoryNameIsValid(value);

				if (isCorrectPath)
				{
					GlobalData.GeneralSettings.GamePath = _dataFilesManager.CreateAcceptableGamePath(value, out bool newDirIsEmpty);
					OnPropertyChanged();
					_dataFilesManager.SaveSettings(GlobalData.GeneralSettings);

					bool copyEntireOldDirectory = false;

					if (_clientsManager.LibrarySize > 0 && newDirIsEmpty)
					{
						var entireDirectoryCopyModal = new ConfirmActionViewModel(
							_appCore.Resources["DirectoryTransfer"] as string,
							string.Format(_appCore.Resources["DirectoryTransferDescription"] as string),
							_appCore.Resources["DirectoryTransferAgreeButtonText"] as string,
							(obj) =>
							{
								copyEntireOldDirectory = true;
								DirectoryTransfer();
							});

						entireDirectoryCopyModal.Closed += () =>
						{
							if (!copyEntireOldDirectory)
							{
								_appCore.NotificationService.Notify(new SimpleNotification(
									_appCore.Resources["RestartLauncher"] as string,
									_appCore.Resources["RestartLauncherDescription"] as string)
									);
							}
						};

						_appCore.ModalNavigationStore.Open(entireDirectoryCopyModal);
					}
					else
					{
						_appCore.NotificationService.Notify(new SimpleNotification(
									_appCore.Resources["RestartLauncher"] as string,
									_appCore.Resources["RestartLauncherDescription"] as string)
									);
					}
				}
			}
		}

		public uint WindowHeight
		{
			get => (uint)GlobalData.GeneralSettings.WindowHeight; set
			{
				if (GlobalData.GeneralSettings.WindowHeight == value)
					return;

				GlobalData.GeneralSettings.WindowHeight = value;
				OnPropertyChanged();
				OnPropertyChanged(nameof(SelectedResolution));
				_dataFilesManager.SaveSettings(GlobalData.GeneralSettings);
			}
		}

		public uint WindowWidth
		{
			get => (uint)GlobalData.GeneralSettings.WindowWidth; set
			{
				if (GlobalData.GeneralSettings.WindowWidth == value)
					return;

				GlobalData.GeneralSettings.WindowWidth = value;
				OnPropertyChanged();
				OnPropertyChanged(nameof(SelectedResolution));
				_dataFilesManager.SaveSettings(GlobalData.GeneralSettings);
			}
		}

		public uint Xmx
		{
			get => (uint)GlobalData.GeneralSettings.Xmx; set
			{
				if (GlobalData.GeneralSettings.Xmx == value)
					return;

				GlobalData.GeneralSettings.Xmx = value;
				OnPropertyChanged();
				_dataFilesManager.SaveSettings(GlobalData.GeneralSettings);
			}
		}

		public uint Xms
		{
			get => (uint)GlobalData.GeneralSettings.Xms; set
			{
				if (GlobalData.GeneralSettings.Xms == value)
					return;

				GlobalData.GeneralSettings.Xms = value;
				OnPropertyChanged();
				_dataFilesManager.SaveSettings(GlobalData.GeneralSettings);
			}
		}

		public bool? IsShowConsole
		{
			get => GlobalData.GeneralSettings.IsShowConsole; set
			{
				if (GlobalData.GeneralSettings.IsShowConsole == value)
					return;

				GlobalData.GeneralSettings.IsShowConsole = value;
				OnPropertyChanged();
				_dataFilesManager.SaveSettings(GlobalData.GeneralSettings);

				ConsoleParameterChanged?.Invoke(value == true);
			}
		}

        public bool EnableAnimations
        {
            get => Properties.Settings.Default.EnableAnimations;
            set
            {
                if (Properties.Settings.Default.EnableAnimations == value) return;
                Properties.Settings.Default.EnableAnimations = value;
                Properties.Settings.Default.Save();
                OnPropertyChanged();
            }
        }

        public bool TrayShowRunningGame
        {
            get => Properties.Settings.Default.TrayShowRunningGame; set
            {
                if (Properties.Settings.Default.TrayShowRunningGame == value)
                    return;

                Properties.Settings.Default.TrayShowRunningGame = value;
                Properties.Settings.Default.Save();
                OnPropertyChanged();
            }
        }

        public bool TrayShowDownloads
        {
            get => Properties.Settings.Default.TrayShowDownloads; set
            {
                if (Properties.Settings.Default.TrayShowDownloads == value)
                    return;

                Properties.Settings.Default.TrayShowDownloads = value;
                Properties.Settings.Default.Save();
                OnPropertyChanged();
            }
        }

        public bool TrayShowRecent
        {
            get => Properties.Settings.Default.TrayShowRecent; set
            {
                if (Properties.Settings.Default.TrayShowRecent == value)
                    return;

                Properties.Settings.Default.TrayShowRecent = value;
                Properties.Settings.Default.Save();
                OnPropertyChanged();
            }
        }

        public bool TrayShowFavorites
        {
            get => Properties.Settings.Default.TrayShowFavorites; set
            {
                if (Properties.Settings.Default.TrayShowFavorites == value)
                    return;

                Properties.Settings.Default.TrayShowFavorites = value;
                Properties.Settings.Default.Save();
                OnPropertyChanged();
            }
        }

		public bool? IsHiddenMode
		{
			get => GlobalData.GeneralSettings.IsHiddenMode; set
			{
				if (GlobalData.GeneralSettings.IsHiddenMode == value)
					return;

				GlobalData.GeneralSettings.IsHiddenMode = value;
				OnPropertyChanged();
				_dataFilesManager.SaveSettings(GlobalData.GeneralSettings);
			}
		}

		public bool? IsAutoUpdate
		{
			get => GlobalData.GeneralSettings.IsAutoUpdate; set
			{
				if (GlobalData.GeneralSettings.IsAutoUpdate == value)
					return;

				GlobalData.GeneralSettings.IsAutoUpdate = value;
				OnPropertyChanged();
				_dataFilesManager.SaveSettings(GlobalData.GeneralSettings);
			}
		}

		public bool? IsNightWorldSkinSystemEnabled
		{
			get => GlobalData.GeneralSettings.IsNightWorldSkinSystem; set
			{
				if (GlobalData.GeneralSettings.IsNightWorldSkinSystem == value)
					return;

				GlobalData.GeneralSettings.IsNightWorldSkinSystem = value;
				_dataFilesManager.SaveSettings(GlobalData.GeneralSettings);
				OnPropertyChanged();
			}
		}

		public bool? IsNightWorldClientEnabled
		{
			get => GlobalData.GeneralSettings.NwClientByDefault; set
			{
				if (GlobalData.GeneralSettings.NwClientByDefault == value)
					return;

				GlobalData.GeneralSettings.NwClientByDefault = value;
				_dataFilesManager.SaveSettings(GlobalData.GeneralSettings);
				OnPropertyChanged();
			}
		}

		public string JavaPath
		{
			get => GlobalData.GeneralSettings.JavaPath; set
			{
				var javaPathResult = JavaHelper.TryValidateJavaPath(value, out value);

				if (javaPathResult == JavaHelper.JavaPathCheckResult.Success)
				{
					GlobalData.GeneralSettings.JavaPath = value;
					GlobalData.GeneralSettings.IsCustomJava = true;
				}
				else if (javaPathResult == JavaHelper.JavaPathCheckResult.EmptyOrNull)
				{
					GlobalData.GeneralSettings.JavaPath = value;
					GlobalData.GeneralSettings.IsCustomJava = false;
				}

				Notify?.Invoke(javaPathResult);
				_dataFilesManager.SaveSettings(GlobalData.GeneralSettings);
				OnPropertyChanged();
			}
		}


		public string Java17Path
		{
			get => GlobalData.GeneralSettings.Java17Path; set
			{
				var javaPathResult = JavaHelper.TryValidateJavaPath(value, out value);

				if (javaPathResult == JavaHelper.JavaPathCheckResult.Success)
				{
					GlobalData.GeneralSettings.Java17Path = value;
					GlobalData.GeneralSettings.IsCustomJava17 = true;
				}
				else if (javaPathResult == JavaHelper.JavaPathCheckResult.EmptyOrNull)
				{
					GlobalData.GeneralSettings.Java17Path = value;
					GlobalData.GeneralSettings.IsCustomJava17 = false;
				}

				Notify?.Invoke(javaPathResult);
				_dataFilesManager.SaveSettings(GlobalData.GeneralSettings);
				OnPropertyChanged();
			}
		}

		public string MinecraftArgs
		{
			get => GlobalData.GeneralSettings.GameArgs; set
			{
				if (GlobalData.GeneralSettings.GameArgs == value)
					return;

				GlobalData.GeneralSettings.GameArgs = value;
				OnPropertyChanged();
				_dataFilesManager.SaveSettings(GlobalData.GeneralSettings);
			}
		}

		public string JVMArgs
		{
			get => GlobalData.GeneralSettings.JVMArgs; set
			{
				if (GlobalData.GeneralSettings.JVMArgs == value)
					return;

				GlobalData.GeneralSettings.JVMArgs = value;
				OnPropertyChanged();
				_dataFilesManager.SaveSettings(GlobalData.GeneralSettings);
			}
		}

		public void ResetJavaPath()
		{
			JavaPath = "";
		}


		public void ResetJava17Path()
		{
			Java17Path = "";
		}

		public void ResetGameDirectory()
		{
			SystemPath = LaunсherSettings.gamePath;
		}


		#endregion Properties


		#region Constructors


		public GeneralSettingsModel(AppCore appCore)
		{
			_appCore = appCore;
			Resolutions = WindowsResolutionTools.GetAvaliableResolutionsToString();
			TotalPhysicalMemoryMb = (ci.TotalPhysicalMemory) / (1 << 20);
			RamStep = TotalPhysicalMemoryMb / 16;
		}


		#endregion Constructors


		#region Public Methods


		public void OpenGameDirectoryFolderBrowser()
		{
			using (FolderBrowserDialog dialog = new FolderBrowserDialog())
			{
				dialog.SelectedPath = SystemPath.Replace('/', '\\');
				if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
				{
					SystemPath = dialog.SelectedPath;
				}
			}
		}

		public void OpenJavaFolderBrowser()
		{
			using (FolderBrowserDialog dialog = new FolderBrowserDialog())
			{
				dialog.SelectedPath = JavaPath.Replace('/', '\\');
				if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
				{
					JavaPath = dialog.SelectedPath;
				}
			}
		}

		public void OpenJava17FolderBrowser()
		{
			// TODO: может написать свой FolderBrowserDialog используя winforms и наследуясь от CommonDialog
			using (var dialog = new FolderBrowserDialog())
			{
				dialog.SelectedPath = Java17Path.Replace('/', '\\');
				if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
				{
					Java17Path = dialog.SelectedPath;
				}
			}
		}


		#endregion Public Methods


		#region Private Methods


		private void DirectoryTransfer()
		{
			_appCore.SetGlobalLoadingStatus(true, "DirectoryTransferLoading", true);

			Runtime.TaskRun(() =>
			{
				_withDirectory.SetNewDirectory(SystemPath);
				_appCore.MessageService.Success("SuccessDirectoryTransfer", true);
				_appCore.SetGlobalLoadingStatus(false);
				_appCore.NotificationService.Notify(new SimpleNotification(
					_appCore.Resources["RestartLauncher"] as string,
					_appCore.Resources["RestartLauncherDescription"] as string)
					);
			});
		}

		#endregion Private Methods
	}
}
