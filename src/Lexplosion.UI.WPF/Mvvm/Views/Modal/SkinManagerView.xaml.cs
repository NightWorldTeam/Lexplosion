using System.Windows;
using System.Windows.Controls;
using Lexplosion.UI.WPF.Mvvm.ViewModels.Modal;

namespace Lexplosion.UI.WPF.Mvvm.Views.Modal;

public partial class SkinManagerView : UserControl
{
    public SkinManagerView()
    {
        InitializeComponent();
    }

    private void ResetPreview(object sender, RoutedEventArgs e)
    {
        MotionSelector.SelectedIndex = 0;
        Preview.ResetView();
    }

    private void OnMotionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox selector)
            Preview?.SetMotion(selector.SelectedIndex);
    }

    private void OnLayerChanged(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox toggle)
            Preview?.SetOuterLayerVisible(toggle.IsChecked == true);
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (DataContext is SkinManagerViewModel model && e.Data.GetData(DataFormats.FileDrop) is string[] paths)
            model.Import(paths);

        e.Handled = true;
    }
}
