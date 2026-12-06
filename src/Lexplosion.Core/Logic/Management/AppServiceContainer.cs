using Lexplosion.Logic.FileSystem;
using Lexplosion.Logic.FileSystem.Services;
using Lexplosion.Logic.Management.Localization;
using Lexplosion.Logic.Management.Notifications;
using Lexplosion.Logic.Network;
using Lexplosion.Logic.Network.Services;
using Lexplosion.Logic.Network.Web;

namespace Lexplosion.Logic.Management
{
    public class AppServiceContainer : IAllFileServicesContainer, IAuthServicesContainer
    {
        public ToServer WebService { get; }

        public MinecraftInfoService MinecraftService { get; }

        public WithDirectory DirectoryService { get; }

        public DataFilesManager DataFilesService { get; }

        public CurseforgeApi CfApi { get; }

        public ModrinthApi MdApi { get; }

        public NightWorldApi NwApi { get; }

        public MojangApi MjApi { get; }

        public SkinsManager SkinsService { get; }

        public CategoriesManager CategoriesService { get; }
        public NotificationsManager NotificationsService { get; internal set; }

        private ILocalizationService _localizationService = NullLocalizationService.Instance;
        private bool _localizationServiceSet = false;

        public ILocalizationService LocalizationService
        {
            get => _localizationService;
            internal set
            {
                if (_localizationServiceSet) return;
                if (value == null) return;
                _localizationService = value;
                _localizationServiceSet = true;
            }
        }

        public void SetLocalizationService(ILocalizationService localizationService)
        {
            LocalizationService = localizationService;
        }

        public AppServiceContainer(ToServer webService, MinecraftInfoService minecraftService, WithDirectory directoryService, DataFilesManager dataFilesService, CurseforgeApi cfApi, ModrinthApi mdApi, NightWorldApi nwApi, MojangApi mjApi, CategoriesManager categoriesService, NotificationsManager notificationsService)
        {
            WebService = webService;
            MinecraftService = minecraftService;
            DirectoryService = directoryService;
            DataFilesService = dataFilesService;
            CfApi = cfApi;
            MdApi = mdApi;
            NwApi = nwApi;
            MjApi = mjApi;
            SkinsService = new SkinsManager(this);
            CategoriesService = categoriesService;
            NotificationsService = notificationsService;
        }
    }
}
