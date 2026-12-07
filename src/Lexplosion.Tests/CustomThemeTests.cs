using System;
using System.IO;
using System.Threading;
using System.Windows.Media;
using System.Windows.Data;
using System.Linq;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Mvvm.ViewModels.Modal;
using Lexplosion.UI.WPF.Core.Resources.Theme;
using Lexplosion.Logic;
using NUnit.Framework;

namespace Lexplosion.Tests;

[TestFixture]
[Apartment(ApartmentState.STA)]
public sealed class CustomThemeTests
{
    [Test]
    public void GroupedPaletteCanBeReplacedAndEnumerated()
    {
        var colors = new BulkObservableCollection<ThemeColorEntry>();
        var view = CollectionViewSource.GetDefaultView(colors);
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ThemeColorEntry.Group)));

        var first = new ThemeColorEntry("Primary", "Primary", "Surfaces", Colors.Black, Colors.Black);
        var second = new ThemeColorEntry("Activity", "Activity", "Surfaces", Colors.Blue, Colors.Blue);
        var replacement = new ThemeColorEntry("PrimaryForeground", "Text", "Text", Colors.White, Colors.White);

        // A bound consumer may inspect the grouped view during notification.
        int notifications = 0;
        view.CollectionChanged += (sender, args) =>
        {
            _ = view.Cast<ThemeColorEntry>().ToArray();
            notifications++;
        };

        colors.ReplaceAll(new[] { first, second });
        Assert.That(view.Cast<ThemeColorEntry>(), Is.EqualTo(new[] { first, second }));
        Assert.That(view.Groups.Count, Is.EqualTo(1));

        colors.ReplaceAll(new[] { replacement });
        Assert.That(view.Cast<ThemeColorEntry>(), Is.EqualTo(new[] { replacement }));
        Assert.That(view.Groups.Count, Is.EqualTo(1));
        Assert.That(notifications, Is.EqualTo(2));
    }

    [Test]
    public void SavedThemeInheritsMissingResourcesAndPreservesAccent()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var store = new CustomThemeStore(directory);

        try
        {
            var definition = new CustomThemeDefinition { Name = "Midnight" };
            definition.Colors["Primary"] = "#123456";
            definition.Colors["Activity"] = "#8089ABCD";
            var theme = store.Save(definition);
            var loaded = store.Load(Directory.GetFiles(directory, "*.lexTheme")[0]);

            Assert.That(loaded.Name, Is.EqualTo("Midnight"));
            Assert.That(loaded.PrimaryBrush.Color, Is.EqualTo(Color.FromRgb(0x12, 0x34, 0x56)));
            Assert.That(loaded.ActivityBrush.Color, Is.EqualTo(Color.FromArgb(0x80, 0x89, 0xAB, 0xCD)));
            Assert.That(loaded.ResourceDictionary["PageSolidColorBrush"], Is.Not.Null);
            Assert.That(loaded.SecondaryBrush.Color, Is.EqualTo(theme.SecondaryBrush.Color));
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, true);
        }
    }

    [Test]
    public void PaletteDraftCopiesCustomBaseWithoutDependingOnItsFileOrRuntimeAccent()
    {
        var store = new CustomThemeStore(Path.GetTempPath());
        var definition = new CustomThemeDefinition { Name = "Local base", BaseTheme = "Light Punch" };
        definition.Colors["Primary"] = "#123456";
        definition.Colors["Activity"] = "#C5A574";
        var source = store.Create(definition);
        ThemeResources.ApplyAccent(source.ResourceDictionary, Colors.Red);

        var draft = CustomThemeStore.CreatePaletteDraft(source);
        draft.Name = "Derived";
        var derived = store.Create(draft);
        draft.Colors["Primary"] = "#654321";

        Assert.That(derived.CustomDefinition.BaseTheme, Is.EqualTo("Light Punch"));
        Assert.That(derived.PrimaryBrush.Color, Is.EqualTo(Color.FromRgb(0x12, 0x34, 0x56)));
        Assert.That(derived.DefaultActivityColor, Is.EqualTo(Color.FromRgb(0xC5, 0xA5, 0x74)));
        Assert.That(source.CustomDefinition.Colors["Primary"], Is.EqualTo("#123456"));
    }

    [Test]
    public void SavedDefinitionIsIndependentOfTheInputDraft()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var store = new CustomThemeStore(directory);

        try
        {
            var draft = new CustomThemeDefinition { Name = "Original" };
            draft.Colors["Primary"] = "#123456";
            var theme = store.Save(draft);
            var path = Directory.GetFiles(directory, "*.lexTheme")[0];

            draft.Name = "Changed";
            draft.Colors["Primary"] = "#654321";

            Assert.That(theme.CustomDefinition.Name, Is.EqualTo("Original"));
            Assert.That(theme.CustomDefinition.Colors["Primary"], Is.EqualTo("#123456"));
            Assert.That(store.Load(path, theme), Is.SameAs(theme));

            var exported = Path.Combine(directory, "export.lexTheme");
            store.Export(theme, exported);
            Assert.That(store.Load(exported).PrimaryBrush.Color, Is.EqualTo(theme.PrimaryBrush.Color));
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, true);
        }
    }

    [Test]
    public void ReloadDoesNotReuseThemeFromAnotherFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var store = new CustomThemeStore(directory);

        try
        {
            var original = store.Save(new CustomThemeDefinition { Name = "Original" });
            var path = Directory.GetFiles(directory, "*.lexTheme")[0];
            var copy = Path.Combine(directory, "copy.lexTheme");
            File.Copy(path, copy);

            var loaded = store.Load(copy, original);

            Assert.That(loaded, Is.Not.SameAs(original));
            store.Delete(loaded);
            Assert.That(File.Exists(path), Is.True);
            Assert.That(File.Exists(copy), Is.False);
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, true);
        }
    }

    [Test]
    public void EditingThemeKeepsItsFileAndDoesNotMutateTheOriginal()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var store = new CustomThemeStore(directory);

        try
        {
            var original = store.Save(new CustomThemeDefinition { Name = "Original" });
            var path = Directory.GetFiles(directory, "*.lexTheme")[0];
            var definition = new CustomThemeDefinition { Name = "Edited", BaseTheme = "Light Punch" };
            definition.Colors["Activity"] = "#80776655";

            var edited = store.Update(original, definition);

            Assert.That(Directory.GetFiles(directory), Is.EqualTo(new[] { path }));
            Assert.That(original.Name, Is.EqualTo("Original"));
            Assert.That(edited.Name, Is.EqualTo("Edited"));
            Assert.That(store.Load(path).DefaultActivityColor, Is.EqualTo(Color.FromArgb(128, 119, 102, 85)));
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, true);
        }
    }

    [Test]
    public void EditingThemeDoesNotOverwriteExternalChanges()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var store = new CustomThemeStore(directory);

        try
        {
            var original = store.Save(new CustomThemeDefinition { Name = "Original" });
            var path = Directory.GetFiles(directory, "*.lexTheme")[0];
            store.Update(original, new CustomThemeDefinition { Name = "External edit" });

            Assert.Throws<InvalidDataException>(() => store.Update(original, new CustomThemeDefinition { Name = "Stale draft" }));
            Assert.That(store.Load(path).Name, Is.EqualTo("External edit"));
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, true);
        }
    }

    [Test]
    public void WatcherDetectsNewThemeFiles()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var store = new CustomThemeStore(directory);

        try
        {
            using var watcher = store.Watch();
            using var changed = new ManualResetEventSlim();
            watcher.Created += (sender, args) => changed.Set();
            watcher.Renamed += (sender, args) => changed.Set();
            watcher.EnableRaisingEvents = true;

            store.Save(new CustomThemeDefinition { Name = "New theme" });

            Assert.That(changed.Wait(TimeSpan.FromSeconds(5)), Is.True);
            var files = Directory.GetFiles(directory, "*.lexTheme");
            Assert.That(files.Length, Is.EqualTo(1));
            Assert.That(store.Load(files[0]).Name, Is.EqualTo("New theme"));
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, true);
        }
    }

    [TestCase("Primary", "not a color")]
    [TestCase("Unknown", "#123456")]
    public void InvalidPaletteIsRejected(string key, string value)
    {
        var store = new CustomThemeStore(Path.GetTempPath());
        var definition = new CustomThemeDefinition { Name = "Test" };
        definition.Colors[key] = value;

        Assert.Throws<InvalidDataException>(() => store.Create(definition));
    }

    [TestCase("Version = 1\nName = \"Old # Money\" # comment\nBaseTheme = 'Open Space'\n[Colors] # palette\nPrimary = '#201810'\nActivity = \"#C5A574\"")]
    [TestCase("{\"Version\":1,\"Name\":\"Old # Money\",\"BaseTheme\":\"Open Space\",\"Colors\":{\"Primary\":\"#201810\",\"Activity\":\"#C5A574\"}}")]
    public void LoadsTomlAndLegacyJson(string content)
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, content);
            var theme = new CustomThemeStore(Path.GetTempPath()).Load(path);

            Assert.That(theme.Name, Is.EqualTo("Old # Money"));
            Assert.That(theme.PrimaryBrush.Color, Is.EqualTo(Color.FromRgb(0x20, 0x18, 0x10)));
            Assert.That(theme.ActivityBrush.Color, Is.EqualTo(Color.FromRgb(0xC5, 0xA5, 0x74)));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestCase("Name = 'Test'\nName = 'Duplicate'")]
    [TestCase("Name = 'Test'\n[Colors]\nPrimary = '#123456'\nPrimary = '#654321'")]
    [TestCase("Name = 'Test'\n[Colors]\n[Colors]")]
    [TestCase("Name = 'Test'\n[Unknown]")]
    [TestCase("Name = 'Test'\nVersion = 2")]
    [TestCase("Name = 'Test'\n[Colors]\nPrimary = '#123456' garbage")]
    [TestCase("Name = 'Test'\n[Colors]\nUnknown = '#123456'")]
    [TestCase("Name = 'Test'\n[Colors]\nPrimary = 123456")]
    [TestCase("Name = \"Bad\\q\"")]
    public void RejectsInvalidToml(string content)
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, content);

            Assert.Throws<InvalidDataException>(() => new CustomThemeStore(Path.GetTempPath()).Load(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void SavesTomlWithEscapedName()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var store = new CustomThemeStore(directory);
        try
        {
            var definition = new CustomThemeDefinition { Name = "Old \"Money\" # \\" };
            store.Save(definition);
            var path = Directory.GetFiles(directory, "*.lexTheme")[0];

            Assert.That(File.ReadAllText(path), Does.Contain("[Colors]"));
            Assert.That(store.Load(path).Name, Is.EqualTo(definition.Name));
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, true);
        }
    }

    [Test]
    public void ReloadReusesUnchangedThemeAndReplacesChangedPalette()
    {
        var path = Path.GetTempFileName();
        var store = new CustomThemeStore(Path.GetTempPath());
        try
        {
            File.WriteAllText(path, "Name = 'Test'\n[Colors]\nPrimary = '#123456'");
            var original = store.Load(path);

            File.WriteAllText(path, "# Comment\nName = 'Test'\n[Colors]\nPrimary = '#123456'");
            Assert.That(store.Load(path, original), Is.SameAs(original));

            File.WriteAllText(path, "Name = 'Test'\n[Colors]\nPrimary = '#654321'");
            var changed = store.Load(path, original);

            Assert.That(changed, Is.Not.SameAs(original));
            Assert.That(changed.PrimaryBrush.Color, Is.EqualTo(Color.FromRgb(0x65, 0x43, 0x21)));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void DeleteRemovesOnlyTheRequestedInstalledTheme()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var store = new CustomThemeStore(directory);

        try
        {
            var removed = store.Save(new CustomThemeDefinition { Name = "Remove me" });
            store.Save(new CustomThemeDefinition { Name = "Keep me" });

            store.Delete(removed);

            var files = Directory.GetFiles(directory, "*.lexTheme");
            Assert.That(files.Length, Is.EqualTo(1));
            Assert.That(store.Load(files[0]).Name, Is.EqualTo("Keep me"));
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, true);
        }
    }

    [Test]
    public void DeleteRejectsThemesOutsideTheManagedDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var external = Path.Combine(directory, "external");
        var externalStore = new CustomThemeStore(external);

        try
        {
            var theme = externalStore.Save(new CustomThemeDefinition { Name = "External" });

            Assert.Throws<InvalidDataException>(() => new CustomThemeStore(directory).Delete(theme));
            Assert.That(Directory.GetFiles(external, "*.lexTheme").Length, Is.EqualTo(1));
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, true);
        }
    }

    [Test]
    public void DeleteRejectsBuiltInThemes()
    {
        var theme = new Lexplosion.UI.WPF.Core.Objects.Theme("Open Space", "DarkColorTheme.xaml");

        Assert.Throws<InvalidDataException>(() => new CustomThemeStore(Path.GetTempPath()).Delete(theme));
    }

    [Test]
    public void WatcherDetectsDeletedThemeFiles()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var store = new CustomThemeStore(directory);
        try
        {
            store.Save(new CustomThemeDefinition { Name = "Test" });
            using var watcher = store.Watch();
            using var deleted = new ManualResetEventSlim();
            watcher.Deleted += (sender, args) => deleted.Set();
            watcher.EnableRaisingEvents = true;

            File.Delete(Directory.GetFiles(directory, "*.lexTheme")[0]);

            Assert.That(deleted.Wait(TimeSpan.FromSeconds(5)), Is.True);
            Assert.That(store.EnumerateFiles(), Is.Empty);
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, true);
        }
    }

    [Test]
    public void CustomAccentOverridesAreIndependentAndSurviveSettingsCopy()
    {
        var settings = new Settings { AccentColor = "#167FFC" };

        Assert.That(settings.SetCustomThemeAccentColor("Emerald", "#FF123456"), Is.True);
        Assert.That(settings.SetCustomThemeAccentColor("Old Money", "#FF654321"), Is.True);
        Assert.That(settings.SetCustomThemeAccentColor("Emerald", "#FF123456"), Is.False);

        var restored = settings.Copy();
        Assert.That(restored.AccentColor, Is.EqualTo("#167FFC"));
        Assert.That(restored.GetCustomThemeAccentColor("Emerald"), Is.EqualTo("#FF123456"));
        Assert.That(restored.GetCustomThemeAccentColor("Old Money"), Is.EqualTo("#FF654321"));
        Assert.That(restored.GetCustomThemeAccentColor("Other"), Is.Null);

        Assert.That(restored.SetCustomThemeAccentColor("Emerald", null), Is.True);
        Assert.That(restored.GetCustomThemeAccentColor("Emerald"), Is.Null);
        Assert.That(restored.GetCustomThemeAccentColor("Old Money"), Is.EqualTo("#FF654321"));
    }

    [Test]
    public void CustomAccentMatchesThemeNameRegardlessOfCaseInExistingSettings()
    {
        var settings = new Settings
        {
            CustomThemeAccentColors = new System.Collections.Generic.Dictionary<string, string> { ["Emerald"] = "#FF123456" }
        };

        Assert.That(settings.GetCustomThemeAccentColor("emerald"), Is.EqualTo("#FF123456"));
        Assert.That(settings.SetCustomThemeAccentColor("EMERALD", "#FF654321"), Is.True);
        Assert.That(settings.CustomThemeAccentColors.Count, Is.EqualTo(1));
        Assert.That(settings.Copy().GetCustomThemeAccentColor("Emerald"), Is.EqualTo("#FF654321"));
        Assert.That(settings.SetCustomThemeAccentColor("emerald", null), Is.True);
        Assert.That(settings.CustomThemeAccentColors, Is.Empty);
    }

    [Test]
    public void ExportPreservesDefinitionInsteadOfRuntimeAccent()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var store = new CustomThemeStore(directory);
        try
        {
            var definition = new CustomThemeDefinition { Name = "Export test" };
            definition.Colors["Activity"] = "#C5A574";
            var theme = store.Save(definition);
            var installed = Directory.GetFiles(directory, "*.lexTheme")[0];
            var original = File.ReadAllText(installed);
            var exported = Path.Combine(directory, "export.lexTheme");

            ThemeResources.ApplyAccent(theme.ResourceDictionary, Colors.Red);
            store.Export(theme, exported);

            Assert.That(store.Load(exported).DefaultActivityColor, Is.EqualTo(theme.DefaultActivityColor));
            Assert.That(File.ReadAllText(installed), Is.EqualTo(original));
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, true);
        }
    }

    [Test]
    public void DefaultAccentSurvivesRuntimePaletteChanges()
    {
        var definition = new CustomThemeDefinition { Name = "Test" };
        definition.Colors["Activity"] = "#C5A574";
        var theme = new CustomThemeStore(Path.GetTempPath()).Create(definition);
        var changed = Color.FromRgb(0x12, 0x34, 0x56);

        ThemeResources.ApplyAccent(theme.ResourceDictionary, changed);

        Assert.That(theme.DefaultActivityColor, Is.EqualTo(Color.FromRgb(0xC5, 0xA5, 0x74)));
        Assert.That((Color)theme.ResourceDictionary["ActivityColor"], Is.EqualTo(changed));
    }

    [TestCase("#FFF", "#FFFFFFFF")]
    [TestCase("Light", "#FFFFFFFF")]
    [TestCase("Auto", null)]
    public void ImportedForegroundCanBeReloadedEditedAndExported(string preference, string expected)
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var store = new CustomThemeStore(directory);
        var path = Path.Combine(directory, "imported.lexTheme");
        try
        {
            File.WriteAllText(path, "Name = 'Imported'\nAccentForeground = '" + preference + "'\n[Colors]");
            var imported = store.Load(path);

            Assert.That(imported.CustomDefinition.AccentForeground, Is.EqualTo(expected));
            Assert.That(store.Load(path, imported), Is.SameAs(imported));

            var draft = CustomThemeStore.CreatePaletteDraft(imported);
            draft.Name = "Edited";
            var edited = store.Update(imported, draft);
            var exported = Path.Combine(directory, "export.lexTheme");
            store.Export(edited, exported);

            Assert.That(store.Load(exported).CustomDefinition.AccentForeground, Is.EqualTo(expected));
            Assert.That(File.ReadAllText(exported).Contains("AccentForeground ="), Is.EqualTo(expected != null));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}
