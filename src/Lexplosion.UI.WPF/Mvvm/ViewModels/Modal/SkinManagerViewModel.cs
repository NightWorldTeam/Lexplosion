using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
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
    private readonly ObservableCollection<LocalSkin> _localSkins = new();
    private readonly ObservableCollection<LocalSkin> _catalogSkins = new();
    private readonly ObservableCollection<CapeData> _capes = new();
    private readonly CancellationTokenSource _lifetime = new();
    private static readonly ConditionalWeakTable<BitmapSource, byte[]> TexturePixels = new();
    private const int AccountTextureCacheLimit = 8;
    private static readonly TimeSpan AccountTextureCacheLifetime = TimeSpan.FromMinutes(2);
    private readonly LinkedList<(Account Account, BitmapSource Texture, bool Slim, DateTime LoadedAt)> _accountTextures = new();

    public ICollectionView SkinCatalog { get; }
    /// <summary>
    /// Each tab binds to its own stable collection while the outgoing page is
    /// still visible. A transient deselection is not a request to reset the skin.
    /// </summary>
    public LocalSkin? LocalSelectedSkin
    {
        get => FindSelectedSkin(LocalSkins);
        set => SelectFromTab(value, 0);
    }

    public LocalSkin? CatalogSelectedSkin
    {
        get => FindSelectedSkin(SkinCatalog);
        set => SelectFromTab(value, 1);
    }

    private LocalSkin? FindSelectedSkin(ICollectionView skins)
    {
        return SelectedSkin == null ? null : skins.Cast<LocalSkin>().FirstOrDefault(skin => skin.Path == SelectedSkin.Path);
    }

    private void SelectFromTab(LocalSkin? skin, int tab)
    {
        if (SelectedTab != tab || skin == null || SelectedSkin?.Path == skin.Path)
            return;

        SelectedSkin = skin;
    }

    private void NotifySkinSelection()
    {
        OnPropertyChanged(nameof(LocalSelectedSkin));
        OnPropertyChanged(nameof(CatalogSelectedSkin));
    }

    private const string PreviewCapeId = "preview-migration";
    private static readonly Lazy<BitmapSource> MigrationCape = new(LoadMigrationCape);
    public BitmapSource? PreviewCapeTexture => SelectedCape == null ? null :
        SelectedCape.IsMock ? MigrationCape.Value : null;

    public ICommand ToggleCapeCommand { get; }
    private static readonly Lazy<BitmapSource> MigrationThumbnail = new(() => SkinTexture.Crop(MigrationCape.Value, 1, 1, 10, 16));
    public BitmapSource CapeThumbnail => MigrationThumbnail.Value;

    private static BitmapSource LoadMigrationCape()
    {
        var bitmap = new BitmapImage(new Uri("pack://application:,,,/Lexplosion;component/Assets/images/skins/migration-cape.png"));
        var texture = new FormatConvertedBitmap(bitmap, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        texture.Freeze();
        return texture;
    }

    public IEnumerable<CapeData> SkinCapes => _capes;
    public bool HasCapes => _capes.Count != 0;
    private bool _accountSlim;
    private bool _busy;
    public bool CanChangeAccount => !_closed && !_busy;
    private bool _loadingAccount;
    private CapeData? _selectedCape;

    public bool IsCatalogTab => SelectedTab == 1;
    public bool IsCapesTab => SelectedTab == 2;
    public bool IsSkinsTab => !IsCapesTab;
    public bool HasCurrentSkin => _accountTexture != null && !IsNightWorldMock;
    public bool IsPreviewInstalled => HasCurrentSkin && IsSlim == _accountSlim && (SelectedSkin == null || TexturesEqual(SelectedSkin.Texture, _accountTexture!));
    private bool HasPendingSkin => SelectedAccount != null &&
        (SelectedSkin != null || (_accountTexture != null && IsSlim != _accountSlim)) && !IsPreviewInstalled;
    private bool HasPendingCape => SelectedAccount != null && (SelectedCape == null
        ? _capes.Any(cape => cape.IsActive)
        : !SelectedCape.IsActive);

    public bool CanApplySkin => !_closed && !_busy && !_loadingAccount && HasPendingSkin &&
        _appCore.Settings.ServiceContainer.SkinsService.CanSetSkin(SelectedAccount!);
    public bool CanApplyCape => !_closed && !_busy && !_loadingAccount && HasPendingCape &&
        SelectedAccount?.AccountType == AccountType.NightWorld && SelectedCape?.Id != PreviewCapeId;
    public bool HasPendingChanges => HasPendingSkin || HasPendingCape;

    public bool CanConfirmChanges => HasPendingChanges &&
        (!HasPendingSkin || CanApplySkin) && (!HasPendingCape || CanApplyCape);
    public ICommand ConfirmChangesCommand { get; }
    public ICommand ResetChangesCommand { get; }

    public CapeData? SelectedCape
    {
        get => _selectedCape;
        set
        {
            if (RaiseAndSetIfChanged(ref _selectedCape, value))
            {
                OnPropertyChanged(nameof(PreviewCapeTexture));
                UpdateActions();
            }
        }
    }

    private void UpdateActions()
    {
        OnPropertyChanged(nameof(CanChangeAccount));
        OnPropertyChanged(nameof(HasCurrentSkin));
        OnPropertyChanged(nameof(IsPreviewInstalled));
        OnPropertyChanged(nameof(CanApplySkin));
        OnPropertyChanged(nameof(CanApplyCape));
        OnPropertyChanged(nameof(HasPendingChanges));
        OnPropertyChanged(nameof(CanConfirmChanges));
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

        return GetTexturePixels(first).SequenceEqual(GetTexturePixels(second));
    }

    /// <summary>
    /// Reuses decoded pixels only for immutable textures. Weak keys allow
    /// removed wardrobe entries and expired account textures to be collected.
    /// </summary>
    private static byte[] GetTexturePixels(BitmapSource texture)
    {
        return texture.IsFrozen ? TexturePixels.GetValue(texture, ReadTexturePixels) : ReadTexturePixels(texture);
    }

    private static byte[] ReadTexturePixels(BitmapSource texture)
    {
        int stride = (texture.PixelWidth * texture.Format.BitsPerPixel + 7) / 8;
        var pixels = new byte[stride * texture.PixelHeight];
        texture.CopyPixels(pixels, stride, 0);
        return pixels;
    }

    private void UpdateInstalledCards()
    {
        foreach (var skin in _localSkins.Concat(_catalogSkins))
        {
            skin.IsInstalled = HasCurrentSkin && ((skin.BuiltInSlim ?? skin.PreferredSlim) is not bool modelSlim || modelSlim == _accountSlim) &&
                TexturesEqual(skin.Texture, _accountTexture!);
        }

        NotifySkinSelection();
        UpdateActions();
    }

    public Account[] Accounts { get; }
    public ICollectionView LocalSkins { get; }
    public ICommand ImportCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand RefreshCommand { get; }

    private CancellationTokenSource? _accountLoad;
    private CancellationTokenSource? _wardrobeLoad;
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
            if (ReferenceEquals(_selectedAccount, value))
                return;

            if (!CanChangeAccount || !ConfirmDiscardChanges())
            {
                // The binding is still updating its source. Restore the
                // accepted selection after the current binding transfer.
                System.Windows.Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.DataBind,
                    new Action(() => OnPropertyChanged(nameof(SelectedAccount))));
                return;
            }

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
                bool slim = value == null ? _accountSlim : value.BuiltInSlim ?? value.PreferredSlim ?? (value.IsInstalled && _accountSlim);
                SetPreviewModel(slim ? 1 : 0);
                OnPropertyChanged(nameof(PreviewTexture));
                NotifySkinSelection();
                UpdateActions();
            }
        }
    }

    private int _modelIndex;
    private bool _restoringModel;
    public int ModelIndex
    {
        get => _modelIndex;
        set
        {
            if (RaiseAndSetIfChanged(ref _modelIndex, value))
            {
                OnPropertyChanged(nameof(IsSlim));
                if (!_restoringModel)
                    SaveSelectedModel();

                UpdateActions();
            }
        }
    }

    public bool IsSlim => ModelIndex == 1;

    private void SetPreviewModel(int index)
    {
        _restoringModel = true;
        try
        {
            ModelIndex = index;
        }
        finally
        {
            _restoringModel = false;
        }
    }

    /// <summary>
    /// Persists explicit model changes for imported cards only. Updating the
    /// preview from account data or selection must not write metadata.
    /// </summary>
    private void SaveSelectedModel()
    {
        if (_closed || SelectedSkin == null || !SelectedSkin.CanModify || (ModelIndex != 0 && ModelIndex != 1))
            return;

        int index = _localSkins.ToList().FindIndex(skin => skin.Path == SelectedSkin.Path);
        if (index < 0)
            return;

        try
        {
            var updated = _store.SaveModel(_localSkins[index], IsSlim);
            _localSkins[index] = updated;
            _selectedSkin = updated;
            OnPropertyChanged(nameof(SelectedSkin));
            RefreshCatalog();
            UpdateInstalledCards();
            RestartWardrobeLoad();
        }
        catch (Exception ex) when (LocalSkinStore.IsFileError(ex))
        {
            Status = Resource("SkinFileOperationFailed");
        }
    }

    private int _sortIndex;
    public int SortIndex
    {
        get => _sortIndex;
        set
        {
            if (value < 0 || value > 2)
                return;

            if (RaiseAndSetIfChanged(ref _sortIndex, value))
            {
                ApplyWardrobeSort((ListCollectionView)LocalSkins, value);
                ApplyWardrobeSort((ListCollectionView)SkinCatalog, value);
                NotifySkinSelection();
            }
        }
    }

    /// <summary>
    /// Keeps built-in skins first and sorts only imported entries.
    /// Index zero restores the collection's original order.
    /// </summary>
    public static void ApplyWardrobeSort(ListCollectionView view, int index)
    {
        using (view.DeferRefresh())
        {
            view.SortDescriptions.Clear();
            if (index == 0)
                return;

            view.SortDescriptions.Add(new SortDescription(nameof(LocalSkin.CanModify), ListSortDirection.Ascending));
            view.SortDescriptions.Add(new SortDescription(nameof(LocalSkin.Name), index == 1 ? ListSortDirection.Ascending : ListSortDirection.Descending));
            view.SortDescriptions.Add(new SortDescription(nameof(LocalSkin.Path), ListSortDirection.Ascending));
        }
    }

    private string _searchText = string.Empty;
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (RaiseAndSetIfChanged(ref _searchText, value))
            {
                LocalSkins.Refresh();
                SkinCatalog.Refresh();
                NotifySkinSelection();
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
                OnPropertyChanged(nameof(IsLocalTab));
                OnPropertyChanged(nameof(IsCatalogTab));
                OnPropertyChanged(nameof(IsCapesTab));
                OnPropertyChanged(nameof(IsSkinsTab));
                NotifySkinSelection();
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
        LocalSkins = new ListCollectionView(_localSkins);
        SkinCatalog = new ListCollectionView(_catalogSkins);
        LocalSkins.Filter = SkinCatalog.Filter = item => item is LocalSkin skin && skin.Name.IndexOf(SearchText ?? string.Empty, StringComparison.OrdinalIgnoreCase) >= 0;
        ImportCommand = new RelayCommand(_ => ChooseFiles());
        OpenFolderCommand = new RelayCommand(_ => OpenFolder());
        ConfirmChangesCommand = new RelayCommand(async _ =>
        {
            if (!CanConfirmChanges)
                return;

            var account = SelectedAccount;
            var cape = SelectedCape;
            bool applyCape = HasPendingCape;

            if (HasPendingSkin)
                await ApplySkinAsync();

            if (!_closed && ReferenceEquals(account, SelectedAccount) &&
                applyCape && ReferenceEquals(cape, SelectedCape) && CanApplyCape)
                await ApplyCapeAsync();
        }, _ => CanConfirmChanges);
        ResetChangesCommand = new RelayCommand(_ => ResetPendingChanges(), _ => !_closed && HasPendingChanges && !_busy && !_loadingAccount);
        RefreshCommand = new RelayCommand(_ => _ = RefreshAsync());
        ToggleCapeCommand = new RelayCommand(parameter =>
        {
            if (!_closed && !_busy && !_loadingAccount && parameter is CapeData cape && IsCapesTab)
                SelectedCape = ReferenceEquals(SelectedCape, cape) ? null : cape;
        }, _ => !_closed && !_busy && !_loadingAccount);
        _localSkins.Add(new LocalSkin("Steve", SkinTexture.GetDefault(false), false));
        _localSkins.Add(new LocalSkin("Alex", SkinTexture.GetDefault(true), true));
        RefreshCatalog();
        Closed += OnClosed;
        _capes.Add(new CapeData(PreviewCapeId, "Migration", false, isMock: true));
        SelectedAccount = Account.LaunchAccount ?? Accounts.FirstOrDefault();
        _ = RefreshAsync();
    }

    /// <summary>
    /// Guards account changes and ordinary modal closure against losing
    /// pending account edits. Local wardrobe model preferences are already saved.
    /// </summary>
    private bool ConfirmDiscardChanges()
    {
        if (_confirmingDiscard)
            return false;

        bool pendingSkin = HasPendingSkin && _appCore.Settings.ServiceContainer.SkinsService.CanSetSkin(SelectedAccount!);
        bool pendingCape = HasPendingCape && SelectedAccount?.AccountType == AccountType.NightWorld && SelectedCape?.Id != PreviewCapeId;
        if (!pendingSkin && !pendingCape)
            return true;

        _confirmingDiscard = true;
        try
        {
            return System.Windows.MessageBox.Show(Resource("SkinDiscardChanges"), Resource("SkinUnsavedChanges"),
                System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning,
                System.Windows.MessageBoxResult.No) == System.Windows.MessageBoxResult.Yes;
        }
        finally
        {
            _confirmingDiscard = false;
        }
    }

    private bool _confirmingDiscard;

    public override bool CanClose()
    {
        return !_busy && ConfirmDiscardChanges();
    }

    /// <summary>
    /// Cancels outstanding work once, even if the modal raises Closed again.
    /// An active apply operation owns disposal of its lifetime token.
    /// </summary>
    private void OnClosed()
    {
        if (_closed)
            return;

        _closed = true;
        Closed -= OnClosed;
        _lifetime.Cancel();
        _accountLoad?.Cancel();
        _wardrobeLoad?.Cancel();
        _accountTextures.Clear();
        if (!_busy)
            _lifetime.Dispose();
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
        _capes.Add(new CapeData(PreviewCapeId, "Migration", false, isMock: true));
        SelectedCape = null;
        OnPropertyChanged(nameof(HasCapes));
        Status = string.Empty;
        UpdateInstalledCards();
        SelectedSkin = null;
        SetPreviewModel(0);
        OnPropertyChanged(nameof(PreviewTexture));

        try
        {
            if (account == null)
                return;

            if (!TryGetAccountTexture(account))
            {
                var result = await _appCore.Settings.ServiceContainer.SkinsService.GetSkinAsync(account, request.Token);
                if (_closed || request.IsCancellationRequested || !ReferenceEquals(_accountLoad, request))
                    return;

                if (result != null)
                {
                    using var stream = new MemoryStream(result.Png, false);
                    _accountTexture = SkinTexture.Load(stream);
                    _accountSlim = result.IsSlim;
                    IsNightWorldMock = result.IsMock;

                    if (!result.IsMock)
                        CacheAccountTexture(account, _accountTexture, _accountSlim);
                }
            }

            if (SelectedSkin == null)
            {
                SetPreviewModel(_accountSlim ? 1 : 0);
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

            if (SelectedCape == null)
                SelectedCape = _capes.FirstOrDefault(cape => cape.IsActive);

            OnPropertyChanged(nameof(HasCapes));
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (LocalSkinStore.IsFileError(ex) || ex is System.Net.Http.HttpRequestException)
        {
            // Invalid or unavailable remote textures keep the built-in preview.
            // Never publish a failure belonging to an obsolete request.
            if (!_closed && ReferenceEquals(_accountLoad, request))
                Debug.WriteLine(ex);
        }
        finally
        {
            if (ReferenceEquals(_accountLoad, request))
            {
                _accountLoad = null;
                _loadingAccount = false;
                if (!_closed)
                    UpdateActions();
            }

            request.Dispose();
        }
    }

    /// <summary>
    /// Reuses a recent confirmed texture for this account within the modal.
    /// Mock responses and missing textures are never cached.
    /// </summary>
    private bool TryGetAccountTexture(Account account)
    {
        var node = _accountTextures.First;
        while (node != null)
        {
            var next = node.Next;
            var entry = node.Value;
            if (DateTime.UtcNow - entry.LoadedAt >= AccountTextureCacheLifetime)
            {
                _accountTextures.Remove(node);
            }
            else if (ReferenceEquals(entry.Account, account))
            {
                _accountTextures.Remove(node);
                _accountTextures.AddFirst(node);
                _accountTexture = entry.Texture;
                _accountSlim = entry.Slim;
                return true;
            }

            node = next;
        }

        return false;
    }

    private void CacheAccountTexture(Account account, BitmapSource texture, bool slim)
    {
        var node = _accountTextures.First;
        while (node != null)
        {
            var next = node.Next;
            if (ReferenceEquals(node.Value.Account, account))
                _accountTextures.Remove(node);

            node = next;
        }

        _accountTextures.AddFirst((account, texture, slim, DateTime.UtcNow));
        if (_accountTextures.Count > AccountTextureCacheLimit)
            _accountTextures.RemoveLast();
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
                CacheAccountTexture(account, texture, slim);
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
        if (!CanApplyCape || SelectedAccount == null)
            return;

        var account = SelectedAccount;
        var cape = SelectedCape;
        var token = _lifetime.Token;
        _busy = true;
        UpdateActions();

        try
        {
            var result = await _appCore.Settings.ServiceContainer.SkinsService.SetCapeAsync(account, cape?.Id, token);
            if (_closed || !ReferenceEquals(account, SelectedAccount))
                return;

            if (result == SkinOperationResult.Success)
            {
                var capes = await _appCore.Settings.ServiceContainer.SkinsService.GetCapesAsync(account, token);
                if (_closed || !ReferenceEquals(account, SelectedAccount))
                    return;

                _capes.Clear();
                _capes.Add(new CapeData(PreviewCapeId, "Migration", false, isMock: true));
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

    /// <summary>
    /// Restores the confirmed account selection without contacting its provider.
    /// </summary>
    private void ResetPendingChanges()
    {
        SelectedCape = _capes.FirstOrDefault(cape => cape.IsActive);
        SelectedSkin = null;
        SetPreviewModel(_accountSlim ? 1 : 0);

        Status = string.Empty;
        UpdateActions();
    }

    /// <summary>
    /// Populates the temporary catalog from the local collection until a catalog
    /// provider is connected. Separate entries prevent selection and file actions
    /// from coupling the two collections.
    /// </summary>
    private void RefreshCatalog()
    {
        _catalogSkins.Clear();
        foreach (var skin in _localSkins)
        {
            _catalogSkins.Add(new LocalSkin(skin.Path, skin.Texture, skin.BuiltInSlim, skin.PreferredSlim));
        }

        NotifySkinSelection();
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
                var existing = _localSkins.FirstOrDefault(skin => string.Equals(skin.Path, latest.Path, StringComparison.OrdinalIgnoreCase));
                if (existing != null)
                    _localSkins.Remove(existing);

                _localSkins.Add(latest);
            }
            catch (Exception ex) when (LocalSkinStore.IsFileError(ex))
            {
                failed++;
            }
        }

        if (latest != null)
            SelectedSkin = latest;

        RefreshCatalog();
        UpdateInstalledCards();
        Status = failed == 0 ? string.Empty : string.Format(Resource("SkinImportFailed"), failed);
        RestartWardrobeLoad();
    }

    /// <summary>
    /// Loads immutable textures in the background and commits only the latest
    /// snapshot on the UI thread. Selection is captured at commit time.
    /// </summary>
    private async Task RefreshAsync(bool updateStatus = true)
    {
        if (_closed)
            return;

        _wardrobeLoad?.Cancel();
        var request = new CancellationTokenSource();
        _wardrobeLoad = request;

        try
        {
            var skins = await _store.LoadAllAsync(request.Token);
            if (_closed || request.IsCancellationRequested || !ReferenceEquals(_wardrobeLoad, request))
                return;

            string? selectedPath = SelectedSkin?.Path;
            int modelIndex = ModelIndex;
            _localSkins.Clear();
            _localSkins.Add(new LocalSkin("Steve", SkinTexture.GetDefault(false), false));
            _localSkins.Add(new LocalSkin("Alex", SkinTexture.GetDefault(true), true));
            foreach (var skin in skins)
            {
                _localSkins.Add(skin);
            }

            RefreshCatalog();
            SelectedSkin = _localSkins.FirstOrDefault(skin => skin.Path == selectedPath);
            if (SelectedSkin != null)
                SetPreviewModel(modelIndex);

            UpdateInstalledCards();
            if (updateStatus)
                Status = string.Empty;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (LocalSkinStore.IsFileError(ex))
        {
            if (!_closed && ReferenceEquals(_wardrobeLoad, request) && updateStatus)
                Status = Resource("SkinFolderFailed");
        }
        finally
        {
            if (ReferenceEquals(_wardrobeLoad, request))
                _wardrobeLoad = null;

            request.Dispose();
        }
    }

    /// <summary>
    /// Invalidates a snapshot taken before a local file mutation. The replacement
    /// includes the changed files without overwriting the operation's status.
    /// </summary>
    private void RestartWardrobeLoad()
    {
        if (_wardrobeLoad != null)
            _ = RefreshAsync(false);
    }

    public void RenameSkin(LocalSkin skin, string name)
    {
        try
        {
            int index = _localSkins.IndexOf(skin);
            if (index < 0)
                return;

            bool selected = SelectedSkin?.Path == skin.Path;
            int modelIndex = ModelIndex;
            var renamed = _store.Rename(skin, name);
            _localSkins[index] = renamed;
            if (selected)
            {
                SelectedSkin = renamed;
                SetPreviewModel(modelIndex);
            }

            RefreshCatalog();
            UpdateInstalledCards();
            Status = string.Empty;
            RestartWardrobeLoad();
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
            if (SelectedSkin?.Path == skin.Path)
                SelectedSkin = null;

            _localSkins.Remove(skin);
            RefreshCatalog();
            UpdateInstalledCards();
            Status = string.Empty;
            RestartWardrobeLoad();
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
