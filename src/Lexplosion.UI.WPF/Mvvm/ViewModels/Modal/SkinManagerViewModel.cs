using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Windows.Data;
using System.Windows.Input;
using Lexplosion.Logic.Management.Accounts;
using Lexplosion.UI.WPF.Commands;
using Lexplosion.UI.WPF.Controls;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Modal;
using Lexplosion.UI.WPF.Core.Resources.Skin;
using Microsoft.Win32;

namespace Lexplosion.UI.WPF.Mvvm.ViewModels.Modal;

/// <summary>
/// Owns the local wardrobe and an independent account selection for the modal.
/// No account is modified or switched globally.
/// </summary>
public sealed class SkinManagerViewModel : ModalViewModelBase
{
    private readonly AppCore _appCore;
    private readonly LocalSkinStore _store;
    private readonly ObservableCollection<LocalSkin> _skins = new();

    public Account[] Accounts { get; }
    public ICollectionView Skins { get; }
    public ICommand ImportCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand RefreshCommand { get; }

    private CancellationTokenSource? _accountLoad;
    private bool _closed;
    private BitmapSource? _accountTexture;
    public bool IsNightWorldMock => SelectedAccount?.AccountType == AccountType.NightWorld;
    public BitmapSource PreviewTexture => SelectedSkin?.Texture ?? _accountTexture ?? SkinTexture.GetDefault(false);

    private Account? _selectedAccount;
    public Account? SelectedAccount
    {
        get => _selectedAccount;
        set
        {
            if (RaiseAndSetIfChanged(ref _selectedAccount, value))
            {
                OnPropertyChanged(nameof(IsNightWorldMock));
                _ = LoadAccountSkinAsync(value);
            }
        }
    }

    private LocalSkin? _selectedSkin;
    public LocalSkin? SelectedSkin
    {
        get => _selectedSkin;
        set
        {
            if (RaiseAndSetIfChanged(ref _selectedSkin, value))
            {
                if (value?.BuiltInSlim is bool slim)
                    ModelIndex = slim ? 1 : 0;

                OnPropertyChanged(nameof(PreviewName));
                OnPropertyChanged(nameof(PreviewTexture));
            }
        }
    }

    private int _modelIndex;
    public int ModelIndex
    {
        get => _modelIndex;
        set
        {
            if (RaiseAndSetIfChanged(ref _modelIndex, value))
                OnPropertyChanged(nameof(IsSlim));
        }
    }

    public bool IsSlim => ModelIndex == 1;
    public string PreviewName => SelectedSkin?.Name ?? (_accountTexture != null ? SelectedAccount?.Login : null) ?? Resource("Default");

    private string _searchText = string.Empty;
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (RaiseAndSetIfChanged(ref _searchText, value))
                Skins.Refresh();
        }
    }

    private int _selectedTab;
    public int SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (RaiseAndSetIfChanged(ref _selectedTab, value))
                OnPropertyChanged(nameof(IsLocalTab));
        }
    }

    public bool IsLocalTab => SelectedTab == 0;

    private string _status = string.Empty;
    public string Status
    {
        get => _status;
        private set => RaiseAndSetIfChanged(ref _status, value);
    }

    public SkinManagerViewModel(AppCore appCore)
    {
        _appCore = appCore;
        _store = new LocalSkinStore(Path.Combine(appCore.Settings.ServiceContainer.DirectoryService.DirectoryPath, "skins"));
        Accounts = Account.List.ToArray();
        Skins = new ListCollectionView(_skins);
        Skins.Filter = item => item is LocalSkin skin && skin.Name.IndexOf(SearchText ?? string.Empty, StringComparison.OrdinalIgnoreCase) >= 0;
        ImportCommand = new RelayCommand(_ => ChooseFiles());
        OpenFolderCommand = new RelayCommand(_ => OpenFolder());
        RefreshCommand = new RelayCommand(_ => Refresh());
        Refresh();
        Closed += () =>
        {
            _closed = true;
            _accountLoad?.Cancel();
        };
        SelectedAccount = Account.LaunchAccount ?? Accounts.FirstOrDefault();
    }

    /// <summary>
    /// Loads the selected account's public texture without changing its authentication or skin.
    /// A late response must never replace another account or a manually selected wardrobe skin.
    /// </summary>
    private async Task LoadAccountSkinAsync(Account? account)
    {
        _accountLoad?.Cancel();
        var request = new CancellationTokenSource();
        _accountLoad = request;
        _accountTexture = null;
        SelectedSkin = null;
        ModelIndex = 0;
        OnPropertyChanged(nameof(PreviewTexture));
        OnPropertyChanged(nameof(PreviewName));

        try
        {
            if (account == null)
                return;

            var result = await _appCore.Settings.ServiceContainer.SkinsService.GetSkinAsync(account, request.Token);
            if (_closed || request.IsCancellationRequested || !ReferenceEquals(_accountLoad, request))
                return;

            if (result != null)
            {
                using var stream = new MemoryStream(result.Png, false);
                _accountTexture = SkinTexture.Load(stream);
            }
            if (SelectedSkin == null)
            {
                ModelIndex = result?.IsSlim == true ? 1 : 0;
                OnPropertyChanged(nameof(PreviewTexture));
                OnPropertyChanged(nameof(PreviewName));
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (LocalSkinStore.IsFileError(ex))
        {
            // Invalid remote textures keep the built-in preview.
        }
        finally
        {
            if (ReferenceEquals(_accountLoad, request))
                _accountLoad = null;

            request.Dispose();
        }
    }

    private void ChooseFiles()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "PNG (*.png)|*.png",
            Multiselect = true,
            CheckFileExists = true
        };

        if (dialog.ShowDialog() == true)
            Import(dialog.FileNames);
    }

    public void Import(string[] paths)
    {
        SelectedTab = 0;
        SearchText = string.Empty;
        int failed = 0;
        LocalSkin? latest = null;

        foreach (string path in paths)
        {
            try
            {
                latest = _store.Import(path);
                var existing = _skins.FirstOrDefault(skin => string.Equals(skin.Path, latest.Path, StringComparison.OrdinalIgnoreCase));
                if (existing != null)
                    _skins.Remove(existing);

                _skins.Add(latest);
            }
            catch (Exception ex) when (LocalSkinStore.IsFileError(ex))
            {
                failed++;
            }
        }

        if (latest != null)
            SelectedSkin = latest;

        Status = failed == 0 ? string.Empty : string.Format(Resource("SkinImportFailed"), failed);
    }

    private void Refresh()
    {
        string? selectedPath = SelectedSkin?.Path;
        try
        {
            var skins = _store.LoadAll().ToArray();
            _skins.Clear();
            _skins.Add(new LocalSkin("Steve", SkinTexture.GetDefault(false), false));
            _skins.Add(new LocalSkin("Alex", SkinTexture.GetDefault(true), true));
            foreach (var skin in skins)
            {
                _skins.Add(skin);
            }

            SelectedSkin = _skins.FirstOrDefault(skin => skin.Path == selectedPath);
            Status = string.Empty;
        }
        catch (Exception ex) when (LocalSkinStore.IsFileError(ex))
        {
            Status = Resource("SkinFolderFailed");
        }
    }

    public void RenameSkin(LocalSkin skin, string name)
    {
        try
        {
            int index = _skins.IndexOf(skin);
            if (index < 0)
                return;

            bool selected = ReferenceEquals(SelectedSkin, skin);
            var renamed = _store.Rename(skin, name);
            _skins[index] = renamed;
            if (selected)
                SelectedSkin = renamed;

            Status = string.Empty;
        }
        catch (Exception ex) when (LocalSkinStore.IsFileError(ex))
        {
            Status = Resource("SkinFileOperationFailed");
        }
    }

    public void DeleteSkin(LocalSkin skin)
    {
        try
        {
            _store.Delete(skin);
            if (ReferenceEquals(SelectedSkin, skin))
                SelectedSkin = null;

            _skins.Remove(skin);
            Status = string.Empty;
        }
        catch (Exception ex) when (LocalSkinStore.IsFileError(ex))
        {
            Status = Resource("SkinFileOperationFailed");
        }
    }

    public void ExportSkin(LocalSkin skin)
    {
        var dialog = new SaveFileDialog
        {
            Filter = "PNG (*.png)|*.png",
            FileName = skin.Name + ".png",
            DefaultExt = ".png",
            OverwritePrompt = true
        };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            _store.Export(skin, dialog.FileName);
            Status = string.Empty;
        }
        catch (Exception ex) when (LocalSkinStore.IsFileError(ex))
        {
            Status = Resource("SkinFileOperationFailed");
        }
    }

    private void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(_store.DirectoryPath);
            Process.Start(new ProcessStartInfo(_store.DirectoryPath) { UseShellExecute = true });
        }
        catch (Exception ex) when (LocalSkinStore.IsFileError(ex) || ex is Win32Exception)
        {
            Status = Resource("SkinFolderFailed");
        }
    }

    private string Resource(string key)
    {
        return _appCore.Resources[key] as string ?? key;
    }
}
