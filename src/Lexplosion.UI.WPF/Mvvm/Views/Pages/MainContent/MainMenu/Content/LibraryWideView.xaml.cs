namespace Lexplosion.UI.WPF.Mvvm.Views.Pages.MainContent.MainMenu
{
    public partial class LibraryWideView : LibraryViewBase
    {
        public LibraryWideView()
        {
            InitializeComponent();
            InitializeLibraryView(InstanceList, BackTopButton, DragDropField);
        }
    }
}
