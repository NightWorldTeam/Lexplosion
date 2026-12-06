using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using Lexplosion.UI.WPF.Core;

namespace Lexplosion.UI.WPF.TrayMenu;

/// <summary>
/// Collapses a tray submenu without leaving the parent menu's input mode.
/// </summary>
public sealed class TraySubmenuItem : MenuItem
{
    public static readonly DependencyProperty PopupHeaderProperty = DependencyProperty.Register(
        nameof(PopupHeader), typeof(object), typeof(TraySubmenuItem));

    public object PopupHeader
    {
        get => GetValue(PopupHeaderProperty);
        set => SetValue(PopupHeaderProperty, value);
    }

    public static readonly DependencyProperty PopupMinHeightProperty = DependencyProperty.Register(
        nameof(PopupMinHeight), typeof(double), typeof(TraySubmenuItem), new PropertyMetadata(0d));

    public double PopupMinHeight
    {
        get => (double)GetValue(PopupMinHeightProperty);
        set => SetValue(PopupMinHeightProperty, value);
    }

    public static readonly DependencyProperty PopupMinWidthProperty = DependencyProperty.Register(
        nameof(PopupMinWidth), typeof(double), typeof(TraySubmenuItem), new PropertyMetadata(270d));

    public double PopupMinWidth
    {
        get => (double)GetValue(PopupMinWidthProperty);
        set => SetValue(PopupMinWidthProperty, value);
    }

    public static readonly DependencyProperty HeaderCornerRadiusProperty = DependencyProperty.Register(
        nameof(HeaderCornerRadius), typeof(CornerRadius), typeof(TraySubmenuItem), new PropertyMetadata(new CornerRadius(6)));

    public CornerRadius HeaderCornerRadius
    {
        get => (CornerRadius)GetValue(HeaderCornerRadiusProperty);
        set => SetValue(HeaderCornerRadiusProperty, value);
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        // Configure the popup before MenuItem propagates IsSubmenuOpen to its template.
        if (e.Property == IsSubmenuOpenProperty && (bool)e.NewValue &&
            GetTemplateChild("PART_Popup") is Popup popup)
        {
            popup.PopupAnimation = AnimationPreferences.Enabled ? PopupAnimation.Fade : PopupAnimation.None;
        }

        base.OnPropertyChanged(e);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        // The default top-level header click exits menu mode when already expanded.
        // Only collapse this submenu; clicks inside its popup retain native behavior.
        if (!e.Handled && IsSubmenuOpen && new Rect(RenderSize).Contains(e.GetPosition(this)))
        {
            SetCurrentValue(IsSubmenuOpenProperty, false);
            e.Handled = true;
            return;
        }

        base.OnMouseLeftButtonDown(e);
    }
}
