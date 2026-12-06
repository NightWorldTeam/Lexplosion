using Lexplosion.Logic.Objects;
using Lexplosion.UI.WPF.Commands;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Tools;
using Lexplosion.UI.WPF.Core.ViewModel;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Input;

namespace Lexplosion.UI.WPF.Mvvm.ViewModels.MainContent.ServerProfile
{
    public sealed class ServerProfileOverviewGalleryModel : ObservableObject
    {
        private readonly AppCore _appCore;
        public IReadOnlyList<string> Images { get; }

        public ServerProfileOverviewGalleryModel(AppCore appCore, MinecraftServerInstance minecraftServerInstance)
        {
            _appCore = appCore;
            Images = minecraftServerInstance.ImagesUrls?.Where(GalleryImageLoader.IsSupportedUrl).ToArray() ?? Array.Empty<string>();
        }

        public void OpenImage(object value)
        {
            _appCore.GalleryManager.ChangeContext(Images, value);
        }
    }

    public sealed class ServerProfileOverviewGalleryViewModel : ViewModelBase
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
    }
}
