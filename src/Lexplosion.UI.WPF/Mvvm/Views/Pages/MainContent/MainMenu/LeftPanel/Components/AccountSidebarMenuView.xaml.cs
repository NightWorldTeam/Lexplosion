using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Lexplosion.UI.WPF.Mvvm.ViewModels.MainContent.MainMenu;

namespace Lexplosion.UI.WPF.Mvvm.Views.Pages.MainContent.MainMenu.LeftPanel.Components
{
    /// <summary>
    /// Interaction logic for AccountSidebarMenuView.xaml
    /// </summary>
    public partial class AccountSidebarMenuView : UserControl
    {
        public AccountSidebarMenuView()
        {
            InitializeComponent();
        }

        private void OnOpenSkinManager(object sender, RoutedEventArgs e)
        {
            if (DataContext is not LeftPanelViewModel viewModel)
                return;

            // Popup content has a separate visual tree. Close it before showing the modal.
            if (Parent is Popup popup)
                popup.SetCurrentValue(Popup.IsOpenProperty, false);

            viewModel.OpenSkinManagerCommand.Execute(null);
        }
    }
}
