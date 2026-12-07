using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Lexplosion.UI.WPF.Core;
using System.Windows.Shapes;
using Lexplosion.UI.WPF.Core.Resources.Skin;
using Lexplosion.UI.WPF.Mvvm.ViewModels.Modal;

namespace Lexplosion.UI.WPF.Mvvm.Views.Modal;

public partial class SkinManagerView : UserControl
{
    private SkinManagerViewModel? _observedViewModel;
    private bool _changesVisible;

    public SkinManagerView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_observedViewModel != null)
            _observedViewModel.PropertyChanged -= OnViewModelPropertyChanged;

        _observedViewModel = DataContext as SkinManagerViewModel;
        if (_observedViewModel != null)
            _observedViewModel.PropertyChanged += OnViewModelPropertyChanged;

        UpdateChangesVisibility(_observedViewModel?.HasPendingChanges == true, false);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_observedViewModel != null)
            _observedViewModel.PropertyChanged -= OnViewModelPropertyChanged;

        _observedViewModel = null;
        UpdateChangesVisibility(false, false);
        TabRevealOverlay.BeginAnimation(OpacityProperty, null);
        TabRevealOverlay.Opacity = 0;
    }

    private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SkinManagerViewModel.HasPendingChanges))
            UpdateChangesVisibility(_observedViewModel?.HasPendingChanges == true, AnimationPreferences.Enabled);

        if (e.PropertyName == nameof(SkinManagerViewModel.SelectedTab))
            RevealTab();
    }

    /// <summary>
    /// Animates only a flat overlay. The preview and virtualized list are not
    /// captured or duplicated, and a later switch replaces the existing clock.
    /// </summary>
    private void RevealTab()
    {
        TabRevealOverlay.BeginAnimation(OpacityProperty, null);
        TabRevealOverlay.Opacity = 0;
        if (!IsLoaded || !IsVisible || !AnimationPreferences.Enabled)
            return;

        var fade = new DoubleAnimation(0.85, 0, TimeSpan.FromMilliseconds(240))
        {
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };
        TabRevealOverlay.BeginAnimation(OpacityProperty, fade, HandoffBehavior.SnapshotAndReplace);
    }

    /// <summary>
    /// Slides the confirmation panel independently of the preview and respects
    /// the launcher's global animation preference.
    /// </summary>
    private void UpdateChangesVisibility(bool visible, bool animate)
    {
        if (animate && _changesVisible == visible)
            return;

        _changesVisible = visible;
        var transform = (TranslateTransform)ChangesAlertBorder.RenderTransform;
        double offset = visible ? 0 : 60;
        double opacity = visible ? 1 : 0;
        double currentOffset = transform.Y;
        double currentOpacity = ChangesAlertBorder.Opacity;

        transform.BeginAnimation(TranslateTransform.YProperty, null);
        ChangesAlertBorder.BeginAnimation(OpacityProperty, null);
        transform.Y = offset;
        ChangesAlertBorder.Opacity = opacity;
        ChangesAlertBorder.IsHitTestVisible = visible;

        if (!animate)
            return;

        var duration = TimeSpan.FromMilliseconds(visible ? 200 : 120);
        transform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(currentOffset, offset, duration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        });
        ChangesAlertBorder.BeginAnimation(OpacityProperty, new DoubleAnimation(currentOpacity, opacity, duration)
        {
            FillBehavior = FillBehavior.Stop
        });
    }

    private void ResetPreview(object sender, RoutedEventArgs e)
    {
        StaticMotion.IsChecked = true;
        Preview.ResetView();
    }

    private void OnMotionChanged(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton selector && int.TryParse(selector.Tag as string, out int motion))
            Preview?.SetMotion(motion);
    }

    private void OnLayerChanged(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox toggle)
            Preview?.SetOuterLayerVisible(toggle.IsChecked == true);
    }

    /// <summary>
    /// Builds the menu for the current recycled container without compiled XAML
    /// event connections inside the style's property setter.
    /// </summary>
    private void OnSkinContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not ListBoxItem container || container.DataContext is not LocalSkin skin)
        {
            e.Handled = true;
            return;
        }

        if (DataContext is SkinManagerViewModel model && !model.IsLocalTab)
        {
            e.Handled = true;
            return;
        }

        var menu = container.ContextMenu;
        menu.Items.Clear();
        menu.Items.Add(CreateSkinMenuItem("SkinRename", "PDEditNote", skin, skin.CanModify, OnRenameSkin));
        menu.Items.Add(CreateSkinMenuItem("SkinExport", "PDExport", skin, true, OnExportSkin));
        menu.Items.Add(new Separator { Style = (Style)FindResource("SkinContextSeparator") });
        menu.Items.Add(CreateSkinMenuItem("SkinDelete", "PDDelete", skin, skin.CanModify, OnDeleteSkin));
    }

    private MenuItem CreateSkinMenuItem(string resourceKey, string iconKey, LocalSkin skin, bool enabled, RoutedEventHandler handler)
    {
        var item = new MenuItem { DataContext = skin, IsEnabled = enabled, Style = (Style)FindResource("SkinContextMenuItem") };
        var icon = new Path { Data = Geometry.Parse((string)FindResource(iconKey)), Stretch = Stretch.Uniform, Width = 16, Height = 16 };
        icon.SetBinding(Shape.FillProperty, new Binding(nameof(MenuItem.Foreground)) { Source = item });
        item.Icon = icon;
        item.SetResourceReference(HeaderedItemsControl.HeaderProperty, resourceKey);
        item.Click += handler;
        return item;
    }

    private void OnRenameSkin(object sender, RoutedEventArgs e)
    {
        if (DataContext is not SkinManagerViewModel model || sender is not MenuItem item || item.DataContext is not LocalSkin skin || !skin.CanModify)
            return;

        var input = new TextBox { Text = skin.Name, Margin = new Thickness(12), MinWidth = 240 };
        var accept = new Button { Content = TryFindResource("SkinRename"), IsDefault = true, Margin = new Thickness(12, 0, 12, 12), MinHeight = 30 };
        var panel = new StackPanel();
        panel.Children.Add(input);
        panel.Children.Add(accept);
        var dialog = new Window
        {
            Title = TryFindResource("SkinRename") as string,
            Owner = Window.GetWindow(this),
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Content = panel
        };
        dialog.SetResourceReference(Window.BackgroundProperty, "PrimarySolidColorBrush");
        dialog.SetResourceReference(Window.ForegroundProperty, "PrimaryForegroundSolidColorBrush");
        accept.Click += (s, args) => dialog.DialogResult = true;
        dialog.Loaded += (s, args) =>
        {
            input.Focus();
            input.SelectAll();
        };

        if (dialog.ShowDialog() == true)
            model.RenameSkin(skin, input.Text);
    }

    private void OnDeleteSkin(object sender, RoutedEventArgs e)
    {
        if (DataContext is not SkinManagerViewModel model || sender is not MenuItem item || item.DataContext is not LocalSkin skin || !skin.CanModify)
            return;

        string message = string.Format((string)FindResource("SkinDeleteConfirm"), skin.Name);
        if (MessageBox.Show(Window.GetWindow(this), message, (string)FindResource("SkinDelete"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
            model.DeleteSkin(skin);
    }

    private void OnExportSkin(object sender, RoutedEventArgs e)
    {
        if (DataContext is SkinManagerViewModel model && sender is MenuItem item && item.DataContext is LocalSkin skin)
            model.ExportSkin(skin);
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (DataContext is SkinManagerViewModel model && e.Data.GetData(DataFormats.FileDrop) is string[] paths)
            model.Import(paths);

        e.Handled = true;
    }
}
