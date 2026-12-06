using Lexplosion.UI.WPF.Commands;
using Lexplosion.UI.WPF.Controls.Message.Core;
using Lexplosion.UI.WPF.Core.Modal;
using Lexplosion.UI.WPF.Mvvm.Models.Modal;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;

namespace Lexplosion.UI.WPF.Mvvm.ViewModels.Modal
{
    public sealed class JvmArgsEditorViewModel : ActionModalViewModelBase
    {
        public JvmArgsEditorModel Model { get; }
        private readonly Action<string> _onSave;
        private readonly IMessageService _messageService;
        private readonly string _initialArgs;
        private readonly string _initialRebuilt;

        public event Action<JvmArgEntry> FocusNewEntryRequested;

        public ObservableCollection<JvmArgEntry> Entries { get; }

        public bool HasEntries => Entries.Count > 0;
        public bool HasChanges => !string.Equals(GetArguments(), _initialRebuilt, StringComparison.Ordinal) || Entries.Any(entry => string.IsNullOrWhiteSpace(entry.Key));

        private readonly HashSet<JvmArgEntry> _observedEntries = new();
        public bool HasNoEntries => Entries.Count == 0;

        public bool HasNoVisibleEntries => FilteredEntries.IsEmpty;

        public string EmptyMessage => App.Current.Resources[HasEntries ? "JVMArgsEditorNoResults" : "JVMArgsEditorEmpty"] as string;

        public string EntriesSummary => string.Format(App.Current.Resources["JVMArgsEditorTotal"] as string, Entries.Count);

        private ConfirmActionViewModel _confirmation;
        public ConfirmActionViewModel Confirmation
        {
            get => _confirmation;
            private set
            {
                if (RaiseAndSetIfChanged(ref _confirmation, value))
                    OnPropertyChanged(nameof(IsConfirming));
            }
        }

        public bool IsConfirming => Confirmation != null;

        private ICollectionView _filteredEntries;
        public ICollectionView FilteredEntries
        {
            get => _filteredEntries;
            set
            {
                _filteredEntries = value;
                OnPropertyChanged();
            }
        }

        private string _searchText;
        public string SearchText
        {
            get => _searchText;
            set
            {
                if (RaiseAndSetIfChanged(ref _searchText, value))
                    FilterEntries();
            }
        }

        #region Commands

        private RelayCommand _addEntryCommand;
        public ICommand AddEntryCommand
        {
            get => RelayCommand.GetCommand(ref _addEntryCommand, obj =>
            {
                SearchText = string.Empty;
                var entry = new JvmArgEntry(string.Empty, string.Empty);
                Entries.Insert(0, entry);
                FilteredEntries.Refresh();
                UpdateHasEntries();
                FocusNewEntryRequested?.Invoke(entry);
            });
        }

        private RelayCommand _removeEntryCommand;
        public ICommand RemoveEntryCommand
        {
            get => RelayCommand.GetCommand(ref _removeEntryCommand, obj =>
            {
                if (obj is JvmArgEntry entry && Entries.Contains(entry))
                {
                    Entries.Remove(entry);
                    FilteredEntries.Refresh();
                    UpdateHasEntries();
                }
            });
        }

        private RelayCommand _clearAllCommand;
        public ICommand ClearAllCommand
        {
            get => RelayCommand.GetCommand(ref _clearAllCommand, ConfirmClearAll, _ => HasEntries && !IsConfirming);
        }

        private RelayCommand _resetCommand;
        public ICommand ResetCommand
        {
            get => RelayCommand.GetCommand(ref _resetCommand, ConfirmReset, _ => HasChanges && !IsConfirming);
        }

        #endregion

        public JvmArgsEditorViewModel(string initialArgs, Action<string> onSave, IMessageService messageService)
        {
            Model = new JvmArgsEditorModel();
            _onSave = onSave;
            _messageService = messageService;
            _initialArgs = initialArgs;
            IsCloseAfterCommandExecuted = false;

            var parsed = Model.Parse(initialArgs);
            Entries = new ObservableCollection<JvmArgEntry>(parsed);
            _initialRebuilt = Model.Rebuild(parsed);

            Entries.CollectionChanged += OnEntriesChanged;
            ObserveEntries();

            FilteredEntries = CollectionViewSource.GetDefaultView(Entries);
            FilteredEntries.Filter = FilterPredicate;

            ActionCommandExecutedEvent += OnSave;

            UpdateHasEntries();
        }

        /// <summary>
        /// Tracks edits to existing rows as well as additions, removals and collection resets.
        /// </summary>
        private void ObserveEntries()
        {
            foreach (var entry in _observedEntries.Where(entry => !Entries.Contains(entry)).ToList())
            {
                entry.PropertyChanged -= OnEntryChanged;
                _observedEntries.Remove(entry);
            }

            foreach (var entry in Entries)
            {
                if (_observedEntries.Add(entry))
                    entry.PropertyChanged += OnEntryChanged;
            }
        }

        private void OnEntriesChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            ObserveEntries();
            OnPropertyChanged(nameof(HasChanges));
            CommandManager.InvalidateRequerySuggested();
        }

        private void OnEntryChanged(object sender, PropertyChangedEventArgs e)
        {
            OnPropertyChanged(nameof(HasChanges));
            CommandManager.InvalidateRequerySuggested();
        }

        private void ConfirmReset()
        {
            if (!HasChanges || IsConfirming)
                return;

            var confirmation = new ConfirmActionViewModel(
                App.Current.Resources["JVMArgsEditorReset"] as string,
                App.Current.Resources["JVMArgsEditorResetConfirmation"] as string,
                App.Current.Resources["JVMArgsEditorReset"] as string,
                _ =>
                {
                    SearchText = string.Empty;
                    Entries.Clear();

                    foreach (var entry in Model.Parse(_initialArgs))
                    {
                        Entries.Add(entry);
                    }

                    FilteredEntries.Refresh();
                    UpdateHasEntries();
                });

            confirmation.CloseCommandExecutedEvent += _ =>
            {
                Confirmation = null;
                confirmation.ExecuteClosedEvent();
            };

            Confirmation = confirmation;
        }

        private void ConfirmClearAll()
        {
            var confirmation = new ConfirmActionViewModel(
                App.Current.Resources["JVMArgsEditorClearAll"] as string,
                App.Current.Resources["JVMArgsEditorClearConfirmation"] as string,
                App.Current.Resources["JVMArgsEditorClearAll"] as string,
                _ =>
                {
                    Entries.Clear();
                    FilteredEntries.Refresh();
                    UpdateHasEntries();
                });

            confirmation.CloseCommandExecutedEvent += _ =>
            {
                Confirmation = null;
                confirmation.ExecuteClosedEvent();
            };

            Confirmation = confirmation;
        }

        private void UpdateHasEntries()
        {
            OnPropertyChanged(nameof(HasEntries));
            OnPropertyChanged(nameof(HasNoEntries));
            OnPropertyChanged(nameof(HasNoVisibleEntries));
            OnPropertyChanged(nameof(EmptyMessage));
            OnPropertyChanged(nameof(EntriesSummary));
        }

        /// <summary>
        /// Imports a complete argument list atomically, keeping existing entries intact on failure.
        /// </summary>
        public void ImportArguments(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                _messageService.Error("JVMArgsEditorNoInput", true);
                return;
            }

            if (!Model.HasBalancedQuotes(text))
            {
                _messageService.Error("JVMArgsEditorInvalidQuotes", true);
                return;
            }

            if (!Model.IsArgumentList(text))
            {
                _messageService.Error("JVMArgsEditorInvalidPaste", true);
                return;
            }

            var merged = Model.MergeAndDeduplicate(new List<JvmArgEntry>(Entries), text);
            var added = merged.Count - Entries.Count;

            using (FilteredEntries.DeferRefresh())
            {
                foreach (var entry in merged.Skip(Entries.Count).ToList())
                    Entries.Add(entry);
            }

            SearchText = string.Empty;
            UpdateHasEntries();
            _messageService.Success("JVMArgsEditorPasteResult", true, added);
        }

        /// <summary>
        /// Returns all current arguments, regardless of the active search filter.
        /// </summary>
        public string GetArguments()
        {
            return Model.Rebuild(Entries.ToList());
        }

        public void NotifyCopied()
        {
            _messageService.Success("JVMArgsEditorCopied", true);
        }

        public void NotifyClipboardError()
        {
            _messageService.Error("JVMArgsEditorClipboardError", true);
        }

        private void OnSave(object obj)
        {
            var entries = new List<JvmArgEntry>(Entries);
            var result = Model.Rebuild(entries);
            if (entries.Any(entry => string.IsNullOrWhiteSpace(entry.Key)))
            {
                _messageService.Error("JVMArgsEditorInvalidEntry", true);
                return;
            }

            if (!Model.HasBalancedQuotes(result))
            {
                _messageService.Error("JVMArgsEditorInvalidQuotes", true);
                return;
            }

            _onSave?.Invoke(result == _initialRebuilt ? _initialArgs : result);
            CloseCommand.Execute(obj);
        }

        private bool FilterPredicate(object obj)
        {
            if (string.IsNullOrWhiteSpace(SearchText))
                return true;

            if (obj is JvmArgEntry entry)
            {
                return (entry.Key?.IndexOf(SearchText, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0
                    || (entry.Value?.IndexOf(SearchText, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0;
            }

            return false;
        }

        private void FilterEntries()
        {
            FilteredEntries.Refresh();
            UpdateHasEntries();
        }
    }
}
