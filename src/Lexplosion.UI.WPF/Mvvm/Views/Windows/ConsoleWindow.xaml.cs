using Lexplosion.Logic.Management;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Services;
using Lexplosion.UI.WPF.WindowComponents.Header;
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;

namespace Lexplosion.UI.WPF.Mvvm.Views.Windows
{
    public partial class ConsoleWindow : Window
    {
        private static ConsoleWindow _classInstance;
        private readonly AppCore _appCore;
        private readonly DispatcherTimer _uiUpdateTimer;
        private LaunchGame _gameManager;
        private Action<string> _receiveLog;
        private ScalingService _scalingService;
        private ConsoleLogStore _store;
        private ConsoleLogPage _page;
        private CancellationTokenSource _readCancellation;
        private CancellationTokenSource _sessionCancellation;
        private string _query = string.Empty;
        private ConsoleSearchIndex _searchIndex;
        private ConsoleSearchIndex _retiredSearchIndex;
        private ScrollViewer _logScrollViewer;
        private ScrollContentPresenter _logViewport;
        private VirtualizingStackPanel _logPanel;
        private long _position;
        private double _rowOffset;
        private int _visibleRows = 1;
        private bool _updatingScrollBar;
        private long AvailableRows => _query.Length == 0 ? _store?.Count ?? 0 : _searchIndex?.Count ?? 0;
        private bool _follow = true;
        private bool _refreshPending = true;
        private bool _reading;
        private bool _publishingPage;
        private bool _exporting;
        private bool _closed;
        private DateTime _searchAfter;
        private int _generation;

        public ConsoleWindow(AppCore appCore, LaunchGame gameManager)
        {
            InitializeComponent();
            _appCore = appCore;
            MouseDown += delegate { try { DragMove(); } catch { } };

            WHC.DataContext = new WindowHeaderArgs("WindowsOS", () => Close(), MaximazedWindow_ClickAction, () => WindowState = WindowState.Minimized, false);
            Loaded += ConsoleWindow_Loaded;
            Closed += OnClosed;
            LogsContainer.SelectionChanged += LogsContainer_SelectionChanged;
            LogsContainer.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnLogScrollChanged));

            _uiUpdateTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(150)
            };
            _uiUpdateTimer.Tick += ProcessLogQueue;
            SetGameManager(gameManager);
            _uiUpdateTimer.Start();
        }

        private void ConsoleWindow_Loaded(object sender, RoutedEventArgs e)
        {
            if (_scalingService != null)
                return;

            _scalingService = new ScalingService(_appCore, this, ContainerGrid);
            _scalingService.ChangeNoFactorSizeValues(Width, Height);
            _scalingService.Rescale(this, ContainerGrid);
        }

        public static void SetWindow(AppCore appCore, LaunchGame gameManager)
        {
            if (_classInstance == null)
            {
                _classInstance = new ConsoleWindow(appCore, gameManager)
                {
                    WindowStartupLocation = App.Current.MainWindow == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.Manual
                };
                if (App.Current.MainWindow != null)
                {
                    _classInstance.Left = App.Current.MainWindow.Left + 322;
                    _classInstance.Top = App.Current.MainWindow.Top + 89;
                }

                _classInstance.Show();
            }
            else
            {
                _classInstance.SetGameManager(gameManager);
                if (_classInstance.WindowState == WindowState.Minimized)
                {
                    _classInstance.WindowState = WindowState.Normal;
                }

                _classInstance.Activate();
            }
        }

        private void SetGameManager(LaunchGame gameManager)
        {
            if (ReferenceEquals(_gameManager, gameManager))
                return;

            ReleaseSession();

            ConsoleLogStore store;
            try
            {
                store = new ConsoleLogStore();
            }
            catch (Exception error)
            {
                _store = null;
                _page = null;
                LogsContainer.ItemsSource = null;
                StatusText.Text = ResourceText("ConsoleStorageError");
                UpdateScrollBar();
                Runtime.DebugWrite("Console storage creation failed: " + error.GetType().Name);
                return;
            }

            _store = store;
            _sessionCancellation = new CancellationTokenSource();
            _gameManager = gameManager;
            // Capture this session, not the mutable window field. Late callbacks
            // from a previous process cannot append to the new history.
            _receiveLog = text =>
            {
                if (!string.IsNullOrEmpty(text))
                    store.Append(text);
            };
            gameManager.ProcessDataReceived += _receiveLog;

            InstanceNamePlaceholder.Text = gameManager.GameClientName;
            GameVersionPlaceholder.Text = gameManager.GameVersion;
            _page = null;
            LogsContainer.ItemsSource = null;
            RequestPosition(0, true);
        }

        private void ReleaseSession()
        {
            if (_gameManager != null && _receiveLog != null)
                _gameManager.ProcessDataReceived -= _receiveLog;

            _generation++;
            _readCancellation?.Cancel();
            ResetSearchIndex();
            _sessionCancellation?.Cancel();
            _sessionCancellation?.Dispose();
            _sessionCancellation = null;
            _store?.Dispose();
            _store = null;
            _gameManager = null;
            _receiveLog = null;
        }

        private void OnClosed(object sender, EventArgs e)
        {
            _closed = true;
            _classInstance = null;
            _uiUpdateTimer.Stop();
            _uiUpdateTimer.Tick -= ProcessLogQueue;
            ReleaseSession();
        }

        private void RequestPosition(long position, bool follow, double rowOffset = 0)
        {
            _generation++;
            _position = Math.Max(0, position);
            _rowOffset = rowOffset;
            _follow = follow;
            _refreshPending = true;
        }

        private async void ProcessLogQueue(object sender, EventArgs e)
        {
            if (_closed || _store == null)
                return;

            if (_store.Failure != null)
            {
                StatusText.Text = ResourceText("ConsoleStorageError");
                return;
            }

            if (_reading || DateTime.UtcNow < _searchAfter)
                return;

            bool searchUpdate = _query.Length != 0 && (_searchIndex == null || _store.Count > _searchIndex.SourceCount);
            bool liveUpdate = _follow && (_page == null || AvailableRows != _page.Total);
            if (!_refreshPending && !liveUpdate && !searchUpdate)
            {
                UpdateScrollBar();
                return;
            }

            bool preserveSelection = !_refreshPending && LogsContainer.SelectedItems.Count != 0;
            if (preserveSelection && !searchUpdate)
                return;

            _reading = true;
            bool requested = _refreshPending;
            _refreshPending = false;
            int generation = _generation;
            var store = _store;
            var cancellation = new CancellationTokenSource();
            _readCancellation = cancellation;
            string query = _query;
            var search = _searchIndex;
            ConsoleSearchIndex createdSearch = null;

            try
            {
                if (query.Length != 0 && search == null)
                {
                    StatusText.Text = ResourceText("Search...");
                    HistoryScrollBar.IsEnabled = false;
                    createdSearch = await Task.Run(() => store.CreateSearchIndex(query, cancellation.Token));

                    if (_closed || generation != _generation || createdSearch == null)
                        return;

                    _searchIndex = search = createdSearch;
                    createdSearch = null;
                }
                else if (search != null && searchUpdate)
                {
                    bool updated = await Task.Run(() => store.UpdateSearchIndex(search, cancellation.Token));
                    if (!updated || _closed || generation != _generation)
                        return;
                }

                long count = search?.Count ?? store.Count;
                // New search matches update the history size without jumping away from
                // the reader's current position or replacing selected text.
                if (!requested && (preserveSelection || (!_follow && _page != null) || (_page != null && _page.Total == count)))
                {
                    UpdateScrollBar();
                    return;
                }
                long position = _follow ? Math.Max(0, count - 1) : Math.Min(_position, Math.Max(0, count - 1));
                long start = Math.Max(0, Math.Min(position - ConsoleLogStore.PageSize / 2, count - ConsoleLogStore.PageSize));

                if (requested && _page != null && _page.Total == count &&
                    position >= _page.Start && position < _page.End &&
                    (position - _page.Start >= 40 || _page.Start == 0) &&
                    (_page.End - position >= _visibleRows + 40 || _page.End == count))
                {
                    _publishingPage = true;
                    await ScrollToPositionAsync(position, generation);
                    if (generation == _generation && !_closed)
                        UpdateScrollBar();

                    return;
                }

                var page = await Task.Run(() => search == null
                    ? store.ReadPage(start, false, string.Empty, cancellation.Token)
                    : store.ReadSearchPage(search, start, cancellation.Token));

                if (_closed || generation != _generation || page == null)
                    return;

                _publishingPage = true;
                _page = page;
                LogsContainer.ItemsSource = page.Rows;
                await Dispatcher.Yield(DispatcherPriority.Loaded);

                if (_closed || generation != _generation)
                    return;

                await ScrollToPositionAsync(position, generation);
                if (generation == _generation && !_closed)
                    UpdateScrollBar();
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception error)
            {
                if (!_closed && generation == _generation)
                    StatusText.Text = ResourceText("ConsoleStorageError");

                Runtime.DebugWrite("Console read failed: " + error.GetType().Name);
            }
            finally
            {
                createdSearch?.Dispose();
                _retiredSearchIndex?.Dispose();
                _retiredSearchIndex = null;
                _readCancellation = null;
                cancellation.Dispose();
                _publishingPage = false;
                _reading = false;
            }
        }

        /// <summary>
        /// Restores a logical row and its pixel offset inside the bounded cache.
        /// Pixel scrolling is necessary for messages taller than the viewport.
        /// </summary>
        private async Task ScrollToPositionAsync(long position, int generation)
        {
            if (_page == null || _page.Rows.Count == 0)
                return;

            _logScrollViewer ??= FindVisualChild<ScrollViewer>(LogsContainer);
            if (_logScrollViewer == null)
                return;

            _logViewport ??= FindVisualChild<ScrollContentPresenter>(_logScrollViewer);
            _logPanel ??= FindVisualChild<VirtualizingStackPanel>(_logScrollViewer);

            if (_follow)
            {
                _logScrollViewer.ScrollToEnd();
            }
            else
            {
                int index = (int)Math.Max(0, Math.Min(position - _page.Start, _page.Rows.Count - 1));
                LogsContainer.ScrollIntoView(_page.Rows[index]);
                await Dispatcher.Yield(DispatcherPriority.Loaded);

                if (_closed || generation != _generation)
                    return;

                if (_logViewport != null && LogsContainer.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem item &&
                    _logViewport.IsAncestorOf(item))
                {
                    double top = item.TranslatePoint(new Point(), _logViewport).Y;
                    double offset = Math.Min(_rowOffset, Math.Max(0, item.ActualHeight - 1));
                    _logScrollViewer.ScrollToVerticalOffset(_logScrollViewer.VerticalOffset + top + offset);
                }
            }

            await Dispatcher.Yield(DispatcherPriority.Loaded);

            if (_closed || generation != _generation)
                return;

            _position = position;
            ReadViewportAnchor();
        }

        private static T FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T match)
                    return match;

                var result = FindVisualChild<T>(child);
                if (result != null)
                    return result;
            }

            return null;
        }

        /// <summary>
        /// Only inspects realized containers, never every row in the disk history.
        /// Keeps the exact visible message anchored when the cache window moves.
        /// </summary>
        private void ReadViewportAnchor()
        {
            if (_page == null || _logViewport == null || _logPanel == null)
                return;

            int firstIndex = int.MaxValue;
            int visible = 0;
            double offset = 0;

            foreach (UIElement child in _logPanel.Children)
            {
                if (child is not ListBoxItem item || !_logViewport.IsAncestorOf(item))
                    continue;

                double top = item.TranslatePoint(new Point(), _logViewport).Y;
                if (top + item.ActualHeight <= 0 || top >= _logViewport.ActualHeight)
                    continue;

                int index = LogsContainer.ItemContainerGenerator.IndexFromContainer(item);
                if (index < 0)
                    continue;

                visible++;
                if (index >= firstIndex)
                    continue;

                firstIndex = index;
                offset = Math.Max(0, -top);
            }

            _visibleRows = Math.Max(1, visible);
            if (firstIndex == int.MaxValue)
                return;

            _position = _page.Start + firstIndex;
            _rowOffset = offset;
        }

        private void OnLogScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (_publishingPage || _refreshPending || _page == null || !ReferenceEquals(e.OriginalSource, _logScrollViewer) || e.VerticalChange == 0)
                return;

            ReadViewportAnchor();
            bool atEnd = e.VerticalOffset >= e.ExtentHeight - e.ViewportHeight - 1;
            _follow = atEnd && _page.End >= AvailableRows;

            // A scroll gesture takes priority over a pending live update.
            if (_reading)
            {
                _generation++;
                _refreshPending = false;
            }

            // Shift the cache ahead of the local edge, preserving the top row
            // and its intra-row pixel offset.
            if ((_page.Start > 0 && e.VerticalChange < 0 && _position - _page.Start < 40) ||
                (_page.End < AvailableRows && e.VerticalChange > 0 && _page.End - _position < _visibleRows + 40))
            {
                RequestPosition(_position, false, _rowOffset);
            }

            UpdateScrollBar();
        }

        private void OnLogMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (_page == null || _publishingPage)
                return;

            // At a local edge the inner ScrollViewer cannot raise ScrollChanged.
            // Continue into the adjoining disk window instead of stopping there.
            if (_logScrollViewer == null)
                return;

            if (e.Delta > 0 && _logScrollViewer.VerticalOffset <= 0 && _page.Start > 0)
            {
                RequestPosition(Math.Max(0, _page.Start - 3), false);
                e.Handled = true;
            }
            else if (e.Delta < 0 && _logScrollViewer.VerticalOffset >= _logScrollViewer.ScrollableHeight && _page.End < AvailableRows)
            {
                RequestPosition(Math.Min(AvailableRows - 1, _position + 3), false);
                e.Handled = true;
            }
        }

        private void UpdateScrollBar()
        {
            _updatingScrollBar = true;
            try
            {
                long count = AvailableRows;
                int viewport = Math.Max(1, _visibleRows);
                HistoryScrollBar.ViewportSize = viewport;
                HistoryScrollBar.LargeChange = viewport;
                HistoryScrollBar.Maximum = Math.Max(0, count - (long)viewport);
                HistoryScrollBar.IsEnabled = count > 0;
                HistoryScrollBar.Value = _follow ? HistoryScrollBar.Maximum : Math.Min(_position, HistoryScrollBar.Maximum);
                ScrollToEndButton.Visibility = count > 0 && !_follow
                    ? Visibility.Visible : Visibility.Collapsed;
                string status = count == 0 ? ResourceText("ConsoleNoMatches")
                    : $"{Math.Min(count, (long)HistoryScrollBar.Value + 1):N0} / {count:N0}";
                if (StatusText.Text != status)
                    StatusText.Text = status;
            }
            finally
            {
                _updatingScrollBar = false;
            }
        }

        private void HistoryScrollBar_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_updatingScrollBar || _store == null || (_query.Length != 0 && _searchIndex == null))
                return;

            bool follow = e.NewValue >= HistoryScrollBar.Maximum;
            RequestPosition((long)e.NewValue, follow);
        }

        private void LivePage_Click(object sender, RoutedEventArgs e)
        {
            LogsContainer.UnselectAll();
            RequestPosition(Math.Max(0, AvailableRows - 1), true);
            UpdateScrollBar();
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!(sender is TextBox box) || _store == null)
                return;

            _query = box.Text ?? string.Empty;
            _readCancellation?.Cancel();
            ResetSearchIndex();
            _page = null;
            HistoryScrollBar.IsEnabled = false;
            _searchAfter = DateTime.UtcNow.AddMilliseconds(250);
            RequestPosition(0, true);
        }

        private void ResetSearchIndex()
        {
            if (_searchIndex == null)
                return;

            if (_reading)
                _retiredSearchIndex = _searchIndex;
            else
                _searchIndex.Dispose();

            _searchIndex = null;
        }

        private void LogsContainer_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            bool hasSelection = LogsContainer.SelectedItems.Count > 0;
            FragmentCopyButton.Visibility = hasSelection ? Visibility.Visible : Visibility.Collapsed;
            SelectAllButton.Visibility = hasSelection ? Visibility.Collapsed : Visibility.Visible;
            UnselectAllButton.Visibility = hasSelection ? Visibility.Visible : Visibility.Collapsed;
        }

        private void SelectAllButton_Click(object sender, RoutedEventArgs e)
        {
            LogsContainer.SelectAll();
        }

        private void UnselectAllButton_Click(object sender, RoutedEventArgs e)
        {
            LogsContainer.UnselectAll();
        }

        private async void CopyAllButton_Click(object sender, RoutedEventArgs e)
        {
            if (_exporting || _store == null)
                return;

            _exporting = true;
            var store = _store;
            var token = _sessionCancellation.Token;
            try
            {
                string text = await Task.Run(() => store.CopyText(token));
                if (!_closed && !token.IsCancellationRequested && text.Length != 0)
                    Clipboard.SetText(text);
            }
            catch (InvalidOperationException)
            {
                if (!_closed && !token.IsCancellationRequested)
                    MessageBox.Show(this, ResourceText("ConsoleCopyLimit"));
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception error)
            {
                ShowStorageError(error, token);
            }
            finally
            {
                _exporting = false;
            }
        }

        private void FragmentCopyButton_Click(object sender, RoutedEventArgs e)
        {
            CopySelection();
        }

        private void CopySelection()
        {
            var selected = LogsContainer.SelectedItems.Cast<ConsoleLog>().ToArray();
            var text = new StringBuilder();
            foreach (var row in selected)
            {
                if (text.Length + (long)row.Message.Length + Environment.NewLine.Length > ConsoleLogStore.CopyCharacterLimit)
                {
                    MessageBox.Show(this, ResourceText("ConsoleCopyLimit"));
                    return;
                }

                text.AppendLine(row.Message);
            }

            if (text.Length != 0)
                Clipboard.SetText(text.ToString());
        }

        private void LogsContainer_KeyDown(object sender, KeyEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0)
                return;

            if (e.Key == Key.A)
            {
                LogsContainer.SelectAll();
                e.Handled = true;
            }
            else if (e.Key == Key.C)
            {
                CopySelection();
                e.Handled = true;
            }
        }

        private async void Button_Click(object sender, RoutedEventArgs e)
        {
            if (_exporting || _store == null)
                return;

            using var dialog = new System.Windows.Forms.SaveFileDialog
            {
                FileName = $"{_gameManager.GameClientName} {_gameManager.GameVersion} {DateTime.Now}".Replace(":", "_"),
                Filter = "Text Files(*.txt)|*.txt|All(*.*)|*"
            };
            if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
                return;

            var selected = LogsContainer.SelectedItems.Cast<ConsoleLog>().ToArray();
            var store = _store;
            var token = _sessionCancellation.Token;
            string fileName = dialog.FileName;
            _exporting = true;
            try
            {
                await Task.Run(() =>
                {
                    using var writer = new StreamWriter(fileName, false, new UTF8Encoding(false));
                    if (selected.Length == 0)
                    {
                        store.Export(writer, token);
                    }
                    else
                    {
                        foreach (var row in selected)
                        {
                            token.ThrowIfCancellationRequested();
                            writer.WriteLine(row.Message);
                        }
                    }
                });
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception error)
            {
                ShowStorageError(error, token);
            }
            finally
            {
                _exporting = false;
            }
        }

        private void ShowStorageError(Exception error, CancellationToken token)
        {
            Runtime.DebugWrite("Console operation failed: " + error.GetType().Name);
            if (!_closed && !token.IsCancellationRequested)
                MessageBox.Show(this, ResourceText("ConsoleStorageError"));
        }

        private string ResourceText(string key)
        {
            return TryFindResource(key) as string ?? key;
        }

        private void MaximazedWindow_ClickAction()
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
    }
}
