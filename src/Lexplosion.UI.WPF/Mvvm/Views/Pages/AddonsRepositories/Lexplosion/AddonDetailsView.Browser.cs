using Lexplosion.Logic.Management.Instances;
using Lexplosion.UI.WPF.Mvvm.Models.AddonsRepositories;
using Lexplosion.UI.WPF.Mvvm.ViewModels.AddonsRepositories;
using Lexplosion.UI.WPF.Services.Addons;
using Lexplosion.UI.WPF.Services.Descriptions;
#if DEBUG
using Lexplosion.UI.WPF.Core;
#endif
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Lexplosion.UI.WPF.Mvvm.Views.Pages.AddonDetails
{
    public partial class AddonDetailsView
    {
        private const string VirtualHost = "lexplosion-addon.appassets.example";
        private static readonly string HtmlFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Lexplosion", "Cache", "AddonDetailsWebView2");

        private WebView2? _browser;
        private WebView2? _initializingBrowser;
        private string? _documentPath;
        private bool _descriptionStarted;
        private ulong _currentNavigationId;
        private int _pendingDocumentGeneration = -1;
        private int _generation;
        private AddonDetailsModel? _model;

        private bool IsDescriptionVisible => IsLoaded && DescriptionHost.IsLoaded &&
            DescriptionHost.IsVisible && _model?.SelectedTabIndex == 0;

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            SetModel((DataContext as AddonDetailsViewModel)?.Model);
            RefreshDescription();
        }

        private async void OnUnloaded(object sender, RoutedEventArgs e)
        {
            await Dispatcher.Yield(DispatcherPriority.Background);
            if (!IsLoaded)
                SetModel(null);
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (IsLoaded)
                SetModel((e.NewValue as AddonDetailsViewModel)?.Model);
        }

        /// <summary>
        /// Invalidates pending work when the page is unloaded or its model is replaced.
        /// </summary>
        private void SetModel(AddonDetailsModel? model)
        {
            if (ReferenceEquals(_model, model))
                return;

            _generation++;
            _descriptionStarted = false;

            if (_model != null)
                _model.PropertyChanged -= OnModelPropertyChanged;

            _model = model;
            CleanupBrowser();

            if (model == null)
            {
                LoadingBar.IsActive = false;
                return;
            }

            model.PropertyChanged += OnModelPropertyChanged;
            ShowLoading();
            TryRenderDescription();
        }

        private void OnDescriptionLoaded(object sender, RoutedEventArgs e)
        {
            TryRenderDescription();
        }

        private void OnDescriptionVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            RefreshDescription();
        }

        private void OnModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(AddonDetailsModel.IsInformationOpen) || e.PropertyName == nameof(AddonDetailsModel.SelectedTabIndex))
            {
                RefreshDescription();
            }
        }

        private void RefreshDescription()
        {
            UpdateBrowserVisibility();
            TryRenderDescription();
        }

        /// <summary>
        /// Starts rendering once per activation, only for the displayed description tab.
        /// </summary>
        private void TryRenderDescription()
        {
            if (_descriptionStarted || _model == null || !IsDescriptionVisible)
                return;

            _descriptionStarted = true;
            _ = RenderAddonAsync(_model, _generation);
        }

        private bool IsCurrentModel(AddonDetailsModel model, int generation)
        {
            return generation == _generation && IsLoaded && ReferenceEquals(model, _model);
        }

        /// <summary>
        /// Allows a hidden current description to retry without changing a newer activation.
        /// </summary>
        private bool CanRenderDescription(AddonDetailsModel model, int generation)
        {
            if (!IsCurrentModel(model, generation))
                return false;

            if (IsDescriptionVisible)
                return true;

            _descriptionStarted = false;
            return false;
        }

        private void UpdateBrowserVisibility()
        {
            if (_browser == null)
                return;

            _browser.Visibility = IsDescriptionVisible && _model?.IsInformationOpen == false &&
                LoadingOverlay.Visibility == Visibility.Collapsed ? Visibility.Visible : Visibility.Hidden;
        }

        private void OnInformationScrimClick(object sender, MouseButtonEventArgs e)
        {
            _model?.CloseInformation();
            e.Handled = true;
        }

        private void CleanupBrowser()
        {
            var browser = _browser;
            _browser = null;
            _pendingDocumentGeneration = -1;
            _currentNavigationId = 0;

            if (browser != null)
            {
                try
                {
                    if (!ReferenceEquals(_initializingBrowser, browser) && browser.CoreWebView2 != null)
                    {
                        browser.CoreWebView2.NavigationStarting -= OnNavigationStarting;
                        browser.CoreWebView2.NavigationCompleted -= OnNavigationCompleted;
                        browser.CoreWebView2.DOMContentLoaded -= OnDomContentLoaded;
                        browser.CoreWebView2.NewWindowRequested -= OnNewWindowRequested;
                        browser.CoreWebView2.WebMessageReceived -= OnWebMessageReceived;
                    }
                }
                catch (Exception error)
                {
                    Runtime.DebugWrite("Addon browser event cleanup failed: " + error.GetType().Name);
                }

                BrowserHost.Children.Remove(browser);
                if (!ReferenceEquals(_initializingBrowser, browser))
                    DisposeBrowser(browser);
            }

            DeleteDocument(_documentPath);
            _documentPath = null;
        }

        private static void DisposeBrowser(WebView2 browser)
        {
            try
            {
                browser.Dispose();
            }
            catch (Exception error)
            {
                Runtime.DebugWrite("Addon browser disposal failed: " + error.GetType().Name);
            }
        }

        private static void DeleteDocument(string? path)
        {
            if (path == null)
                return;

            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private void ShowLoading()
        {
            LoadingText.SetResourceReference(TextBlock.TextProperty, "AddonDetailsDescriptionLoading");
            ShowDescriptionOverlay(isLoading: true);
        }

        private void ShowError(string text)
        {
            LoadingText.Text = text;
            ShowDescriptionOverlay(isLoading: false);
        }

        private void ShowDescriptionOverlay(bool isLoading)
        {
            LoadingBar.IsActive = isLoading;
            LoadingOverlay.Visibility = Visibility.Visible;
            UpdateBrowserVisibility();
        }

        private async Task InitializeBrowserAsync()
        {
            Directory.CreateDirectory(HtmlFolder);
            var browser = new WebView2
            {
                Visibility = Visibility.Hidden,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                DefaultBackgroundColor = ToDrawingColor("PageSolidColorBrush")
            };
            _browser = browser;
            BrowserHost.Children.Add(browser);
            _initializingBrowser = browser;
            try
            {
                await Dispatcher.Yield(DispatcherPriority.Background);
                if (!IsLoaded || !ReferenceEquals(browser, _browser))
                    return;

                if (!browser.IsLoaded || PresentationSource.FromVisual(browser) == null)
                    throw new InvalidOperationException("WebView2 host is not attached to a window.");

#if DEBUG
                long browserInitTick = Stopwatch.GetTimestamp();
#endif
                await browser.EnsureCoreWebView2Async();
#if DEBUG
                RecordElapsed("addon.webview.initialize", browserInitTick);
#endif
            }
            finally
            {
                if (ReferenceEquals(_initializingBrowser, browser))
                    _initializingBrowser = null;

                // An unloaded page may detach the browser, but not dispose its
                // native controller while EnsureCoreWebView2Async is running.
                if (!ReferenceEquals(browser, _browser))
                    DisposeBrowser(browser);
            }

            if (!IsLoaded || !ReferenceEquals(browser, _browser))
                return;

            if (browser.CoreWebView2 == null)
                throw new InvalidOperationException("WebView2 completed without a browser core.");

            var settings = browser.CoreWebView2.Settings;
            settings.AreDefaultContextMenusEnabled = false;
            settings.AreDevToolsEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.IsWebMessageEnabled = true;
            browser.CoreWebView2.SetVirtualHostNameToFolderMapping(
                VirtualHost, HtmlFolder, CoreWebView2HostResourceAccessKind.DenyCors);
            browser.CoreWebView2.NavigationStarting += OnNavigationStarting;
            browser.CoreWebView2.NavigationCompleted += OnNavigationCompleted;
            browser.CoreWebView2.DOMContentLoaded += OnDomContentLoaded;
            browser.CoreWebView2.NewWindowRequested += OnNewWindowRequested;
            browser.CoreWebView2.WebMessageReceived += OnWebMessageReceived;
        }

        private async Task RenderAddonAsync(AddonDetailsModel model, int generation)
        {
            string? pendingDocument = null;

            try
            {
                // Let navigation render the page before starting browser work.
                await Dispatcher.Yield(DispatcherPriority.Background);
                if (!CanRenderDescription(model, generation))
                    return;

                await model.LoadPageAsync();
                if (!CanRenderDescription(model, generation))
                    return;

                var data = model.PageData;
                var theme = ReadTheme();
                string noDescription = ResourceText("AddonDetailsNoDescription");
                string filename = "addon-" + Guid.NewGuid().ToString("N") + ".html";
                string fullPath = Path.Combine(HtmlFolder, filename);
                pendingDocument = fullPath;

                var browserTask = InitializeBrowserAsync();
                var documentTask = Task.Run(() =>
                {
                    Directory.CreateDirectory(HtmlFolder);
#if DEBUG
                    using var trace = UiDebugTrace.Measure("addon.html.build-write", 5);
#endif
                    string document = AddonDescriptionDocumentBuilder.Build(data.Description, model.Addon.Source, theme, noDescription);
                    File.WriteAllText(fullPath, document, new UTF8Encoding(false));
                });

                await Task.WhenAll(browserTask, documentTask);
                if (!IsCurrentModel(model, generation))
                    return;

                _documentPath = fullPath;
                pendingDocument = null;
                _pendingDocumentGeneration = generation;
#if DEBUG
                using (UiDebugTrace.Measure("addon.webview.navigate", 5))
#endif
                    _browser!.CoreWebView2.Navigate("https://" + VirtualHost + "/" + filename);
            }
            catch (Exception ex)
            {
                if (IsCurrentModel(model, generation))
                {
                    CleanupBrowser();
                    ShowError(string.Format(ResourceText("AddonDetailsDescriptionError"), ex.Message));
                }
            }
            finally
            {
                // A failed or superseded render must not leave a temporary HTML file.
                DeleteDocument(pendingDocument);
            }
        }

        private void OnNavigationStarting(object sender, CoreWebView2NavigationStartingEventArgs e)
        {
            if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) &&
                uri.Scheme == Uri.UriSchemeHttps &&
                uri.Host.Equals(VirtualHost, StringComparison.OrdinalIgnoreCase))
            {
                _currentNavigationId = e.NavigationId;
                return;
            }
            e.Cancel = true;
            OpenExternalUrl(e.Uri);
        }

        private void OnDomContentLoaded(object sender, CoreWebView2DOMContentLoadedEventArgs e)
        {
            RevealDocument(e.NavigationId);
        }

        /// <summary>
        /// Rejects browser events belonging to an unloaded or superseded description.
        /// </summary>
        private bool IsCurrentNavigation(ulong navigationId)
        {
            return navigationId == _currentNavigationId && _pendingDocumentGeneration == _generation && IsLoaded && _model != null;
        }

        private void RevealDocument(ulong navigationId)
        {
            if (!IsCurrentNavigation(navigationId))
                return;

            LoadingBar.IsActive = false;
            LoadingOverlay.Visibility = Visibility.Collapsed;
            UpdateBrowserVisibility();
        }

        private void OnNavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
#if DEBUG
            using var trace = UiDebugTrace.Measure("addon.webview.completed", 3);
#endif
            if (!IsCurrentNavigation(e.NavigationId) || LoadingOverlay.Visibility == Visibility.Collapsed)
                return;

            if (!e.IsSuccess)
            {
                if (e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                    ShowError(string.Format(ResourceText("AddonDetailsWebViewError"), e.WebErrorStatus));
                return;
            }
            RevealDocument(e.NavigationId);
        }

        private void OnNewWindowRequested(object sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            e.Handled = true;
            OpenExternalUrl(e.Uri);
        }

        private void OnWebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (e.TryGetWebMessageAsString() == "lexplosion-overview-escape")
                TryCloseFromEscape();
        }

        /// <summary>
        /// Closes the current addon page from either native WPF input or the WebView document.
        /// </summary>
        internal bool TryCloseFromEscape()
        {
            if (!IsLoaded || !IsVisible || DataContext is not AddonDetailsViewModel model)
                return false;

            if (_model?.IsInformationOpen == true)
            {
                _model.CloseInformation();
                return true;
            }

            var command = model.CloseAddonDetailsCommand;
            if (command?.CanExecute(null) != true)
                return false;

            command.Execute(null);
            return true;
        }

#if DEBUG
        private static void RecordElapsed(string operation, long start)
        {
            Lexplosion.QA.PerformanceTelemetry.Record(operation,
                (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency, 5);
        }
#endif

        private static void OpenExternalUrl(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)) return;
            try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
            catch (Exception) { /* Opening external links is optional. */ }
        }

        private string ResourceText(string key) => TryFindResource(key) as string ?? key;

        private string BrushHex(string key, string fallback)
        {
            var brush = TryFindResource(key) as SolidColorBrush;
            return brush == null ? fallback :
                "#" + brush.Color.R.ToString("X2") + brush.Color.G.ToString("X2") + brush.Color.B.ToString("X2");
        }

        private System.Drawing.Color ToDrawingColor(string key)
        {
            var brush = TryFindResource(key) as SolidColorBrush;
            return brush == null ? System.Drawing.Color.FromArgb(11, 16, 32) :
                System.Drawing.Color.FromArgb(brush.Color.R, brush.Color.G, brush.Color.B);
        }

        private InstanceDescriptionTheme ReadTheme()
        {
            return new InstanceDescriptionTheme
            {
                Background = BrushHex("PageSolidColorBrush", "#0B1020"),
                Foreground = BrushHex("PrimaryForegroundSolidColorBrush", "#E8EBF2"),
                Muted = BrushHex("SecondaryForegroundSolidColorBrush", "#A9B7CA"),
                Accent = BrushHex("ActivitySolidColorBrush", "#1987FF"),
                Surface = BrushHex("PrimarySolidColorBrush", "#10192A"),
                Border = BrushHex("SeparateSolidColorBrush", "#243149")
            };
        }
    }
}
