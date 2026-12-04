using System;
using System.IO;
using System.Linq;
using System.Windows;

namespace Lexplosion.UI.WPF.Extensions;

/// <summary>
/// Shares file filtering and the theme import overlay between settings and the manager.
/// </summary>
internal static class ThemeDragDrop
{
    public static void Attach(UIElement target, UIElement overlay, Action<string[]> import)
    {
        target.PreviewDragOver += (sender, e) =>
        {
            var canImport = (e.AllowedEffects & DragDropEffects.Copy) != 0 && GetFiles(e).Length > 0;
            overlay.Visibility = canImport ? Visibility.Visible : Visibility.Collapsed;
            e.Effects = canImport ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };

        overlay.DragLeave += (sender, e) => overlay.Visibility = Visibility.Collapsed;
        target.PreviewDrop += (sender, e) =>
        {
            overlay.Visibility = Visibility.Collapsed;
            var files = GetFiles(e);
            if ((e.AllowedEffects & DragDropEffects.Copy) != 0 && files.Length > 0)
                import(files);

            e.Handled = true;
        };
    }

    private static string[] GetFiles(DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files)
            return Array.Empty<string>();

        return files.Where(path => string.Equals(Path.GetExtension(path), ".lexTheme", StringComparison.OrdinalIgnoreCase)).ToArray();
    }
}
