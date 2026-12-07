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
    [TestCase("#25C68B", "#0C1B16")]
    [TestCase("#102040", "#FFFFFF")]
    [TestCase("#000000", "#FFFFFF")]
    [TestCase("#FFFFFF", "#000000")]
    [TestCase("#808080", "#202020")]
    public void DisabledButtonBlendsAccentWithThemeSurface(string accentHex, string surfaceHex)
    {
        var accent = (Color)ColorConverter.ConvertFromString(accentHex);
        var surface = (Color)ColorConverter.ConvertFromString(surfaceHex);
        var dictionary = new ResourceDictionary { ["PrimaryColor"] = surface };

        ThemeResources.ApplyAccent(dictionary, accent);

        var disabled = (Color)dictionary["DefaultButtonDisableBackgroundColor"];
        Assert.That(disabled.R, Is.EqualTo((byte)Math.Round(surface.R + (accent.R - surface.R) * 0.45)));
        Assert.That(disabled.G, Is.EqualTo((byte)Math.Round(surface.G + (accent.G - surface.G) * 0.45)));
        Assert.That(disabled.B, Is.EqualTo((byte)Math.Round(surface.B + (accent.B - surface.B) * 0.45)));
        Assert.That(((SolidColorBrush)dictionary["DefaultButtonDisableBackgroundColorBrush"]).Color, Is.EqualTo(disabled));
    }

    [TestCase("#25C68B")]
    [TestCase("#000000")]
    [TestCase("#FFFFFF")]
    [TestCase("#0000FF")]
    public void InteractionStatesKeepReadableForeground(string accentHex)
    {
        var accent = (Color)ColorConverter.ConvertFromString(accentHex);
        var dictionary = new ResourceDictionary { ["PrimaryColor"] = Colors.Black };
        ThemeResources.ApplyAccent(dictionary, accent);

        var foreground = (Color)dictionary["DefaultButtonForegroundColor"];
        foreach (string state in new[] { "Background", "HoverBackground", "PressedBackground" })
        {
            var background = (Color)dictionary["DefaultButton" + state + "Color"];
            double luminance = 0.2126 * LinearChannel(background.R) + 0.7152 * LinearChannel(background.G) + 0.0722 * LinearChannel(background.B);
            double ratio = foreground == Colors.White ? 1.05 / (luminance + 0.05) : (luminance + 0.05) / 0.05;
            Assert.That(ratio, Is.GreaterThanOrEqualTo(4.5), state);
        }
    }

    private static double LinearChannel(byte channel)
    {
        double value = channel / 255d;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }


    [TestCase("Auto", "#FFFFFFFF")]
    [TestCase("Light", "#FFFFFFFF")]
    [TestCase("Dark", "#FF000000")]
    [TestCase("#DDEEFF", "#FFDDEEFF")]
    public void AccentForegroundPreferenceSurvivesAccentChanges(string preference, string expected)
    {
        var store = new CustomThemeStore("unused");
        var theme = store.Create(new CustomThemeDefinition
        {
            Name = "Test foreground",
            AccentForeground = preference
        });

        ThemeResources.ApplyAccent(theme.ResourceDictionary, Color.FromRgb(22, 127, 252));

        Assert.That(theme.ResourceDictionary["BrandColorForegroundColor"].ToString(), Is.EqualTo(expected));
        Assert.That(theme.ResourceDictionary["DefaultButtonForegroundColor"].ToString(), Is.EqualTo(expected));
        Assert.That(CustomThemeStore.CreatePaletteDraft(theme).AccentForeground, Is.EqualTo(preference == "Auto" ? null : expected));
    }

    [TestCase("#80123456")]
    [TestCase("invalid")]
    public void RejectsInvalidAccentForeground(string preference)
    {
        Assert.Throws<System.IO.InvalidDataException>(() => new CustomThemeStore("unused").Create(
            new CustomThemeDefinition { Name = "Invalid foreground", AccentForeground = preference }));
    }

    [Test]
    public void ExplicitForegroundIsNotRecomputedWhenAccentChanges()
    {
        var theme = new CustomThemeStore("unused").Create(new CustomThemeDefinition
        {
            Name = "Explicit foreground",
            AccentForeground = "#FFFFFF"
        });

        ThemeResources.ApplyAccent(theme.ResourceDictionary, Colors.White);
        Assert.That(theme.ResourceDictionary["BrandColorForegroundColor"], Is.EqualTo(Colors.White));
        ThemeResources.ApplyAccent(theme.ResourceDictionary, Colors.Black);
        Assert.That(theme.ResourceDictionary["BrandColorForegroundColor"], Is.EqualTo(Colors.White));
    }

    [Test]
    public void MissingForegroundUsesAutomaticContrast()
    {
        var theme = new CustomThemeStore("unused").Create(new CustomThemeDefinition { Name = "Automatic foreground" });
        ThemeResources.ApplyAccent(theme.ResourceDictionary, Colors.White);
        Assert.That(theme.ResourceDictionary["BrandColorForegroundColor"], Is.EqualTo(Colors.Black));
        ThemeResources.ApplyAccent(theme.ResourceDictionary, Colors.Black);
        Assert.That(theme.ResourceDictionary["BrandColorForegroundColor"], Is.EqualTo(Colors.White));
        Assert.That(theme.CustomDefinition.AccentForeground, Is.Null);
    }

    [TestCase("#167FFC", true)]
    [TestCase("#25C68B", false)]
    [TestCase("#9333EA", true)]
    [TestCase("#DC2626", true)]
    [TestCase("#FACC15", false)]
    [TestCase("#F5D0FE", false)]
    [TestCase("#202020", true)]
    [TestCase("#F5F5F5", false)]
    [TestCase("#808080", true)]
    [TestCase("#FF0000", true)]
    public void AutomaticAccentPrefersPerceptuallyBalancedForeground(string accentHex, bool light)
    {
        var accent = (Color)ColorConverter.ConvertFromString(accentHex);
        var dictionary = new ResourceDictionary { ["PrimaryColor"] = Colors.Black };
        ThemeResources.ApplyAccent(dictionary, accent);

        var foreground = (Color)dictionary["DefaultButtonForegroundColor"];
        Assert.That(foreground, Is.EqualTo(light ? Colors.White : Colors.Black));
        Assert.That(dictionary["BrandColorForegroundColor"], Is.EqualTo(foreground));

        foreach (string state in new[] { "Background", "HoverBackground", "PressedBackground" })
        {
            var background = (Color)dictionary["DefaultButton" + state + "Color"];
            double luminance = 0.2126 * LinearChannel(background.R) + 0.7152 * LinearChannel(background.G) + 0.0722 * LinearChannel(background.B);
            double ratio = light ? 1.05 / (luminance + 0.05) : (luminance + 0.05) / 0.05;
            Assert.That(ratio, Is.GreaterThanOrEqualTo(3), state);
        }
    }
}
