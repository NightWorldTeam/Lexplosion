using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Lexplosion.Logic.FileSystem.Services;
using Lexplosion.Logic.Management.Installers;
using Lexplosion.Logic.Management.Instances;
using Lexplosion.Logic.Network.Services;
using Lexplosion.Logic.Network.Web;
using Lexplosion.Logic.Objects;
using Lexplosion.Logic.Objects.CommonClientData;
using Lexplosion.Logic.Objects.Modrinth;

namespace Lexplosion.Logic.Management.Sources
{
	class ModrinthSource : IInstanceSource
	{
		private readonly IModrinthFileServicesContainer _services;

		public ModrinthSource(IModrinthFileServicesContainer services)
		{
			_services = services;
		}

		public PrototypeInstance ContentManager { get => new ModrinthInstance(_services); }

		public IInstallManager GetInstaller(string localId, bool updateOnlyBase, CancellationToken updateCancelToken)
		{
			return new ModrinthInstallManager(localId, updateOnlyBase, _services, updateCancelToken);
		}

		private static List<ModrinthCategory> ParseCategories(List<string> data)
		{
			var categories = new List<ModrinthCategory>();
			if (data != null)
			{
				foreach (string category in data)
				{
					if (!string.IsNullOrWhiteSpace(category))
					{
						categories.Add(new ModrinthCategory
						{
							Id = category
						});
					}
				}
			}

			return categories;
		}

		public CatalogResult<InstanceInfo> GetCatalog(ISearchParams searchParams)
		{
			ModrinthSearchParams sParams;
			if (searchParams is ModrinthSearchParams)
			{
				sParams = (ModrinthSearchParams)searchParams;
			}
			else
			{
				sParams = new ModrinthSearchParams();
			}

			CatalogResult<ModrinthCtalogUnit> catalogResult = _services.MdApi.GetInstances(sParams.PageSize, sParams.PageIndex, sParams.Categories, sParams.SortFieldString, sParams.SearchFilter, sParams.GameVersion);
			var result = new List<InstanceInfo>(sParams.PageSize);

			foreach (var instance in catalogResult.Collection)
			{
				var _categories = ParseCategories(instance.Categories);

				result.Add(new InstanceInfo()
				{
					Name = instance.Title,
					Author = instance.Author,
					Categories = _categories,
					Summary = instance.Summary,
					Description = instance.Summary,
					GameVersion = new MinecraftVersion(instance.GameVersions[instance.GameVersions.Count - 1]),
					WebsiteUrl = "https://modrinth.com/modpack/" + instance.Slug,
					LogoUrl = instance.LogoUrl,
					ExternalId = instance.ProjectId,
					DownloadCounts = instance.Downloads
				});
			}

			return new(result, catalogResult.TotalCount);
		}

        public async Task<CatalogResult<InstanceInfo>> GetCatalogAsync(ISearchParams searchParams, CancellationToken cancellationToken = default)
        {
            var parameters = searchParams is ModrinthSearchParams ? (ModrinthSearchParams)searchParams : new ModrinthSearchParams();

            var catalog = await _services.MdApi.GetInstancesAsync(parameters.PageSize, parameters.PageIndex,
                parameters.Categories, parameters.SortFieldString, parameters.SearchFilter,
                parameters.GameVersion, cancellationToken).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();

            var result = new List<InstanceInfo>(parameters.PageSize);
            foreach (var instance in catalog.Collection)
            {
                var categories = ParseCategories(instance.Categories);
                result.Add(new InstanceInfo()
                {
                    Name = instance.Title,
                    Author = instance.Author,
                    Categories = categories,
                    Summary = instance.Summary,
                    Description = instance.Summary,
                    GameVersion = new MinecraftVersion(instance.GameVersions[instance.GameVersions.Count - 1]),
                    WebsiteUrl = "https://modrinth.com/modpack/" + instance.Slug,
                    LogoUrl = instance.LogoUrl,
                    ExternalId = instance.ProjectId,
                    DownloadCounts = instance.Downloads
                });
            }

            return new CatalogResult<InstanceInfo>(result, catalog.TotalCount);
        }

		public async Task<CatalogResult<InstanceInfo>> GetSuggestedAsync(ISearchParams searchParams,
			CancellationToken cancellationToken = default(CancellationToken))
		{
			var parameters = searchParams is ModrinthSearchParams ? (ModrinthSearchParams)searchParams : new ModrinthSearchParams();

			var catalog = await _services.MdApi.GetInstancesAsync(20, 0,
				[], parameters.SortFieldString, null,
				parameters.GameVersion, cancellationToken).ConfigureAwait(false);

			cancellationToken.ThrowIfCancellationRequested();

			var result = new List<InstanceInfo>(parameters.PageSize);
			foreach (var instance in catalog.Collection)
			{
				var categories = ParseCategories(instance.Categories);
				result.Add(new InstanceInfo()
				{
					Name = instance.Title,
					Author = instance.Author,
					Categories = categories,
					Summary = instance.Summary,
					Description = instance.Summary,
					GameVersion = new MinecraftVersion(instance.GameVersions[instance.GameVersions.Count - 1]),
					WebsiteUrl = "https://modrinth.com/modpack/" + instance.Slug,
					LogoUrl = instance.LogoUrl,
					ExternalId = instance.ProjectId,
					DownloadCounts = instance.Downloads
				});
			}

			return new CatalogResult<InstanceInfo>(result, catalog.TotalCount);
		}

		public InstancePlatformData CreateInstancePlatformData(string externalId, string localId, string instanceVersion)
		{
			return new InstancePlatformData
			{
				id = externalId,
				instanceVersion = instanceVersion,
			};
		}

		public InstanceSource SourceType { get => InstanceSource.Modrinth; }
	}
}
