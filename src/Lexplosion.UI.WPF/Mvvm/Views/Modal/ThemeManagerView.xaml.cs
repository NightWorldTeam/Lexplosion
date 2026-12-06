using System.Windows;
using System.Windows.Controls;
using Lexplosion.UI.WPF.Extensions;
using Lexplosion.UI.WPF.Mvvm.ViewModels.Modal;

namespace Lexplosion.UI.WPF.Mvvm.Views.Modal;

public partial class ThemeManagerView : UserControl
{
    public ThemeManagerView()
    {
        InitializeComponent();
        ThemeDragDrop.Attach(ThemeDropTarget, DragDropField, files =>
        {
            if (DataContext is ThemeManagerViewModel viewModel)
                viewModel.Model.ImportThemes(files);
        });
    }

    private void CloseThemeMenu(object sender, RoutedEventArgs e)
    {
        ((ContextMenu)Resources["ThemeActionsMenu"]).IsOpen = false;
        ((ContextMenu)Resources["BuiltInThemeActionsMenu"]).IsOpen = false;
    }
}
