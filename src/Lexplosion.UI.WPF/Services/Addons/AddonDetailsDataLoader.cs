using Lexplosion;
using Lexplosion.Logic.Management.Addons;
using Lexplosion.UI.WPF.Mvvm.Models.AddonsRepositories;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Lexplosion.UI.WPF.Services.Addons
{
    internal static class AddonDetailsDataLoader
    {
        internal static async Task<AddonPageData> FetchPageAsync(InstanceAddon addon)
        {
            var summary = AddonPageData.FromAddon(addon);
            string description = summary.Description;
            IEnumerable<string> images = Array.Empty<string>();
            IEnumerable<string> minecraftVersions = string.IsNullOrWhiteSpace(addon.GameVersion) ? Array.Empty<string>() : new[] { addon.GameVersion };
            IEnumerable<string> modloaders = addon.DisplayModloaders;
            IEnumerable<string> categories = addon.Categories?.Select(category => category.Name);

            if (addon.Source == ProjectSource.Modrinth)
            {
                var project = await addon.GetModrinthProjectInfoAsync().ConfigureAwait(false);
                if (project == null || string.IsNullOrWhiteSpace(project.ProjectId))
                {
                    throw new InvalidOperationException("Modrinth project data is unavailable.");
                }

                if (!string.IsNullOrWhiteSpace(project.FullDescription))
                {
                    description = project.FullDescription;
                }

                if (project.GameVersions?.Count > 0)
                {
                    minecraftVersions = project.GameVersions;
                }

                if (project.Loaders?.Count > 0)
                {
                    modloaders = project.Loaders;
                }

                images = project.Images?.Select(item => item != null && item.TryGetValue("url", out var image) ? image : null)
                    ?? Enumerable.Empty<string>();
            }
            else if (addon.Source == ProjectSource.Curseforge)
            {
                var descriptionTask = addon.GetFullDescriptionAsync();
                var projectTask = addon.GetCurseforgeProjectInfoAsync();
                await Task.WhenAll(descriptionTask, projectTask).ConfigureAwait(false);

                string fullDescription = await descriptionTask.ConfigureAwait(false);
                var project = await projectTask.ConfigureAwait(false);
                images = project?.screenshots?.Select(screenshot => screenshot?.url) ?? Enumerable.Empty<string>();

                if (!string.IsNullOrWhiteSpace(fullDescription))
                {
                    description = fullDescription;
                }
            }

            return new AddonPageData(description, images, minecraftVersions, modloaders, categories);
        }
    }
}
