using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Lexplosion.UI.WPF.Mvvm.ViewModels.Modal;

namespace Lexplosion.UI.WPF.Mvvm.Views.Modal;

public partial class ThemeEditorView : UserControl
{
    private ThemeEditorViewModel _model;
    private bool _showPreview;

    public ThemeEditorView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        DataContextChanged += OnDataContextChanged;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        AttachModel();
        UpdateLayoutMode();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        DetachModel();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsLoaded)
            AttachModel();
    }

    private void AttachModel()
    {
        DetachModel();
        _model = DataContext as ThemeEditorViewModel;
        if (_model == null)
            return;

        _model.PropertyChanged += OnModelChanged;
        RefreshPreview();
    }

    private void DetachModel()
    {
        if (_model != null)
            _model.PropertyChanged -= OnModelChanged;

        _model = null;
        PreviewSurface.Resources.MergedDictionaries.Clear();
    }

    private void OnModelChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ThemeEditorViewModel.PreviewTheme))
            RefreshPreview();
    }

    private void RefreshPreview()
    {
        var dictionaries = PreviewSurface.Resources.MergedDictionaries;
        var preview = _model?.PreviewTheme?.ResourceDictionary;
        if (preview == null)
        {
            dictionaries.Clear();
            return;
        }

        if (dictionaries.Count == 0)
        {
            dictionaries.Add(preview);
        }
        else if (!ReferenceEquals(dictionaries[0], preview))
        {
            dictionaries[0] = preview;
        }
    }

    private void OnEditorSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged)
            UpdateLayoutMode();
    }

    private void TogglePreview(object sender, RoutedEventArgs e)
    {
        _showPreview = !_showPreview;
        UpdateLayoutMode();
    }

    /// <summary>
    /// Uses the unscaled content width, so window zoom and small displays share the same breakpoint.
    /// </summary>
    private void UpdateLayoutMode()
    {
        if (EditorBody == null || PreviewPanel == null || ColorsPanel == null || TogglePreviewButton == null)
            return;

        bool wide = EditorBody.ActualWidth >= 820;
        TogglePreviewButton.Visibility = wide ? Visibility.Collapsed : Visibility.Visible;
        TogglePreviewButton.SetResourceReference(ContentControl.ContentProperty, _showPreview ? "ThemeColors" : "ThemePreview");

        ColorsColumn.Width = wide ? new GridLength(400) : new GridLength(_showPreview ? 0 : 1, GridUnitType.Star);
        PreviewColumn.Width = wide ? new GridLength(1, GridUnitType.Star) : new GridLength(_showPreview ? 1 : 0, GridUnitType.Star);
        ColorsPanel.Visibility = wide || !_showPreview ? Visibility.Visible : Visibility.Collapsed;
        PreviewPanel.Visibility = wide || _showPreview ? Visibility.Visible : Visibility.Collapsed;
        PreviewPanel.Margin = wide ? new Thickness(16, 0, 0, 0) : new Thickness(0);
    }
}
