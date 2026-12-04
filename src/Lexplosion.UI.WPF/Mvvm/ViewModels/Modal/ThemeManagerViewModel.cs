using System;
using System.Collections;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Data;
using System.Windows.Input;
using Lexplosion.UI.WPF.Commands;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Modal;
using Lexplosion.UI.WPF.Core.Objects;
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

    public AppearanceSettingsModel Model { get; }
    public ICollectionView Themes => SelectedTab == 1 ? _favoriteThemes : _localThemes;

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

    private RelayCommand _toggleFavoriteCommand;
    public ICommand ToggleFavoriteCommand => RelayCommand.GetCommand<Theme>(ref _toggleFavoriteCommand, _themeService.ToggleFavoriteTheme, value => value is Theme theme && theme.CustomDefinition != null);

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
        Closed += ReleaseViews;
    }

    /// <summary>
    /// Releases the modal's private views from the application-wide collections on close.
    /// </summary>
    private void ReleaseViews()
    {
        Closed -= ReleaseViews;
        _localThemes.DetachFromSourceCollection();
        _favoriteThemes.DetachFromSourceCollection();
    }

    /// <summary>
    /// Keeps both tabs filtered independently of the settings page's collection view.
    /// </summary>
    private void RefreshFilters()
    {
        _localThemes.Refresh();
        _favoriteThemes.Refresh();
    }

    /// <summary>
    /// Filters a theme collection by name and background brightness.
    /// </summary>
    private bool MatchesFilter(object item)
    {
        if (item is not Theme theme)
            return false;

        if (theme.Name.IndexOf(SearchText?.Trim() ?? string.Empty, StringComparison.OrdinalIgnoreCase) < 0)
            return false;

        if (PaletteFilter <= 0)
            return true;

        var dark = ColorTools.CalculateLuminance(theme.PrimaryBrush.Color) < 140;
        return PaletteFilter == 1 ? dark : !dark;
    }
}
