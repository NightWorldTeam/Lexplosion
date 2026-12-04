using Lexplosion.Logic.FileSystem.Services;
using Lexplosion.Logic.Management.Installers;
using Lexplosion.Logic.Management.Instances;
using Lexplosion.Logic.Network.Services;
using Lexplosion.Logic.Objects;
using Lexplosion.Logic.Objects.CommonClientData;
using System.Threading;
using System.Threading.Tasks;

namespace Lexplosion.Logic.Management.Sources
{
	internal class LocalSource : IInstanceSource
	{
		private readonly IFileServicesContainer _services;

		public LocalSource(IFileServicesContainer services)
		{
			_services = services;
		}

		public PrototypeInstance ContentManager { get => new LocalInstance(_services); }

		public IInstallManager GetInstaller(string localId, bool updateOnlyBase, CancellationToken updateCancelToken)
		{
			return new LocalInstallManager(localId, _services, updateCancelToken);
		}

		public CatalogResult<InstanceInfo> GetCatalog(ISearchParams searchParams)
		{
			return new();
		}

		public Task<CatalogResult<InstanceInfo>> GetCatalogAsync(ISearchParams searchParams, CancellationToken cancellationToken = default)
		{
			return Task.FromResult(new CatalogResult<InstanceInfo>());
		}

		public InstancePlatformData CreateInstancePlatformData(string externalId, string localId, string instanceVersion)
		{
			return null;
		}

		public InstanceSource SourceType { get => InstanceSource.Local; }
	}
}
