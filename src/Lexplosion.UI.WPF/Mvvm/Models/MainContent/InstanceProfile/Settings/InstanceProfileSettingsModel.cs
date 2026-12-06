using Lexplosion.Core.Tools;
using Lexplosion.Global;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Tools;
using Lexplosion.UI.WPF.Mvvm.Models.Mvvm.InstanceModel;
using Microsoft.VisualBasic.Devices;
using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Lexplosion.UI.WPF.Mvvm.Models.MainContent.InstanceProfile.Settings
{
    public sealed class InstanceProfileSettingsModel : ObservableModelBase
    {
        public static event Action<bool, string> ConsoleParameterChanged;

        public override event Action<object> Notify;

        private InstanceModelBase _instanceModel;
        private Lexplosion.Logic.Settings _instanceSettings;
        private Lexplosion.Logic.Settings _instanceSettingsCopy;

        private readonly ComputerInfo ci = new ComputerInfo();


        #region Properties


        public Lexplosion.Logic.Settings InstanceSettings
        {
            get => _instanceSettings; set
            {
                _instanceSettings = value;
                OnPropertyChanged();
            }
        }


        #region WindowProperties


        public string SelectedResolution
        {
            get => $"{WindowWidth}x{WindowHeight}"; set
            {
                if (!WindowsResolutionTools.TryParseResolution(value, out var width, out var height))
                    return;

                if (InstanceSettings.WindowWidth == width && InstanceSettings.WindowHeight == height)
                    return;

                InstanceSettings.WindowWidth = width;
                InstanceSettings.WindowHeight = height;
                _instanceSettingsCopy.WindowWidth = width;
                _instanceSettingsCopy.WindowHeight = height;
                _instanceModel.Settings = _instanceSettingsCopy;

                OnPropertyChanged(nameof(WindowWidth));
                OnPropertyChanged(nameof(WindowHeight));
                OnPropertyChanged(nameof(ScreenResolution));
                OnPropertyChanged();
            }
        }

        public IEnumerable<string> Resolutions { get; }


        public uint WindowHeight
        {
            get => (uint)(InstanceSettings.WindowHeight); set
            {
                if (InstanceSettings.WindowHeight == value)
                    return;

                InstanceSettings.WindowHeight = value;
                _instanceSettingsCopy.WindowHeight = value;
                _instanceModel.Settings = _instanceSettingsCopy;
                OnPropertyChanged();
                OnPropertyChanged(nameof(SelectedResolution));
                OnPropertyChanged(nameof(ScreenResolution));
            }
        }

        public uint WindowWidth
        {
            get => (uint)(InstanceSettings.WindowWidth); set
            {
                if (InstanceSettings.WindowWidth == value)
                    return;

                InstanceSettings.WindowWidth = value;
                _instanceSettingsCopy.WindowWidth = value;
                _instanceModel.Settings = _instanceSettingsCopy;
                OnPropertyChanged();
                OnPropertyChanged(nameof(SelectedResolution));
                OnPropertyChanged(nameof(ScreenResolution));
            }
        }

        public string ScreenResolution
        {
            get => SelectedResolution;
            set => SelectedResolution = value;
        }


        #endregion WindowProperties


        #region RamProperties


        public ulong TotalPhysicalMemoryMb { get; }

        public ulong RamStep { get; }


        public uint Xmx
        {
            get => (uint)InstanceSettings.Xmx; set
            {
                InstanceSettings.Xmx = value;
                _instanceSettingsCopy.Xmx = value;
                OnPropertyChanged();
                _instanceModel.Settings = _instanceSettingsCopy;
            }
        }

        public uint Xms
        {
            get => (uint)InstanceSettings.Xms; set
            {
                InstanceSettings.Xms = value;
                _instanceSettingsCopy.Xms = value;
                OnPropertyChanged();
                _instanceModel.Settings = _instanceSettingsCopy;
            }
        }


        #endregion RamProperties


        #region Java Properties


        public string JavaPath
        {
            get => InstanceSettings.JavaPath; set
            {
                var javaPathResult = JavaHelper.TryValidateJavaPath(value, out value);

                if (javaPathResult == JavaHelper.JavaPathCheckResult.Success || javaPathResult == JavaHelper.JavaPathCheckResult.EmptyOrNull)
                {
                    bool isCustomJava = javaPathResult == JavaHelper.JavaPathCheckResult.Success;
                    InstanceSettings.JavaPath = value;
                    _instanceSettingsCopy.JavaPath = value;
                    InstanceSettings.IsCustomJava = isCustomJava;
                    _instanceSettingsCopy.IsCustomJava = isCustomJava;
                }

                Notify?.Invoke(javaPathResult);
                _instanceModel.Settings = _instanceSettingsCopy;
                OnPropertyChanged();
            }
        }


        /// <summary>
        /// Аргументы для Minecraft
        /// </summary>
        public string MinecraftArgs
        {
            get => InstanceSettings.GameArgs; set
            {
                InstanceSettings.GameArgs = value;
                _instanceSettingsCopy.GameArgs = value;
                _instanceModel.Settings = _instanceSettingsCopy;
            }
        }

        /// <summary>
        /// Аргументы для JVM
        /// </summary>
        public string JVMArgs
        {
            get => _instanceSettingsCopy.JVMArgs ?? GlobalData.GeneralSettings.JVMArgs; set 
            {
                InstanceSettings.JVMArgs = value;
                _instanceSettingsCopy.JVMArgs = value;
                _instanceModel.Settings = _instanceSettingsCopy;
                OnPropertyChanged();
            }
        }

        public void OpenJvmArgsEditor()
        {
            var initialArgs = JVMArgs;
            _instanceModel.OpenJvmArgsEditor(initialArgs, result =>
            {
                if (result != initialArgs)
                    JVMArgs = result;
            });
        }

        public void ResetJvmArgs()
        {
            _instanceSettingsCopy.JVMArgs = null;
            InstanceSettings.JVMArgs = GlobalData.GeneralSettings.JVMArgs;
            _instanceModel.Settings = _instanceSettingsCopy;
            OnPropertyChanged(nameof(JVMArgs));
        }


        #endregion Java Properties


        #region Launcher Properties


        public bool IsShowConsole
        {
            get => (bool)InstanceSettings.IsShowConsole; set
            {
                InstanceSettings.IsShowConsole = value;
                _instanceSettingsCopy.IsShowConsole = value;
                OnPropertyChanged();
                _instanceModel.Settings = _instanceSettingsCopy;

                ConsoleParameterChanged?.Invoke(value == true, _instanceModel.LocalId);
            }
        }

        public bool IsHiddenMode
        {
            get => (bool)InstanceSettings.IsHiddenMode; set
            {
                InstanceSettings.IsHiddenMode = value;
                _instanceSettingsCopy.IsHiddenMode = value;
                OnPropertyChanged();
                _instanceModel.Settings = _instanceSettingsCopy;
            }
        }

        public bool IsAutoUpdate
        {
            get => (bool)InstanceSettings.IsAutoUpdate; set
            {
                InstanceSettings.IsAutoUpdate = value;
                _instanceSettingsCopy.IsAutoUpdate = value;
                OnPropertyChanged();
                _instanceModel.Settings = _instanceSettingsCopy;
            }
        }

        public bool? IsNightWorldSkinSystemEnabled
        {
            get => InstanceSettings.IsNightWorldSkinSystem; set
            {
                InstanceSettings.IsNightWorldSkinSystem = value;
                _instanceSettingsCopy.IsAutoUpdate = value;
                _instanceModel.Settings = _instanceSettingsCopy;
                OnPropertyChanged();
            }
        }


        #endregion Launcher Properties


        #endregion Properties


        #region Constructors


        public InstanceProfileSettingsModel(InstanceModelBase instanceModel)
        {
            _instanceModel = instanceModel;
            _instanceSettings = instanceModel.Settings;
            _instanceSettingsCopy = _instanceSettings.Copy();
            InstanceSettings.Merge(GlobalData.GeneralSettings, true);

            Resolutions = WindowsResolutionTools.GetAvaliableResolutionsToString();
            TotalPhysicalMemoryMb = (ci.TotalPhysicalMemory) / (1 << 20);
            RamStep = TotalPhysicalMemoryMb / 16;
        }


        #endregion Constructors


        #region Public Methods


        public void OpenJavaFolderBrowser(object obj)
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


        public void ResetJavaPath(object obj) { }


        #endregion Public Methods


    }
}
