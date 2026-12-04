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
        private CancellationTokenSource _sessionCancellation = new();
        private string _query = string.Empty;
        private ConsoleSearchIndex _searchIndex;
        private ScrollViewer _logScrollViewer;
        private long _position;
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
                    Left = App.Current.MainWindow.Left + 322,
                    Top = App.Current.MainWindow.Top + 89
                };
                _classInstance.Show();
            }
            else
            {
                _classInstance.SetGameManager(gameManager);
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
            _searchIndex?.Dispose();
            _searchIndex = null;
            _sessionCancellation.Cancel();
            _store?.Dispose();
        }

        private void OnClosed(object sender, EventArgs e)
        {
            _closed = true;
            _classInstance = null;
            _uiUpdateTimer.Stop();
            _uiUpdateTimer.Tick -= ProcessLogQueue;
            ReleaseSession();
        }

        private void RequestPosition(long position, bool follow)
        {
            _generation++;
            _readCancellation?.Cancel();
            _position = Math.Max(0, position);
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

            bool liveUpdate = _follow && _query.Length == 0 && (_page == null || _store.Count != _page.Total);
            if (!_refreshPending && !liveUpdate)
            {
                UpdateScrollBar();
                return;
            }

            if (!_refreshPending && LogsContainer.SelectedItems.Count != 0)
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

                    if (_closed || generation != _generation)
                        return;

                    _searchIndex = search = createdSearch;
                    createdSearch = null;
                }

                long count = search?.Count ?? store.Count;
                long position = _follow ? Math.Max(0, count - 1) : Math.Min(_position, Math.Max(0, count - 1));
                long start = Math.Max(0, Math.Min(position - ConsoleLogStore.PageSize / 2, count - ConsoleLogStore.PageSize));

                if (requested && _page != null && position >= _page.Start && position < _page.End &&
                    start == _page.Start && _page.Total == count)
                {
                    _publishingPage = true;
                    ScrollToPosition(position);
                    UpdateScrollBar();
                    await Dispatcher.Yield(DispatcherPriority.Loaded);
                    return;
                }

                var page = await Task.Run(() => search == null
                    ? store.ReadPage(start, false, string.Empty, cancellation.Token)
                    : store.ReadSearchPage(search, start, cancellation.Token));

                if (_closed || generation != _generation)
                    return;

                _publishingPage = true;
                _page = page;
                LogsContainer.ItemsSource = page.Rows;
                await Dispatcher.Yield(DispatcherPriority.Loaded);

                if (_closed || generation != _generation)
                    return;

                ScrollToPosition(position);
                await Dispatcher.Yield(DispatcherPriority.Loaded);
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
                _readCancellation = null;
                cancellation.Dispose();
                _publishingPage = false;
                _reading = false;
            }
        }

        /// <summary>
        /// Scrolls the small realized window to a logical row, not a pixel estimate
        /// for the entire history. Native scrolling still handles wrapped lines.
        /// </summary>
        private void ScrollToPosition(long position)
        {
            if (_page == null || _page.Rows.Count == 0)
                return;

            _logScrollViewer ??= FindScrollViewer(LogsContainer);
            if (_logScrollViewer == null)
                return;

            if (_follow)
                _logScrollViewer.ScrollToEnd();
            else
                _logScrollViewer.ScrollToVerticalOffset(Math.Max(0, position - _page.Start));

            _position = position;
        }

        private static ScrollViewer FindScrollViewer(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is ScrollViewer viewer)
                    return viewer;

                var result = FindScrollViewer(child);
                if (result != null)
                    return result;
            }

            return null;
        }

        private void OnLogScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (_publishingPage || _page == null || e.VerticalChange == 0)
                return;

            long position = _page.Start + (long)e.VerticalOffset;
            bool atEnd = e.VerticalOffset >= e.ExtentHeight - e.ViewportHeight - 1;
            _follow = _query.Length == 0 && atEnd && _page.End >= AvailableRows;
            _position = position;

            // Recenter the bounded window before reaching either edge. Overlap
            // keeps the current logical row visible when older/newer data arrives.
            if (!_reading && !_refreshPending &&
                ((_page.Start > 0 && e.VerticalChange < 0 && e.VerticalOffset < 40) ||
                (_page.End < AvailableRows && e.VerticalChange > 0 && e.ExtentHeight - e.ViewportHeight - e.VerticalOffset < 40)))
            {
                RequestPosition(position, false);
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
                RequestPosition(Math.Min(AvailableRows - 1, _page.Start + (long)_logScrollViewer.VerticalOffset + 3), false);
                e.Handled = true;
            }
        }

        private void UpdateScrollBar()
        {
            _updatingScrollBar = true;
            try
            {
                long count = AvailableRows;
                double viewport = Math.Max(1, _logScrollViewer?.ViewportHeight ?? 1);
                HistoryScrollBar.ViewportSize = viewport;
                HistoryScrollBar.LargeChange = viewport;
                HistoryScrollBar.Maximum = Math.Max(0, count - (long)viewport);
                HistoryScrollBar.IsEnabled = count > 0;
                HistoryScrollBar.Value = _follow ? HistoryScrollBar.Maximum : Math.Min(_position, HistoryScrollBar.Maximum);
                StatusText.Text = count == 0 ? ResourceText("ConsoleNoMatches")
                    : $"{Math.Min(count, (long)HistoryScrollBar.Value + 1):N0} / {count:N0}";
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

            bool follow = _query.Length == 0 && e.NewValue >= HistoryScrollBar.Maximum;
            RequestPosition((long)e.NewValue, follow);
        }

        private void LivePage_Click(object sender, RoutedEventArgs e)
        {
            // Rebuild the search snapshot explicitly to include newly arrived lines.
            _searchIndex?.Dispose();
            _searchIndex = null;
            _page = null;
            RequestPosition(0, true);
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!(sender is TextBox box) || _store == null)
                return;

            _query = box.Text ?? string.Empty;
            _searchIndex?.Dispose();
            _searchIndex = null;
            _page = null;
            HistoryScrollBar.IsEnabled = false;
            _searchAfter = DateTime.UtcNow.AddMilliseconds(250);
            RequestPosition(0, true);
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
