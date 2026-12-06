using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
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

    private Account? _selectedAccount;
    public Account? SelectedAccount
    {
        get => _selectedAccount;
        set => RaiseAndSetIfChanged(ref _selectedAccount, value);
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
                if (SelectedSkin?.BuiltInSlim is bool slim && slim != IsSlim)
                    SelectedSkin = _skins.FirstOrDefault(skin => skin.BuiltInSlim == IsSlim) ?? SelectedSkin;
            }
        }
    }

    public bool IsSlim => ModelIndex == 1;
    public string PreviewName => SelectedSkin?.Name ?? Resource("Default");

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
        SelectedAccount = Account.LaunchAccount ?? Accounts.FirstOrDefault();
        Skins = new ListCollectionView(_skins);
        Skins.Filter = item => item is LocalSkin skin && skin.Name.IndexOf(SearchText ?? string.Empty, StringComparison.OrdinalIgnoreCase) >= 0;
        ImportCommand = new RelayCommand(_ => ChooseFiles());
        OpenFolderCommand = new RelayCommand(_ => OpenFolder());
        RefreshCommand = new RelayCommand(_ => Refresh());
        Refresh();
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

            SelectedSkin = _skins.FirstOrDefault(skin => skin.Path == selectedPath) ?? _skins.First();
            Status = string.Empty;
        }
        catch (Exception ex) when (LocalSkinStore.IsFileError(ex))
        {
            Status = Resource("SkinFolderFailed");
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
