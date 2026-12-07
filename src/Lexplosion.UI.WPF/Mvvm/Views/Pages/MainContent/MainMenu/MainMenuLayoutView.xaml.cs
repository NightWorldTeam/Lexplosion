using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Animations;
using Lexplosion.UI.WPF.Core.Tools;
using Lexplosion.UI.WPF.Mvvm.Models.Mvvm.InstanceModel;
using Lexplosion.UI.WPF.Mvvm.ViewModels.MainContent.MainMenu;
using System;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Threading;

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
        private LibraryViewBase _libraryView;
        private MainMenuLayoutViewModel _preparingLibrary;
        private int _pageRevealVersion;
        private DispatcherOperation _pendingPageReveal;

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
            ++_pageRevealVersion;
            _pendingPageReveal?.Abort();
            _pendingPageReveal = null;
            PageRevealOverlay.BeginAnimation(OpacityProperty, null);
            PageRevealOverlay.Opacity = 0;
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
            _preparingLibrary = null;

            _observedModel = model;
            if (_observedModel != null)
                _observedModel.PropertyChanged += OnModelPropertyChanged;
        }

        private void OnModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainMenuLayoutViewModel.Content) ||
                string.IsNullOrEmpty(e.PropertyName))
            {
                var content = _observedModel.Content;
                bool heavyPage = content is CatalogViewModel || content is LibraryViewModel;

                _transitionCoordinator.Request(content, heavyPage && IsVisible && AnimationPreferences.Enabled);
            }
        }

        private void PublishContent(object content)
        {
#if DEBUG
            UiDebugTrace.Navigate(content);
            using var trace = UiDebugTrace.Measure("main.publish-content", 0);
#endif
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
            if (content is CatalogViewModel && _observedModel != null && ShouldUseWidePresentation(_displayedModel is HomeViewModel))
                content = _observedModel.Home;

            bool libraryLayoutChanged = content is LibraryViewModel && _libraryView != null &&
                ShouldUseWidePresentation(_libraryView is LibraryWideView) != (_libraryView is LibraryWideView);

            if (!ReferenceEquals(_displayedModel, content) || libraryLayoutChanged)
            {
                bool sectionChanged = !ReferenceEquals(_displayedModel, content);
                _displayedModel = content;

                if (sectionChanged)
                    RevealPage(content);

                DisplayedContent = GetPageContent(content);
            }

            AutomationProperties.SetName(MainContent, _selectedContent?.GetType().Name ?? string.Empty);

            if (content is CatalogViewModel || content is HomeViewModel)
                PrepareLibraryWhenIdle();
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
                return ShowCachedPage(GetLibraryView(library));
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

        /// <summary>
        /// Uses the same content-width breakpoint and hysteresis for both sections.
        /// </summary>
        private bool ShouldUseWidePresentation(bool currentlyWide)
        {
            double threshold = currentlyWide ? HomeExitContentWidth : HomeEnterContentWidth;
            return ActualWidth - LeftPanelColumn.ActualWidth >= threshold;
        }

        private LibraryViewBase GetLibraryView(LibraryViewModel model)
        {
            bool wide = ShouldUseWidePresentation(_libraryView is LibraryWideView);
            if (_libraryView != null && wide != (_libraryView is LibraryWideView))
            {
                _libraryView.RememberScrollPosition();
                _cachedPages?.Children.Remove(_libraryView);
                _libraryView = null;
            }

            if (_libraryView == null)
            {
#if DEBUG
                using var trace = UiDebugTrace.Measure("library.create-view", 3);
#endif
                if (wide && model.Model.IsGroupDrawerOpen)
                    model.Model.ChangeOpenStateGroupDrawer(false);

                _libraryView = wide ? (LibraryViewBase)new LibraryWideView() : new LibraryView();
                _libraryView.DataContext = model;
                AutomationProperties.SetAutomationId(_libraryView, "qa.page.library");
            }

            return _libraryView;
        }

        /// <summary>
        /// Prepares the first library viewport after the catalog has rendered,
        /// rather than competing with the user's first navigation animation.
        /// A user selection always takes precedence over speculative preparation.
        /// </summary>
        private async void PrepareLibraryWhenIdle()
        {
            var model = _observedModel;
            if (model == null || _libraryView != null || _preparingLibrary != null)
                return;

            _preparingLibrary = model;
            try
            {
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                if (!CanPrepareLibrary(model))
                    return;

                var logos = model.Library.Model.InstancesCollectionViewSource.Filtered
                    .OfType<InstanceModelBase>().Take(12).Select(instance => instance.Logo).ToArray();

                await ImageTools.PrepareImagesAsync(logos, CancellationToken.None);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                if (!CanPrepareLibrary(model))
                    return;

                var library = GetLibraryView(model.Library);
                library.Visibility = Visibility.Hidden;
                _cachedPages.Children.Add(library);
            }
            catch (Exception error)
            {
                Runtime.DebugWrite("Library preparation failed: " + error.GetType().Name);
            }
            finally
            {
                if (ReferenceEquals(_preparingLibrary, model))
                    _preparingLibrary = null;
            }
        }

        private bool CanPrepareLibrary(MainMenuLayoutViewModel model)
        {
            return IsLoaded && IsVisible && ReferenceEquals(_observedModel, model) &&
                ReferenceEquals(DisplayedContent, _cachedPages) && _cachedPages != null &&
                _libraryView == null && model.Content is CatalogViewModel;
        }

        /// <summary>
        /// Reveals the main page through a flat themed overlay instead of animating
        /// the opacity of the entire virtualized page. Cached views stay attached.
        /// </summary>
        private void RevealPage(object content)
        {
            int version = ++_pageRevealVersion;
            _pendingPageReveal?.Abort();
            _pendingPageReveal = null;
            PageRevealOverlay.BeginAnimation(OpacityProperty, null);
            PageRevealOverlay.Opacity = 0;
            if (content == null || !AnimationPreferences.Enabled)
                return;

            PageRevealOverlay.Opacity = 1;
            _pendingPageReveal = Dispatcher.BeginInvoke(new Action(() =>
            {
                _pendingPageReveal = null;
                if (version != _pageRevealVersion)
                    return;

                PageRevealOverlay.Opacity = 0;
                if (!IsLoaded || !AnimationPreferences.Enabled)
                    return;

                var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(500))
                {
                    FillBehavior = FillBehavior.Stop
                };
                fade.Completed += (sender, args) =>
                {
                    if (version == _pageRevealVersion)
                        PageRevealOverlay.BeginAnimation(OpacityProperty, null);
                };
                PageRevealOverlay.BeginAnimation(OpacityProperty, fade, HandoffBehavior.SnapshotAndReplace);
            }), DispatcherPriority.Loaded);
        }

        private Grid ShowCachedPage(UserControl page)
        {
            if (_cachedPages == null)
                _cachedPages = new Grid();

            bool switchingInPlace = ReferenceEquals(DisplayedContent, _cachedPages);
#if DEBUG
            using var trace = UiDebugTrace.Measure("main.cached-page.switch", 0);
#endif
            foreach (UIElement child in _cachedPages.Children)
            {
                if (ReferenceEquals(child, page) || child.Visibility == Visibility.Hidden)
                    continue;

#if DEBUG
                using var hideTrace = UiDebugTrace.Measure("main.cached-page.hide", 0);
#endif
                child.Visibility = Visibility.Hidden;
            }

            // Keep the measured layout of inactive pages; do not invalidate
            // visibility on children already in their requested state.
            if (page.Visibility != Visibility.Visible)
            {
#if DEBUG
                using var showTrace = UiDebugTrace.Measure("main.cached-page.show", 0);
#endif
                page.Visibility = Visibility.Visible;
            }

            if (!_cachedPages.Children.Contains(page))
            {
#if DEBUG
                using var attachTrace = UiDebugTrace.Measure("main.cached-page.attach", 0);
#endif
                _cachedPages.Children.Add(page);
            }

            if (!switchingInPlace)
                _cachedPages.DataContext = page.DataContext;

            return _cachedPages;
        }
    }
}
