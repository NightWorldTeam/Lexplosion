using Lexplosion.Logic.Objects;
using Lexplosion.Logic.Lifecycle;
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Lexplosion.UI.WPF.Commands;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.ViewModel;
using Lexplosion.UI.WPF.Mvvm.Models.Mvvm.InstanceModel;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;

namespace Lexplosion.UI.WPF.Mvvm.ViewModels.MainContent.InstanceProfile
{
    public class InstanceProfileVersionsModel : ObservableObject
    {
        private Task _loadTask;

        public ObservableCollection<InstanceVersion> Versions { get; private set; } = new();

        public InstanceModelBase InstanceModel { get; }

        public bool IsLoading { get; private set; } = true;

        public InstanceProfileVersionsModel(InstanceModelBase instanceModelBase)
        {
            InstanceModel = instanceModelBase;
            InstanceModel.DownloadStarted += OnDownloadStarted;
            InstanceModel.DownloadComplited += OnInstanceVersionDownloadComplited;

        }

        internal void Detach()
        {
            InstanceModel.DownloadStarted -= OnDownloadStarted;
            InstanceModel.DownloadComplited -= OnInstanceVersionDownloadComplited;
        }

        public Task EnsureLoadedAsync(CancellationToken cancellationToken)
        {
            if (_loadTask == null || _loadTask.IsFaulted || _loadTask.IsCanceled)
                _loadTask = LoadAsync(cancellationToken);

            return _loadTask;
        }

        private async Task LoadAsync(CancellationToken cancellationToken)
        {
            IsLoading = true;
            OnPropertyChanged(nameof(IsLoading));

            try
            {
                var versions = await Task.Run(() => InstanceModel.GetInstanceVersions()?.ToArray() ?? Array.Empty<InstanceVersion>(), cancellationToken);
                await Dispatcher.Yield(DispatcherPriority.Background);
                cancellationToken.ThrowIfCancellationRequested();

                Versions = new(versions);
                if (InstanceModel.IsInstalled || InstanceModel.InLibrary)
                    UpdateVersionStates();

                if (InstanceModel.IsDownloading)
                {
                    var version = Versions.FirstOrDefault(i => i.Id == InstanceModel.ClientVersion);
                    if (version != null)
                        version.IsDownloading = true;
                }

                OnPropertyChanged(nameof(Versions));
            }
            finally
            {
                IsLoading = false;
                OnPropertyChanged(nameof(IsLoading));
            }
        }

        private void OnDownloadStarted()
        {
            if (Versions == null || Versions.Count() == 0)
                return;

            if (Versions.FirstOrDefault(i => i.IsDownloading) == null)
            {
                var version = Versions.FirstOrDefault(i => i.Id == InstanceModel.ClientVersion);

                if (version != null) 
                {
                    version.IsDownloading = true;
                }
            }
        }

        public void Install(InstanceVersion instanceVersion)
        {
            instanceVersion.IsDownloading = true;
            InstanceModel.Download(instanceVersion.Id);
        }

        private void OnInstanceVersionDownloadComplited(InstanceInit arg1, System.Collections.Generic.IEnumerable<string> arg2, bool arg3)
        {
            var version = Versions.FirstOrDefault(i => i.IsDownloading);
            if (version == null)
                return;

            version.IsDownloading = false;
            if (arg1 == InstanceInit.IsCancelled)
                version.CanInstall = true;
        }

        public void VisitWebsite(InstanceVersion instanceVersion)
        {
            if (InstanceModel.Source == InstanceSource.Modrinth)
            {
                System.Diagnostics.Process.Start($"{InstanceModel.WebsiteUrl}/version/{instanceVersion.VersionNumber}");
            }
            else if (InstanceModel.Source == InstanceSource.Curseforge)
            {
                System.Diagnostics.Process.Start($"{InstanceModel.WebsiteUrl}/files/{instanceVersion.Id}");
            }
        }

        #region Private Methods


        private void UpdateVersionStates()
        {
            foreach (var version in Versions)
            {
                version.CanInstall = true;
                if (version.Id == InstanceModel.ClientVersion && InstanceModel.IsInstalled)
                {
                    version.CanInstall = false;
                }
            }
        }


        #endregion Private Methoods
    }

    public class InstanceProfileVersionsViewModel : ViewModelBase, IAsyncLoadable
    {
        public InstanceProfileVersionsModel Model { get; }


        #region Commands


        private RelayCommand _installInstanceVersionCommand;
        public ICommand InstallInstanceVersionCommand
        {
            get => RelayCommand.GetCommand<InstanceVersion>(ref _installInstanceVersionCommand, Model.Install);
        }

        private RelayCommand _visitWebsiteCommand;
        public ICommand VisitWebsiteCommand
        {
            get => RelayCommand.GetCommand<InstanceVersion>(ref _visitWebsiteCommand, Model.VisitWebsite);
        }


        #endregion Commands


        public InstanceProfileVersionsViewModel(InstanceModelBase instanceModelBase)
        {
            Model = new(instanceModelBase);
        }

        public Task EnsureLoadedAsync(CancellationToken cancellationToken = default)
        {
            return Model.EnsureLoadedAsync(cancellationToken);
        }
    }
}
