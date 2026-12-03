using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Animations;
using Lexplosion.UI.WPF.Mvvm.ViewModels.MainContent.MainMenu;
using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace Lexplosion.UI.WPF.Mvvm.Views.Pages.MainContent.MainMenu
{
    /// <summary>
    /// Логика взаимодействия для MainMenuLayoutViewModel.xaml
    /// </summary>
    public partial class MainMenuLayoutView : UserControl
    {
        public static readonly DependencyProperty DisplayedContentProperty =
            DependencyProperty.Register(nameof(DisplayedContent), typeof(object),
                typeof(MainMenuLayoutView), new PropertyMetadata(null));

        private readonly NavigationTransitionCoordinator _transitionCoordinator;
        private MainMenuLayoutViewModel _observedModel;
        private const double HomeEnterContentWidth = 1080;
        private const double HomeExitContentWidth = 1020;
        private object _selectedContent;
        private object _displayedModel;
        private Grid _cachedPages;
        private UserControl _catalogView;
        private LibraryView _libraryView;

        public object DisplayedContent
        {
            get { return GetValue(DisplayedContentProperty); }
            private set { SetValue(DisplayedContentProperty, value); }
        }

        public MainMenuLayoutView()
        {
            InitializeComponent();
            _transitionCoordinator = new NavigationTransitionCoordinator(Dispatcher, PublishContent);

            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            DataContextChanged += OnDataContextChanged;
            SizeChanged += OnSizeChanged;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            AttachModel(DataContext as MainMenuLayoutViewModel);
            _transitionCoordinator.Resume();
            _transitionCoordinator.ShowImmediately(_observedModel?.Content);
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            _transitionCoordinator.Suspend();
            AttachModel(null);
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!IsLoaded)
                return;

            AttachModel(e.NewValue as MainMenuLayoutViewModel);
            _transitionCoordinator.ShowImmediately(_observedModel?.Content);
        }

        private void AttachModel(MainMenuLayoutViewModel model)
        {
            if (ReferenceEquals(_observedModel, model))
                return;

            if (_observedModel != null)
                _observedModel.PropertyChanged -= OnModelPropertyChanged;

            // Retain at most one catalog presentation and one library view.
            // Do not carry visual trees across main-menu contexts or profile navigation.
            DisplayedContent = null;
            _displayedModel = null;
            _selectedContent = null;
            _cachedPages = null;
            _catalogView = null;
            _libraryView = null;

            _observedModel = model;
            if (_observedModel != null)
                _observedModel.PropertyChanged += OnModelPropertyChanged;
        }

        private void OnModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainMenuLayoutViewModel.Content) ||
                string.IsNullOrEmpty(e.PropertyName))
            {
                _transitionCoordinator.Request(_observedModel.Content);
            }
        }

        private void PublishContent(object content)
        {
            _selectedContent = content;
            UpdateResponsiveContent();
        }

        private void OnSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (IsLoaded)
                UpdateResponsiveContent();
        }

        /// <summary>
        /// Switches the catalog presentation at the content-width breakpoint.
        /// The selected section and its data model do not change.
        /// </summary>
        private void UpdateResponsiveContent()
        {
            var content = _selectedContent;
            if (content is CatalogViewModel && _observedModel != null)
            {
                var threshold = _displayedModel is HomeViewModel ? HomeExitContentWidth : HomeEnterContentWidth;
                if (ActualWidth - LeftPanelColumn.ActualWidth >= threshold)
                    content = _observedModel.Home;
            }

            if (!ReferenceEquals(_displayedModel, content))
            {
                _displayedModel = content;
                DisplayedContent = GetPageContent(content);
            }

            AutomationProperties.SetName(MainContent, _selectedContent?.GetType().Name ?? string.Empty);
        }

        /// <summary>
        /// Keeps catalog and library attached to the same presenter during switches.
        /// Hidden pages retain their layout but cannot receive input or start visibility-based loading.
        /// Other pages retain their existing DataTemplate lifecycle.
        /// </summary>
        private object GetPageContent(object content)
        {
            if (content is LibraryViewModel library)
            {
                if (_libraryView == null)
                {
                    _libraryView = new LibraryView { DataContext = library };
                    AutomationProperties.SetAutomationId(_libraryView, "qa.page.library");
                }

                return ShowCachedPage(_libraryView);
            }

            if (content is CatalogViewModel || content is HomeViewModel)
            {
                if (_catalogView == null || !ReferenceEquals(_catalogView.DataContext, content))
                {
                    if (_catalogView != null)
                        _cachedPages?.Children.Remove(_catalogView);

                    _catalogView = content is HomeViewModel
                        ? (UserControl)new HomeView { DataContext = content }
                        : new CatalogView { DataContext = content };
                    AutomationProperties.SetAutomationId(_catalogView, "qa.page.catalog");
                }

                return ShowCachedPage(_catalogView);
            }

            return content;
        }

        private Grid ShowCachedPage(UserControl page)
        {
            if (_cachedPages == null)
                _cachedPages = new Grid();

            bool switchingInPlace = ReferenceEquals(DisplayedContent, _cachedPages);
#if DEBUG
            if (switchingInPlace)
                UiDebugTrace.Navigate(page.DataContext);

            using var trace = UiDebugTrace.Measure("main.cached-page.switch", 3);
#endif
            foreach (UIElement child in _cachedPages.Children)
            {
                if (ReferenceEquals(child, page))
                    continue;

                child.BeginAnimation(OpacityProperty, null);
                child.Visibility = Visibility.Hidden;
            }

            // Hidden rather than Collapsed: no invalidation of the existing measured
            // layout just because selection changes. No extra page is preloaded.
            page.Visibility = Visibility.Visible;
            if (!_cachedPages.Children.Contains(page))
                _cachedPages.Children.Add(page);

            _cachedPages.DataContext = page.DataContext;

            if (switchingInPlace && AnimationPreferences.Enabled)
            {
                var fade = new DoubleAnimation(0.85, 1, MainContent.TransitionDuration)
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.Stop
                };
                page.BeginAnimation(OpacityProperty, fade, HandoffBehavior.SnapshotAndReplace);
            }

            return _cachedPages;
        }
    }
}
