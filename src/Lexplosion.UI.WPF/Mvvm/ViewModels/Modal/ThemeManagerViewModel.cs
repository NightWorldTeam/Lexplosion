using System;
using System.Collections;
using System.Collections.Specialized;
using System.Linq;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Data;
using System.Windows.Input;
using Lexplosion.UI.WPF.Commands;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Modal;
using Lexplosion.UI.WPF.Core.Objects;
using Lexplosion.UI.WPF.Core.Resources.Theme;
using Lexplosion.UI.WPF.Core.Services;
using Lexplosion.UI.WPF.Mvvm.Models.MainContent.Content.GeneralSettings;
using Lexplosion.UI.WPF.Tools;

namespace Lexplosion.UI.WPF.Mvvm.ViewModels.Modal;

/// <summary>
/// Presents installed themes without duplicating their selection or import state.
/// </summary>
public sealed class ThemeManagerViewModel : ModalViewModelBase
{
    private readonly AppCore _appCore;
    private readonly AppColorThemeService _themeService;
    private readonly ListCollectionView _localThemes;
    private readonly ListCollectionView _favoriteThemes;
    private readonly ListCollectionView _authoredThemes;
    private readonly INotifyCollectionChanged _themeCollection;

    private const int AuthoredThemesTab = 2;

    private ConfirmActionViewModel _confirmation;
    public ConfirmActionViewModel Confirmation
    {
        get => _confirmation; private set
        {
            if (RaiseAndSetIfChanged(ref _confirmation, value))
                OnPropertyChanged(nameof(IsConfirming));
        }
    }

    public bool IsConfirming => Confirmation != null;

    private ThemeEditorViewModel _editor;
    public ThemeEditorViewModel Editor
    {
        get => _editor; private set
        {
            if (RaiseAndSetIfChanged(ref _editor, value))
                OnPropertyChanged(nameof(IsEditing));
        }
    }

    public bool IsEditing => Editor != null;

    private RelayCommand _createThemeCommand;
    public ICommand CreateThemeCommand => RelayCommand.GetCommand(ref _createThemeCommand, () => OpenEditor(null, false));

    private RelayCommand _editThemeCommand;
    public ICommand EditThemeCommand => RelayCommand.GetCommand<Theme>(ref _editThemeCommand, theme => OpenEditor(theme, false), CanManageTheme);

    private RelayCommand _duplicateThemeCommand;
    public ICommand DuplicateThemeCommand => RelayCommand.GetCommand<Theme>(ref _duplicateThemeCommand, theme => OpenEditor(theme, true), value => value is Theme);

    private RelayCommand _returnPreviewCommand;
    public ICommand ReturnPreviewCommand => RelayCommand.GetCommand(ref _returnPreviewCommand, ReturnFromPreview);

    private void OpenEditor(Theme theme, bool duplicate)
    {
        Editor = new ThemeEditorViewModel(_appCore, theme, duplicate, saved =>
        {
            if (saved && (theme == null || duplicate || _themeService.IsAuthoredTheme(theme)))
                ShowThemesTab(AuthoredThemesTab);

            Editor = null;
        }, Preview);
    }

    private void Preview(Theme theme)
    {
        if (_themeService.IsPreviewActive)
            return;

        _themeService.BeginPreview(theme);
        if (!_appCore.ModalNavigationStore.Suspend(this))
            _themeService.EndPreview();
    }

    internal void ReturnFromPreview()
    {
        if (!ReferenceEquals(_appCore.ModalNavigationStore.SuspendedViewModel, this) || _appCore.ModalNavigationStore.CurrentViewModel != null)
            return;

        _themeService.EndPreview();
        _appCore.ModalNavigationStore.Resume();
    }

    public AppearanceSettingsModel Model { get; }
    public ICollectionView Themes => SelectedTab switch
    {
        1 => _favoriteThemes,
        AuthoredThemesTab => _authoredThemes,
        _ => _localThemes
    };

    public bool HasAuthoredThemes => _themeService.Themes.Any(_themeService.IsAuthoredTheme);

    private string _searchText = string.Empty;
    public string SearchText
    {
        get => _searchText; set
        {
            if (RaiseAndSetIfChanged(ref _searchText, value))
                RefreshFilters();
        }
    }

    private int _selectedTab;
    public int SelectedTab
    {
        get => _selectedTab; set
        {
            if (RaiseAndSetIfChanged(ref _selectedTab, value))
                OnPropertyChanged(nameof(Themes));
        }
    }

    private int _paletteFilter;
    public int PaletteFilter
    {
        get => _paletteFilter; set
        {
            if (RaiseAndSetIfChanged(ref _paletteFilter, value))
                RefreshFilters();
        }
    }

    private int _colorFamilyFilter;
    public int ColorFamilyFilter
    {
        get => _colorFamilyFilter; set
        {
            if (RaiseAndSetIfChanged(ref _colorFamilyFilter, value))
                RefreshFilters();
        }
    }

    private RelayCommand _toggleFavoriteCommand;
    public ICommand ToggleFavoriteCommand => RelayCommand.GetCommand<Theme>(ref _toggleFavoriteCommand, _themeService.ToggleFavoriteTheme, CanManageTheme);

    private RelayCommand _exportThemeCommand;
    public ICommand ExportThemeCommand => RelayCommand.GetCommand<Theme>(ref _exportThemeCommand, ExportTheme, CanManageTheme);

    private RelayCommand _showThemeFileCommand;
    public ICommand ShowThemeFileCommand => RelayCommand.GetCommand<Theme>(ref _showThemeFileCommand, ShowThemeFile, CanManageTheme);

    private RelayCommand _resetThemeAccentCommand;
    public ICommand ResetThemeAccentCommand => RelayCommand.GetCommand<Theme>(ref _resetThemeAccentCommand, _themeService.ResetCustomThemeAccent, CanManageTheme);

    private RelayCommand _deleteThemeCommand;
    public ICommand DeleteThemeCommand => RelayCommand.GetCommand<Theme>(ref _deleteThemeCommand, ConfirmDeleteTheme, CanManageTheme);

    private void ConfirmDeleteTheme(Theme theme)
    {
        if (!_themeService.IsInstalledCustomTheme(theme))
            return;

        var confirmation = new ConfirmActionViewModel(
            _appCore.Resources["DeleteThemeTitle"] as string,
            string.Format(_appCore.Resources["DeleteThemeDescription"] as string, theme.Name),
            _appCore.Resources["Delete"] as string,
            _ => DeleteTheme(theme));

        confirmation.CloseCommandExecutedEvent += _ =>
        {
            Confirmation = null;
            confirmation.ExecuteClosedEvent();
        };

        Confirmation = confirmation;
    }

    private void DeleteTheme(Theme theme)
    {
        try
        {
            _themeService.DeleteCustomTheme(theme);
            _appCore.MessageService.Success("ThemeDeleteSuccess", true, theme.Name);
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is InvalidDataException)
        {
            _appCore.MessageService.Error("ThemeDeleteFailed", true, theme.Name);
            Runtime.DebugWrite("Unable to delete theme: " + exception.Message);
        }
    }

    private bool CanManageTheme(object value)
    {
        return value is Theme theme && _themeService.IsInstalledCustomTheme(theme);
    }

    private void ExportTheme(Theme theme)
    {
        var fileName = string.Join("_", theme.Name.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.', ' ');
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Lexplosion themes (*.lexTheme)|*.lexTheme",
            DefaultExt = ".lexTheme",
            AddExtension = true,
            FileName = string.IsNullOrWhiteSpace(fileName) ? "theme" : fileName
        };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            _themeService.ExportCustomTheme(theme, dialog.FileName);
            _appCore.MessageService.Success("ThemeExportSuccess", true, theme.Name);
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is InvalidDataException)
        {
            _appCore.MessageService.Error("ThemeExportFailed", true, theme.Name);
            Runtime.DebugWrite("Unable to export theme: " + exception.Message);
        }
    }

    private void ShowThemeFile(Theme theme)
    {
        try
        {
            if (!File.Exists(theme.CustomThemePath))
                throw new FileNotFoundException();

            Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + theme.CustomThemePath + "\"") { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is Win32Exception)
        {
            _appCore.MessageService.Error("ThemeFolderOpenFailed", true);
            Runtime.DebugWrite("Unable to show theme file: " + exception.Message);
        }
    }

    public ThemeManagerViewModel(AppCore appCore, AppearanceSettingsModel model)
    {
        _appCore = appCore;
        Model = model ?? throw new ArgumentNullException(nameof(model));
        _themeService = appCore.Settings.ThemeService;

        _localThemes = new ListCollectionView((IList)_themeService.Themes) { Filter = MatchesFilter };
        _favoriteThemes = new ListCollectionView(_themeService.FavoriteThemes) { Filter = MatchesFilter };
        _authoredThemes = new ListCollectionView((IList)_themeService.Themes)
        {
            Filter = item => item is Theme theme && _themeService.IsAuthoredTheme(theme) && MatchesFilter(item)
        };

        _themeCollection = (INotifyCollectionChanged)_themeService.Themes;
        _themeCollection.CollectionChanged += OnThemesChanged;
        Model.ThemesImported += ShowImportedThemes;
        _appCore.ModalNavigationStore.CurrentViewModelChanged += OnModalChanged;
        Closed += ReleaseViews;
    }

    private void ShowImportedThemes()
    {
        ShowThemesTab(0);
    }

    /// <summary>
    /// Reveals newly created or imported themes without retaining filters that hide them.
    /// </summary>
    private void ShowThemesTab(int tab)
    {
        ResetFilters();
        SelectedTab = tab;
    }

    /// <summary>
    /// Removes filters that could hide a newly created or imported theme.
    /// </summary>
    private void ResetFilters()
    {
        if (SearchText == string.Empty && PaletteFilter == 0 && ColorFamilyFilter == 0)
            return;

        _searchText = string.Empty;
        _paletteFilter = 0;
        _colorFamilyFilter = 0;

        RefreshFilters();
        OnPropertyChanged(nameof(SearchText));
        OnPropertyChanged(nameof(PaletteFilter));
        OnPropertyChanged(nameof(ColorFamilyFilter));
    }

    /// <summary>
    /// Keeps the works tab available only while at least one locally authored theme exists.
    /// </summary>
    private void OnThemesChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        if (!HasAuthoredThemes && SelectedTab == AuthoredThemesTab)
            SelectedTab = 0;

        OnPropertyChanged(nameof(HasAuthoredThemes));
    }

    /// <summary>
    /// Releases the manager when navigation replaces it, but not while preview temporarily hides it.
    /// </summary>
    private void OnModalChanged()
    {
        var navigation = _appCore.ModalNavigationStore;
        if (!ReferenceEquals(navigation.CurrentViewModel, this) && !ReferenceEquals(navigation.SuspendedViewModel, this))
            ReleaseViews();
    }

    /// <summary>
    /// Releases the modal's private views from the application-wide collections on close.
    /// </summary>
    private void ReleaseViews()
    {
        Closed -= ReleaseViews;
        _appCore.ModalNavigationStore.CurrentViewModelChanged -= OnModalChanged;
        _themeCollection.CollectionChanged -= OnThemesChanged;
        Model.ThemesImported -= ShowImportedThemes;
        Editor = null;
        _localThemes.DetachFromSourceCollection();
        _favoriteThemes.DetachFromSourceCollection();
        _authoredThemes.DetachFromSourceCollection();
    }

    /// <summary>
    /// Keeps each tab filtered independently of the settings page's collection view.
    /// </summary>
    private void RefreshFilters()
    {
        _localThemes.Refresh();
        _favoriteThemes.Refresh();
        _authoredThemes.Refresh();
    }

    /// <summary>
    /// Filters by name, background brightness and the original palette's color families.
    /// </summary>
    private bool MatchesFilter(object item)
    {
        if (item is not Theme theme)
            return false;

        if (theme.Name.IndexOf(SearchText?.Trim() ?? string.Empty, StringComparison.OrdinalIgnoreCase) < 0)
            return false;

        if (PaletteFilter > 0)
        {
            var dark = ColorTools.CalculateLuminance(theme.PrimaryBrush.Color) < 140;
            if (dark != (PaletteFilter == 1))
                return false;
        }

        var family = (ThemeColorFamily)ColorFamilyFilter;
        return family == ThemeColorFamily.All ||
            ThemePaletteFilter.Classify(theme.PrimaryBrush.Color) == family ||
            ThemePaletteFilter.Classify(theme.SecondaryBrush.Color) == family ||
            ThemePaletteFilter.Classify(theme.DefaultActivityColor) == family;
    }
}
