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
        private long _boundary = long.MaxValue;
        private bool _backward = true;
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
                UpdateButtons();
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
            RequestPage(long.MaxValue, true, true);
        }

        private void ReleaseSession()
        {
            if (_gameManager != null && _receiveLog != null)
                _gameManager.ProcessDataReceived -= _receiveLog;

            _generation++;
            _readCancellation?.Cancel();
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

        private void RequestPage(long boundary, bool backward, bool follow)
        {
            _generation++;
            _readCancellation?.Cancel();
            _boundary = boundary;
            _backward = backward;
            _follow = follow;
            _refreshPending = true;
            UpdateButtons();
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
                if (!_follow && _query.Length == 0)
                    UpdateButtons();

                return;
            }

            // Do not invalidate a user's selection while they are copying a fragment.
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
            long boundary = _boundary;
            bool backward = _backward;

            if (requested)
                StatusText.Text = ResourceText("LoadingEllipsis");

            try
            {
                var page = await Task.Run(() => store.ReadPage(boundary, backward, query, cancellation.Token));
                if (_closed || generation != _generation)
                    return;

                if (page.Rows.Count == 0 && _page != null && !_follow && query.Length != 0)
                {
                    StatusText.Text = ResourceText("ConsoleNoMoreMatches");
                    if (backward)
                        PreviousPageButton.IsEnabled = false;
                    else
                        NextPageButton.IsEnabled = false;
                    return;
                }

                _publishingPage = true;
                _page = page;
                LogsContainer.ItemsSource = page.Rows;
                StatusText.Text = page.Rows.Count == 0
                    ? ResourceText("ConsoleNoMatches")
                    : $"{page.Start + 1:N0} – {page.End:N0} / {page.Total:N0}";

                if (page.Rows.Count != 0)
                    LogsContainer.ScrollIntoView(_follow ? page.Rows[page.Rows.Count - 1] : page.Rows[0]);

                UpdateButtons();
                // Let the virtualized list finish its layout and programmatic scroll
                // before interpreting scroll events as a user action.
                await Dispatcher.Yield(DispatcherPriority.Loaded);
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
                _readCancellation = null;
                cancellation.Dispose();
                _publishingPage = false;
                _reading = false;
            }
        }

        private void OnLogScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (_publishingPage || !_follow || _page == null || _query.Length != 0 ||
                e.VerticalChange >= 0 || e.VerticalOffset >= e.ExtentHeight - e.ViewportHeight - 1)
            {
                return;
            }

            // Keep the current page stable when the reader scrolls up.
            // Only the explicit Latest action resumes following the stream.
            _follow = false;
            _generation++;
            _readCancellation?.Cancel();
            _refreshPending = false;
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            PreviousPageButton.IsEnabled = _page != null && _page.Start > 0;
            NextPageButton.IsEnabled = _page != null && _store != null && _page.End < _store.Count;
        }

        private void PreviousPage_Click(object sender, RoutedEventArgs e)
        {
            if (_page != null)
                RequestPage(_page.Start, true, false);
        }

        private void NextPage_Click(object sender, RoutedEventArgs e)
        {
            if (_page != null)
                RequestPage(_page.End, false, false);
        }

        private void LivePage_Click(object sender, RoutedEventArgs e)
        {
            RequestPage(long.MaxValue, true, true);
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!(sender is TextBox box) || _store == null)
                return;

            _query = box.Text ?? string.Empty;
            _page = null;
            _searchAfter = DateTime.UtcNow.AddMilliseconds(250);
            RequestPage(long.MaxValue, true, true);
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
