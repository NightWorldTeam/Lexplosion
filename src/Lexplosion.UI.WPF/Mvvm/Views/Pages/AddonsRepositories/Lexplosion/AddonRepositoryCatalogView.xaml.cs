using System;
using System.Windows.Controls;
using System.Windows;
using System.Windows.Media;

namespace Lexplosion.UI.WPF.Mvvm.Views.Pages.AddonCatalog
{
    /// <summary>
    /// Interaction logic for AddonRepositoryCatalogView.xaml
    /// </summary>
    public partial class AddonRepositoryCatalogView : UserControl
    {
        public event Action PaginationChanged;
        public event ScrollChangedEventHandler CatalogScrollChanged;

        public static readonly DependencyProperty CatalogScrollProperty = DependencyProperty.Register(nameof(CatalogScroll), typeof(ScrollViewer), typeof(AddonRepositoryCatalogView));

        public ScrollViewer CatalogScroll
        {
            get => (ScrollViewer)GetValue(CatalogScrollProperty);
            private set => SetValue(CatalogScrollProperty, value);
        }

        public static readonly DependencyProperty IsHeaderPaginatorVisibleProperty = DependencyProperty.Register(nameof(IsHeaderPaginatorVisible), typeof(bool), typeof(AddonRepositoryCatalogView), new PropertyMetadata(false));

        public bool IsHeaderPaginatorVisible
        {
            get => (bool)GetValue(IsHeaderPaginatorVisibleProperty);
            set => SetValue(IsHeaderPaginatorVisibleProperty, value);
        }

        public static readonly DependencyProperty IsHeaderSearchVisibleProperty = DependencyProperty.Register(nameof(IsHeaderSearchVisible), typeof(bool), typeof(AddonRepositoryCatalogView), new PropertyMetadata(true));

        public bool IsHeaderSearchVisible
        {
            get => (bool)GetValue(IsHeaderSearchVisibleProperty);
            set => SetValue(IsHeaderSearchVisibleProperty, value);
        }

        public AddonRepositoryCatalogView()
        {
            InitializeComponent();
            AddonList.Loaded += OnAddonListLoaded;
            AddonList.Unloaded += OnAddonListUnloaded;
        }

        private void OnAddonListLoaded(object sender, RoutedEventArgs e)
        {
            CatalogScroll = AddonList.Template?.FindName("PART_ScrollViewer", AddonList) as ScrollViewer;
            if (CatalogScroll == null)
                CatalogScroll = FindScrollViewer(AddonList);
        }

        private void OnAddonListUnloaded(object sender, RoutedEventArgs e)
        {
            CatalogScroll = null;
        }

        private static ScrollViewer FindScrollViewer(DependencyObject element)
        {
            if (element is ScrollViewer viewer)
                return viewer;

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
            {
                var child = FindScrollViewer(VisualTreeHelper.GetChild(element, i));
                if (child != null)
                    return child;
            }

            return null;
        }

        private void AddonList_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (ReferenceEquals(e.OriginalSource, CatalogScroll))
                CatalogScrollChanged?.Invoke(sender, e);
        }

        private void Paginator_PageChanged(uint obj)
        {
            PaginationChanged?.Invoke();
        }
    }

    /// <summary>
    /// Identifies the search and filter row within the virtualized catalog.
    /// </summary>
    public sealed class AddonCatalogHeader
    {
    }

    /// <summary>
    /// Identifies the loading, empty or pagination row within the virtualized catalog.
    /// </summary>
    public sealed class AddonCatalogFooter
    {
    }
}
