using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Objects;
using System.Collections.Generic;
using System.Windows.Input;

namespace Lexplosion.UI.WPF.Mvvm.ViewModels.Profile
{
    public sealed class ProfileLayoutViewModel : ViewModelBase
    {
        public IList<TabItemModel> Tabs { get; }
        public ViewModelBase Content { get; }
        public ICommand ToMainMenuCommand { get; }

        public ProfileLayoutViewModel(ViewModelBase friends, ICommand toMainMenu)
        {
            ToMainMenuCommand = toMainMenu;
            Content = friends;
            Tabs = new List<TabItemModel>
            {
                new() { Id = 1, Content = friends, TextKey = "Friends", IsSelected = true }
            };
        }
    }
}
