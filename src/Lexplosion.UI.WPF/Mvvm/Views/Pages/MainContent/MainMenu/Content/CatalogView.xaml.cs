using Lexplosion.UI.WPF.Controls;
using System.Windows;
using System;
using System.Windows.Controls;
using Lexplosion.UI.WPF.Extensions;
using System.Windows.Threading;

namespace Lexplosion.UI.WPF.Mvvm.Views.Pages.MainContent.MainMenu
{
    /// <summary>
    /// Логика взаимодействия для CatalogView.xaml
    /// </summary>
    public partial class CatalogView : UserControl
    {
        private static double _scrollValue = 0;

        public CatalogView()
        {
            InitializeComponent();
            ContainerPage_ScrollViewer.ScrollToVerticalOffset(_scrollValue);
        }

        private void Paginator_PageChanged(uint obj)
        {
            ScrollViewerExtensions.ScroollToPosAnimated(
                ContainerPage_ScrollViewer,
                ScrollViewerExtensions.GetScrollBar(ContainerPage_ScrollViewer).Minimum
            );
        }

        private void ContainerPage_ScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {

        }

		private void OnFilterPanelSourceClicked(object sender, System.Windows.Input.MouseButtonEventArgs e)
		{
            // Let the ListView finish selecting the source before closing its panel.
            Dispatcher.BeginInvoke(new Action(CloseFilterPanel), DispatcherPriority.Background);
		}

        private void CloseFilterPanel()
        {
            FiltersButton.IsChecked = false;
        }
	}
}
