using System;
using System.Collections.Generic;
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
using Lexplosion.Logic.DTO;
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
    private readonly ObservableCollection<LocalSkin> _catalog = new();
    private readonly ObservableCollection<CapeData> _capes = new();
    private readonly CancellationTokenSource _lifetime = new();

    public ICollectionView Catalog { get; }
    public ICollectionView DisplayedSkins => IsCatalogTab ? Catalog : Skins;
    public IEnumerable<CapeData> Capes => _capes;
    public bool HasCapes => _capes.Count != 0;
    public ICommand ApplySkinCommand { get; }
    public ICommand ApplyCapeCommand { get; }
    public ICommand ShowCurrentSkinCommand { get; }
    private bool _accountSlim;
    private bool _busy;
    private bool _loadingAccount;
    private CapeData? _selectedCape;

    public bool IsCatalogTab => SelectedTab == 1;
    public bool IsCapesTab => SelectedTab == 2;
    public bool IsSkinsTab => !IsCapesTab;
    public bool HasCurrentSkin => _accountTexture != null && !IsNightWorldMock;
    public bool IsPreviewInstalled => HasCurrentSkin && IsSlim == _accountSlim && (SelectedSkin == null || SelectedSkin.IsInstalled);
    public bool CanApplySkin => !_closed && !_busy && !_loadingAccount && IsSkinsTab && SelectedAccount != null &&
        (SelectedSkin != null || _accountTexture != null) && !IsPreviewInstalled && _appCore.Settings.ServiceContainer.SkinsService.CanSetSkin(SelectedAccount);
    public bool CanApplyCape => !_closed && !_busy && !_loadingAccount && IsCapesTab && SelectedAccount?.AccountType == AccountType.NightWorld &&
        SelectedCape != null && !SelectedCape.IsActive;
    public bool IsApplyUnavailable => IsSkinsTab && SelectedAccount != null && !_appCore.Settings.ServiceContainer.SkinsService.CanSetSkin(SelectedAccount);

    public CapeData? SelectedCape
    {
        get => _selectedCape;
        set
        {
            if (RaiseAndSetIfChanged(ref _selectedCape, value))
                UpdateActions();
        }
    }

    private void UpdateActions()
    {
        OnPropertyChanged(nameof(HasCurrentSkin));
        OnPropertyChanged(nameof(IsPreviewInstalled));
        OnPropertyChanged(nameof(CanApplySkin));
        OnPropertyChanged(nameof(CanApplyCape));
        OnPropertyChanged(nameof(IsApplyUnavailable));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>
    /// Compares decoded pixels rather than filenames or compressed PNG bytes.
    /// The account must have a confirmed texture before any card is marked installed.
    /// </summary>
    public static bool TexturesEqual(BitmapSource first, BitmapSource second)
    {
        if (ReferenceEquals(first, second))
            return true;

        if (first.PixelWidth != second.PixelWidth || first.PixelHeight != second.PixelHeight || first.Format != second.Format)
            return false;

        int stride = (first.PixelWidth * first.Format.BitsPerPixel + 7) / 8;
        var left = new byte[stride * first.PixelHeight];
        var right = new byte[left.Length];
        first.CopyPixels(left, stride, 0);
        second.CopyPixels(right, stride, 0);
        return left.SequenceEqual(right);
    }

    private void UpdateInstalledCards()
    {
        foreach (var skin in _skins.Concat(_catalog))
        {
            skin.IsInstalled = HasCurrentSkin && (skin.BuiltInSlim == null || skin.BuiltInSlim == _accountSlim) &&
                TexturesEqual(skin.Texture, _accountTexture!);
        }

        UpdateActions();
    }

    public Account[] Accounts { get; }
    public ICollectionView Skins { get; }
    public ICommand ImportCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand RefreshCommand { get; }

    private CancellationTokenSource? _accountLoad;
    private bool _closed;
    private BitmapSource? _accountTexture;
    private bool _isNightWorldMock;
    public bool IsNightWorldMock
    {
        get => _isNightWorldMock;
        private set => RaiseAndSetIfChanged(ref _isNightWorldMock, value);
    }

    public BitmapSource PreviewTexture => SelectedSkin?.Texture ?? _accountTexture ?? SkinTexture.GetDefault(false);

    private Account? _selectedAccount;
    public Account? SelectedAccount
    {
        get => _selectedAccount;
        set
        {
            if (RaiseAndSetIfChanged(ref _selectedAccount, value))
                _ = LoadAccountSkinAsync(value);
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
                bool slim = value == null ? _accountSlim : value.BuiltInSlim ?? (value.IsInstalled && _accountSlim);
                ModelIndex = slim ? 1 : 0;
                OnPropertyChanged(nameof(PreviewTexture));
                UpdateActions();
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
            {
                OnPropertyChanged(nameof(IsSlim));
                UpdateActions();
            }
        }
    }

    public bool IsSlim => ModelIndex == 1;

    private string _searchText = string.Empty;
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (RaiseAndSetIfChanged(ref _searchText, value))
            {
                Skins.Refresh();
                Catalog.Refresh();
            }
        }
    }

    private int _selectedTab;
    public int SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (RaiseAndSetIfChanged(ref _selectedTab, value))
            {
                SelectedSkin = null;
                SearchText = string.Empty;
                OnPropertyChanged(nameof(IsLocalTab));
                OnPropertyChanged(nameof(IsCatalogTab));
                OnPropertyChanged(nameof(IsCapesTab));
                OnPropertyChanged(nameof(IsSkinsTab));
                OnPropertyChanged(nameof(DisplayedSkins));
                UpdateActions();
            }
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
        Catalog = new ListCollectionView(_catalog);
        Skins.Filter = Catalog.Filter = item => item is LocalSkin skin && skin.Name.IndexOf(SearchText ?? string.Empty, StringComparison.OrdinalIgnoreCase) >= 0;
        // A small built-in collection is usable without inventing an online catalog.
        _catalog.Add(new LocalSkin("Steve", SkinTexture.GetDefault(false), false));
        _catalog.Add(new LocalSkin("Alex", SkinTexture.GetDefault(true), true));
        ApplySkinCommand = new RelayCommand(async _ => await ApplySkinAsync(), _ => CanApplySkin);
        ApplyCapeCommand = new RelayCommand(async _ => await ApplyCapeAsync(), _ => CanApplyCape);
        ShowCurrentSkinCommand = new RelayCommand(_ =>
        {
            SelectedSkin = null;
            ModelIndex = _accountSlim ? 1 : 0;
        }, _ => HasCurrentSkin || IsNightWorldMock);
        ImportCommand = new RelayCommand(_ => ChooseFiles());
        OpenFolderCommand = new RelayCommand(_ => OpenFolder());
        RefreshCommand = new RelayCommand(_ => Refresh());
        Refresh();
        Closed += () =>
        {
            _closed = true;
            _lifetime.Cancel();
            _accountLoad?.Cancel();
            if (!_busy)
                _lifetime.Dispose();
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
        _loadingAccount = true;
        _accountTexture = null;
        _accountSlim = false;
        IsNightWorldMock = false;
        _capes.Clear();
        SelectedCape = null;
        OnPropertyChanged(nameof(HasCapes));
        Status = string.Empty;
        UpdateInstalledCards();
        SelectedSkin = null;
        ModelIndex = 0;
        OnPropertyChanged(nameof(PreviewTexture));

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
                _accountSlim = result.IsSlim;
                IsNightWorldMock = result.IsMock;
            }

            if (SelectedSkin == null)
            {
                ModelIndex = _accountSlim ? 1 : 0;
                OnPropertyChanged(nameof(PreviewTexture));
            }

            UpdateInstalledCards();
            var capes = await _appCore.Settings.ServiceContainer.SkinsService.GetCapesAsync(account, request.Token);
            if (_closed || request.IsCancellationRequested || !ReferenceEquals(_accountLoad, request))
                return;

            foreach (var cape in capes)
            {
                _capes.Add(cape);
            }

            SelectedCape = _capes.FirstOrDefault(cape => cape.IsActive);
            OnPropertyChanged(nameof(HasCapes));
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
            {
                _accountLoad = null;
                _loadingAccount = false;
                UpdateActions();
            }

            request.Dispose();
        }
    }

    /// <summary>
    /// Applies the selected texture through the provider. A simulated response
    /// never changes the confirmed installed-skin state.
    /// </summary>
    private async Task ApplySkinAsync()
    {
        if (!CanApplySkin || SelectedAccount == null)
            return;

        var account = SelectedAccount;
        var texture = PreviewTexture;
        bool slim = IsSlim;
        var token = _lifetime.Token;
        _busy = true;
        UpdateActions();

        try
        {
            using var stream = new MemoryStream();
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(texture));
            encoder.Save(stream);
            var data = new SkinData(stream.ToArray(), slim);
            var result = await _appCore.Settings.ServiceContainer.SkinsService.SetSkinAsync(account, data, token);
            if (_closed || !ReferenceEquals(account, SelectedAccount))
                return;

            if (result == SkinOperationResult.Success)
            {
                _accountTexture = texture;
                _accountSlim = slim;
                IsNightWorldMock = false;
                UpdateInstalledCards();
            }

            ShowOperationResult(result);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (LocalSkinStore.IsFileError(ex) || ex is System.Net.Http.HttpRequestException)
        {
            if (!_closed && ReferenceEquals(account, SelectedAccount))
                Status = Resource("SkinApplyFailed");
        }
        finally
        {
            _busy = false;
            if (_closed)
                _lifetime.Dispose();
            else
                UpdateActions();
        }
    }

    private async Task ApplyCapeAsync()
    {
        if (!CanApplyCape || SelectedAccount == null || SelectedCape == null)
            return;

        var account = SelectedAccount;
        var cape = SelectedCape;
        var token = _lifetime.Token;
        _busy = true;
        UpdateActions();

        try
        {
            var result = await _appCore.Settings.ServiceContainer.SkinsService.SetCapeAsync(account, cape.Id, token);
            if (_closed || !ReferenceEquals(account, SelectedAccount))
                return;

            if (result == SkinOperationResult.Success)
            {
                var capes = await _appCore.Settings.ServiceContainer.SkinsService.GetCapesAsync(account, token);
                if (_closed || !ReferenceEquals(account, SelectedAccount))
                    return;

                _capes.Clear();
                foreach (var availableCape in capes)
                {
                    _capes.Add(availableCape);
                }

                SelectedCape = _capes.FirstOrDefault(item => item.IsActive);
                OnPropertyChanged(nameof(HasCapes));
            }

            ShowOperationResult(result);
        }
        catch (OperationCanceledException)
        {
        }
        catch (System.Net.Http.HttpRequestException)
        {
            if (!_closed && ReferenceEquals(account, SelectedAccount))
                Status = Resource("SkinApplyFailed");
        }
        finally
        {
            _busy = false;
            if (_closed)
                _lifetime.Dispose();
            else
                UpdateActions();
        }
    }

    private void ShowOperationResult(SkinOperationResult result)
    {
        switch (result)
        {
            case SkinOperationResult.Success:
                Status = Resource("SkinApplied");
                break;
            case SkinOperationResult.Simulated:
                Status = Resource("SkinApplySimulated");
                break;
            default:
                Status = Resource("SkinApplyFailed");
                break;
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

        UpdateInstalledCards();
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
            UpdateInstalledCards();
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

            UpdateInstalledCards();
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
