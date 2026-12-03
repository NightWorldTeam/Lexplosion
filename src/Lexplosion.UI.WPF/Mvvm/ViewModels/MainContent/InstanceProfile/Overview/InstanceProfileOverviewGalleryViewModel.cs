using Lexplosion.Logic.Objects;
using Lexplosion.Logic.Lifecycle;
using System.Threading;
using System.Windows.Threading;
using Lexplosion.UI.WPF.Commands;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.ViewModel;
using Lexplosion.UI.WPF.Core.Converters;
using Lexplosion.UI.WPF.Mvvm.Models.Mvvm.InstanceModel;
using System.Threading.Tasks;
using System.Windows.Input;

namespace Lexplosion.UI.WPF.Mvvm.ViewModels.MainContent.InstanceProfile
{
    public sealed class InstanceProfileOverviewGalleryModel : ObservableObject
    {
        private readonly AppCore _appCore;

        public InstanceModelBase InstanceModel { get; }

        private bool _isLoading;
        public bool IsLoading
        {
            get => _isLoading; private set
            {
                _isLoading = value;
                OnPropertyChanged();
            }
        }

        private Task _loadTask;
        private InstanceData _additionalData;

        public InstanceData AdditionalData => _additionalData;

        public Task EnsureLoadedAsync(CancellationToken cancellationToken)
        {
            if (_loadTask == null || _loadTask.IsFaulted || _loadTask.IsCanceled ||
                (_loadTask.IsCompleted && _additionalData == null))
                _loadTask = LoadAdditionalDataAsync(cancellationToken);

            return _loadTask;
        }

        private async Task LoadAdditionalDataAsync(CancellationToken cancellationToken)
        {
            IsLoading = true;
            try
            {
                var data = await InstanceModel.GetFullInfoAsync();
                cancellationToken.ThrowIfCancellationRequested();

                if (data?.Images != null)
                    await Task.Run(() => ImageToThumbnailConverter.PrepareThumbnails(data.Images), cancellationToken);

                await Dispatcher.Yield(DispatcherPriority.Background);
                cancellationToken.ThrowIfCancellationRequested();
                _additionalData = data;
                OnPropertyChanged(nameof(AdditionalData));
            }
            finally
            {
                IsLoading = false;
            }
        }

        public InstanceProfileOverviewGalleryModel(AppCore appCore, InstanceModelBase instanceModelBase)
        {
            _appCore = appCore;
            InstanceModel = instanceModelBase;
            IsLoading = true;
        }

        public void OpenImage(object value)
        {
            if (AdditionalData?.Images == null)
                return;

            _appCore.GalleryManager.ChangeContext(AdditionalData.Images, value);
        }
    }

    public sealed class InstanceProfileOverviewGalleryViewModel : ViewModelBase, IAsyncLoadable
    {
        public InstanceProfileOverviewGalleryModel Model { get; }


        private RelayCommand _openImageCommand;
        public ICommand OpenImageCommand
        {
            get => RelayCommand.GetCommand<object>(ref _openImageCommand, Model.OpenImage);
        }


        public InstanceProfileOverviewGalleryViewModel(AppCore appCore, InstanceModelBase instanceModelBase)
        {
            Model = new(appCore, instanceModelBase);
        }

        public Task EnsureLoadedAsync(CancellationToken cancellationToken = default)
        {
            return Model.EnsureLoadedAsync(cancellationToken);
        }
    }
}
