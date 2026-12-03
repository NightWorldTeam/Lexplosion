using Lexplosion.Logic.Lifecycle;
using Lexplosion.Logic.Objects;
using Lexplosion.UI.WPF.Commands;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Converters;
using Lexplosion.UI.WPF.Core.ViewModel;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace Lexplosion.UI.WPF.Mvvm.ViewModels.MainContent.ServerProfile
{
    public sealed class ServerProfileOverviewGalleryModel : ObservableObject
    {
        private readonly AppCore _appCore;
        private readonly MinecraftServerInstance _server;
        private Task _loadTask;

        public BulkObservableCollection<byte[]> Images { get; } = new();
        public bool HasImages => Images.Count > 0;

        private bool _isLoading = true;
        public bool IsLoading
        {
            get => _isLoading;
            private set
            {
                _isLoading = value;
                OnPropertyChanged();
            }
        }

        public ServerProfileOverviewGalleryModel(AppCore appCore, MinecraftServerInstance minecraftServerInstance)
        {
            _appCore = appCore;
            _server = minecraftServerInstance;
        }

        public Task EnsureLoadedAsync(CancellationToken cancellationToken)
        {
            return _loadTask ??= LoadAsync(cancellationToken);
        }

        private async Task LoadAsync(CancellationToken cancellationToken)
        {
            try
            {
                var images = await Task.Run(() =>
                {
                    var result = _server.GetImages().ToArray();
                    ImageToThumbnailConverter.PrepareThumbnails(result);
                    return result;
                }, cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();
                Images.ReplaceAll(images);
                OnPropertyChanged(nameof(HasImages));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch (Exception error)
            {
                Runtime.DebugWrite("Server gallery load failed: " + error.GetType().Name);
            }
            finally
            {
                IsLoading = false;
            }
        }

        public void OpenImage(object value)
        {
            _appCore.GalleryManager.ChangeContext(Images, value);
        }
    }

    public sealed class ServerProfileOverviewGalleryViewModel : ViewModelBase, IAsyncLoadable
    {
        public ServerProfileOverviewGalleryModel Model { get; }

        private RelayCommand _openImageCommand;
        public ICommand OpenImageCommand
        {
            get => RelayCommand.GetCommand<object>(ref _openImageCommand, Model.OpenImage);
        }

        public ServerProfileOverviewGalleryViewModel(AppCore appCore, MinecraftServerInstance minecraftServerInstance)
        {
            Model = new(appCore, minecraftServerInstance);
        }

        public Task EnsureLoadedAsync(CancellationToken cancellationToken = default(CancellationToken))
        {
            return Model.EnsureLoadedAsync(cancellationToken);
        }
    }
}
