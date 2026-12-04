namespace Lexplosion.UI.WPF.Mvvm.Views.Pages.MainContent.MainMenu
{
    public partial class LibraryView : LibraryViewBase
    {
        public LibraryView()
        {
            InitializeComponent();
            InitializeLibraryView(InstanceList, BackTopButton, DragDropField);
        }
    }
}
