using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Lexplosion.UI.WPF.Commands;
using Lexplosion.UI.WPF.Core.Objects;
using Lexplosion.UI.WPF.Core.Resources.Theme;
using NUnit.Framework;

namespace Lexplosion.Tests;

[TestFixture]
[Apartment(ApartmentState.STA)]
public sealed class ThemeResourceTests
{
    [Test]
    public void ThemePreviewResolvesStyleAfterIndependentDictionaryLoad()
    {
        var selector = new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Lexplosion;component/Resources/Styles/ThemeSelector.xaml")
        };
        var radioStyles = new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Lexplosion;component/Resources/Styles/RadioButton.xaml")
        };
        var host = new Border();
        host.Resources.MergedDictionaries.Add(radioStyles);
        host.Resources.MergedDictionaries.Add(selector);

        var template = (DataTemplate)selector["ThemePreviewTemplate"];
        var preview = (Viewbox)template.LoadContent();
        host.Child = preview;
        var button = (Button)((Grid)preview.Child).Children[0];

        Assert.That(button.Style, Is.SameAs(radioStyles["ThemePreviewButton"]));
    }

    [Test]
    public void ThemePreviewBindsIndependentSelectionAndFavoriteCommands()
    {
        var selector = new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/Lexplosion;component/Resources/Styles/ThemeSelector.xaml")
        };
        var template = (DataTemplate)selector["ThemePreviewTemplate"];
        var theme = new Theme("Test", "DarkColorTheme.xaml");
        Theme selected = null;
        Theme favorite = null;
        var selectCommand = new RelayCommand(value => selected = (Theme)value);
        var favoriteCommand = new RelayCommand(value => favorite = (Theme)value);
        var items = new ItemsControl
        {
            DataContext = new { Model = new { SelectThemeCommand = selectCommand } },
            Tag = favoriteCommand,
            ItemTemplate = template,
            ItemsSource = new[] { theme },
            Template = new ControlTemplate(typeof(ItemsControl))
            {
                VisualTree = new FrameworkElementFactory(typeof(ItemsPresenter))
            },
            ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(StackPanel)))
        };

        // Exercise the real item template in a generated container without requiring the launcher application resources.
        items.Resources["ThemePreviewButton"] = new Style(typeof(Button));
        items.Resources["ThemeFavoriteButton"] = new Style(typeof(Button));
        items.ApplyTemplate();
        items.Measure(new Size(240, 200));
        items.Arrange(new Rect(0, 0, 240, 200));
        items.UpdateLayout();

        var presenter = (ContentPresenter)items.ItemContainerGenerator.ContainerFromItem(theme);
        Assert.That(presenter, Is.Not.Null, "The item container must be generated.");
        presenter.ApplyTemplate();
        var select = (Button)template.FindName("ThemeSelectionButton", presenter);
        var star = (Button)template.FindName("ThemeFavoriteButton", presenter);

        Assert.That(select, Is.Not.Null, "Selection button is missing from the item template.");
        Assert.That(star, Is.Not.Null, "Favorite button is missing from the item template.");
        Assert.That(star.HorizontalAlignment, Is.EqualTo(HorizontalAlignment.Left));
        Assert.That(VisualTreeHelper.GetParent(star), Is.SameAs(VisualTreeHelper.GetParent(select)));
        Assert.That(select.Command, Is.SameAs(selectCommand));
        Assert.That(star.Command, Is.SameAs(favoriteCommand));
        Assert.That(select.CommandParameter, Is.SameAs(theme));
        Assert.That(star.CommandParameter, Is.SameAs(theme));

        star.Command.Execute(star.CommandParameter);
        Assert.That(favorite, Is.SameAs(theme));
        Assert.That(selected, Is.Null);

        select.Command.Execute(select.CommandParameter);
        Assert.That(selected, Is.SameAs(theme));
        Assert.That(theme.IsSelected, Is.False);
    }

    [TestCase("DarkColorTheme.xaml")]
    [TestCase("LightColorTheme.xaml")]
    [TestCase("BrownColorTheme.xaml")]
    public void SharedComponentBrushesFollowThemeColors(string themeFile)
    {
        var theme = new Theme("Test", themeFile).ResourceDictionary;
        var border = new Border();
        border.Resources.MergedDictionaries.Add(theme);
        border.SetResourceReference(Border.BackgroundProperty, "InstancesFilterSolidColorBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "InstancesFilterBorderSolidColorBrush");

        Assert.That(((SolidColorBrush)border.Background).Color, Is.EqualTo((Color)theme["PrimaryColor"]));
        Assert.That(((SolidColorBrush)border.BorderBrush).Color, Is.EqualTo((Color)theme["SeparateColor"]));

        theme["PrimaryColor"] = Colors.Purple;
        ThemeResources.ApplyPalette(theme);

        Assert.That(((SolidColorBrush)border.Background).Color, Is.EqualTo(Colors.Purple));
    }

    [TestCase("DarkColorTheme.xaml")]
    [TestCase("LightColorTheme.xaml")]
    [TestCase("BrownColorTheme.xaml")]
    public void AccentUpdatesDependentBrushes(string themeFile)
    {
        var theme = new Theme("Test", themeFile).ResourceDictionary;
        var accent = Color.FromArgb(128, 35, 100, 200);

        ThemeResources.ApplyAccent(theme, accent);

        Assert.That(((SolidColorBrush)theme["ActivitySolidColorBrush"]).Color, Is.EqualTo(accent));
        Assert.That(((SolidColorBrush)theme["TextBoxCaretSolidColorBrush"]).Color, Is.EqualTo(accent));
        Assert.That(((SolidColorBrush)theme["TextBoxSelectionSolidColorBrush"]).Color, Is.EqualTo(accent));
        Assert.That(((SolidColorBrush)theme["InGameSolidColorBrush"]).Color, Is.EqualTo(accent));
        Assert.That(((SolidColorBrush)theme["KeyboardNavigationSolidColorBrush"]).Opacity, Is.EqualTo(0.4));
    }
}
