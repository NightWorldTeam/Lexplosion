using Lexplosion.Global;
using Lexplosion.Logic.FileSystem;
using Lexplosion.Logic.Management.Addons;
using Lexplosion.Logic.Management.Import;
using Lexplosion.Logic.Management.Import.Importers;
using Lexplosion.Logic.Management.Sources;
using Lexplosion.Logic.Objects;
using Lexplosion.Logic.Objects.CommonClientData;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Lexplosion.Logic.Management.Instances
{
	public class ClientsManager
	{
		public event Action<InstancesGroup> GroupAdded;
		public event Action<InstancesGroup> GroupDeleted;

		private ConcurrentDictionary<string, InstanceClient> _installedInstances = new();
		private readonly object _libraryLock = new object();

		// Записи, которые не удалось загрузить, должны остаться в реестре.
		private readonly InstalledInstancesFormat _unloadedInstances = new();
		internal const string InstanceRegistrationFile = "instance-registration.json";
		private bool _libraryReadFailed;
		private bool _groupsReadFailed;
		private List<InstancesGroup> _existsGroups = new(); //первая группа всегда all

		/// <summary>
		/// Содержит пары состоящие из внешнего и внутреннего id.
		/// </summary>
		private readonly ConcurrentDictionary<string, string> _idsPairs = new();
		private readonly AppServiceContainer _services;

		public int LibrarySize { get => _installedInstances.Count; }

		internal ClientsManager(AppServiceContainer services)
		{
			_services = services;
		}

		/// <summary>
		/// Этот метод создаёт локальную сборку. Должен использоваться только при создании локальной сборки.
		/// </summary>
		/// <param name="name">Название сборки</param>
		/// <param name="gameVersion">Версия игры</param>
		/// <param name="modloader">Тип модлоадера</param>
		/// <param name="logoPath">Путь до логотипа. Если устанавливать не надо, то null.</param>
		/// <param name="modloaderVersion">Версия модлоадера. Это поле необходимо только если есть модлоадер</param>
		/// <param name="optifineVersion">Версия оптифайна. Если оптифайн не нужен - то null.</param>
		/// <param name="sodium">Устанавливать ли sodium</param>
		public InstanceClient CreateClient(string name, InstanceSource type, MinecraftVersion gameVersion, ClientType modloader, bool isNwClient, string logoPath = null, string modloaderVersion = null, string optifineVersion = null, bool sodium = false)
		{
			return CreateClient(CreateSourceFactory(type), name, type, gameVersion, modloader, isNwClient, logoPath: logoPath, modloaderVersion: modloaderVersion, optifineVersion: optifineVersion, sodium: sodium);
		}

		private InstanceClient CreateClient(IInstanceSource source, string name, InstanceSource type, MinecraftVersion gameVersion, ClientType modloader, bool isNwClient, string logoPath = null, string modloaderVersion = null, string optifineVersion = null, bool sodium = false, string externalId = null, string profileVersion = null)
		{
			var localId = GenerateInstanceId(name);
			var client = new InstanceClient(name, source, _services, SaveInstalledInstancesList, gameVersion, externalId, localId);

			client.DeployLocally(modloader, isNwClient, logoPath, modloaderVersion, optifineVersion, sodium, profileVersion);

			AddToDefaultGroup(client);
			_installedInstances[client.LocalId] = client;
			SaveInstalledInstancesList();

			return client;
		}

		public InstanceClient CreateClient(MinecraftServerInstance server, bool autoLogin)
		{
			string name = server.Name;
			var minecraftVersion = new MinecraftVersion(server.GameVersion);

			IInstanceSource source;
			string externalId = null;
			string modpackVersion = null;
			if (server.InstanceSource == InstanceSource.FreeSource)
			{
				source = new FreeSource(server.ModpackInfo.SourceId, null, _services);
			}
			else
			{
				source = CreateSourceFactory(server.InstanceSource);
			}

			externalId = server.ModpackInfo?.ModpackId;
			modpackVersion = server.ModpackInfo?.Version;

			bool isNwClient = GlobalData.GeneralSettings.NwClientByDefault == true;

			var client = CreateClient(source, name, server.InstanceSource, minecraftVersion, ClientType.Vanilla, isNwClient, externalId: externalId, profileVersion: modpackVersion);
			client.UpdateInfo(server, autoLogin);

			return client;
		}

		public InstancesGroup CreateGroup(string name, string summary = "")
		{
			var group = new InstancesGroup(name, summary, _services);
			_existsGroups.Add(group);
			group.SaveGroupInfo();

			GroupAdded?.Invoke(group);
			return group;
		}

		public void DeleteGroup(InstancesGroup instancesGroup)
		{
			_existsGroups.Remove(instancesGroup);
			SaveAllGroups();
			GroupDeleted?.Invoke(instancesGroup);
		}

		/// <summary>
		/// Сохраняем список установленных сборок (библиотеку) в файл instanesList.json.
		/// </summary>
		public void SaveInstalledInstancesList()
		{
			lock (_libraryLock)
			{
				if (_libraryReadFailed)
				{
					Runtime.DebugWrite("Сохранение библиотеки пропущено: не удалось прочитать исходный реестр сборок.");
					return;
				}

				var list = new InstalledInstancesFormat();
				foreach (var entry in _unloadedInstances)
				{
					list[entry.Key] = entry.Value;
				}

				foreach (var entry in _installedInstances)
				{
					list[entry.Key] = new InstalledInstance
					{
						Name = entry.Value.Name,
						Type = entry.Value.Type,
						IsInstalled = entry.Value.IsInstalled
					};
				}

				if (!_services.DataFilesService.SaveFileWithBackup(_services.DirectoryService.DirectoryPath + "/instanesList.json", JsonConvert.SerializeObject(list)))
					return;

				// Дублируем запись рядом с игровыми файлами для восстановления при потере реестра.
				foreach (var entry in _installedInstances)
				{
					string directory = _services.DirectoryService.GetInstancePath(entry.Key);
					if (Directory.Exists(directory) && list.TryGetValue(entry.Key, out var registration))
					{
						string path = Path.Combine(directory, InstanceRegistrationFile);
						string content = JsonConvert.SerializeObject(registration);
						try
						{
							if (_services.DataFilesService.ReadFile(path) == content)
								continue;
						}
						catch (Exception ex)
						{
							Runtime.DebugWrite("Не удалось прочитать запись сборки " + entry.Key + ": " + ex);
							continue;
						}

						_services.DataFilesService.SaveFile(path, content);
					}
				}
			}
		}

		/// <summary>
		/// Заполняет список установленных сборок. Вызывается 1 раз, в Main при запуске лаунчера
		/// </summary>
		internal void DefineInstalledInstances()
		{
			InstalledInstancesFormat list;
			try
			{
				list = _services.DataFilesService.ReadJsonWithBackup<InstalledInstancesFormat>(_services.DirectoryService.DirectoryPath + "/instanesList.json");
			}
			catch (Exception ex)
			{
				_libraryReadFailed = true;
				Runtime.DebugWrite("Не удалось загрузить реестр сборок: " + ex);
				if (!(ex is JsonException || ex is InvalidDataException))
					return;

				// Повреждённый реестр оставляем на диске, доступные записи восстанавливаем в памяти.
				list = RecoverInstanceRegistrations();
			}

			if (list == null)
				list = RecoverInstanceRegistrations();

			LogUnregisteredInstances(list);

			if (list != null)
			{
				foreach (string localId in list.Keys)
				{
					_unloadedInstances[localId] = list[localId];
					if (list[localId] == null || !WithDirectory.IsValidInstanceId(localId) || ForbiddenIsCharsExists(localId))
					{
						Runtime.DebugWrite("Некорректная запись реестра сборок: " + localId);
						continue;
					}

					VersionManifest instanceManifest = _services.DataFilesService.GetManifest(localId, false);
					bool manifestIsCorrect =
						(instanceManifest != null && instanceManifest.version != null && instanceManifest.version.GameVersion != null);

					if (manifestIsCorrect)
					{
						IInstanceSource sourceFactory = CreateSourceFactory(list[localId].Type);
						if (sourceFactory == null)
						{
							continue;
						}

						string externalID = null;
						string instanceVersion = null;
						byte[] logo = null;

						//получаем вншний айдшник и версию, если этот модпак не локлаьный
						if (list[localId].Type != InstanceSource.Local)
						{
							InstancePlatformData data = _services.DataFilesService.GetPlatfromData(localId);
							if (data?.instanceVersion != null && data.id != null)
							{
								externalID = data.id;
								instanceVersion = data.instanceVersion;
								_idsPairs[externalID] = localId;
							}
						}

						var instance = new InstanceClient(sourceFactory, _services, SaveInstalledInstancesList, externalID, localId);
						instance.UpdateInfo(list[localId].Name, instanceManifest.version?.GameVersionInfo, logo, instanceVersion, list[localId].IsInstalled);

						_installedInstances[localId] = instance;
						_unloadedInstances.Remove(localId);
					}
					else
					{
						Runtime.DebugWrite("Не удалось загрузить манифест сборки: " + localId);
					}
				}
			}
		}

		/// <summary>
		/// Восстанавливает только явно сохранённые записи, не определяя платформу по имени папки.
		/// </summary>
		private InstalledInstancesFormat RecoverInstanceRegistrations()
		{
			var result = new InstalledInstancesFormat();
			try
			{
				string root = _services.DirectoryService.InstancesPath;
				if (!Directory.Exists(root))
					return result;

				foreach (string directory in Directory.EnumerateDirectories(root))
				{
					string id = Path.GetFileName(directory);
					if (!WithDirectory.IsValidInstanceId(id) || ForbiddenIsCharsExists(id))
						continue;

					var data = _services.DataFilesService.GetFile<JObject>(Path.Combine(directory, InstanceRegistrationFile));
					if (data == null || data["Name"]?.Type != JTokenType.String ||
						data["Type"]?.Type != JTokenType.Integer || data["IsInstalled"]?.Type != JTokenType.Boolean)
						continue;

					try
					{
						var registration = data.ToObject<InstalledInstance>();
						if (registration.Type == InstanceSource.None || !Enum.IsDefined(typeof(InstanceSource), registration.Type))
							continue;

						result[id] = registration;
					}
					catch (JsonException ex)
					{
						Runtime.DebugWrite("Некорректная резервная запись сборки " + id + ": " + ex);
					}
				}
			}
			catch (Exception ex)
			{
				Runtime.DebugWrite("Не удалось восстановить записи сборок: " + ex);
				_libraryReadFailed = true;
			}

			return result;
		}

		/// <summary>
		/// Находит папки, для которых нет записи в реестре. Тип и имя сборки без реестра неизвестны.
		/// </summary>
		private void LogUnregisteredInstances(InstalledInstancesFormat list)
		{
			try
			{
				string path = _services.DirectoryService.InstancesPath;
				if (!Directory.Exists(path))
					return;

				var knownIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
				if (list != null)
					knownIds.UnionWith(list.Keys);

				foreach (string directory in Directory.EnumerateDirectories(path))
				{
					string localId = Path.GetFileName(directory);
					if (!knownIds.Contains(localId))
						Runtime.DebugWrite("Папка сборки отсутствует в реестре: " + directory);
				}
			}
			catch (Exception ex)
			{
				Runtime.DebugWrite("Не удалось проверить папки сборок: " + ex);
			}
		}

		internal void DefineExistsGroups()
		{
			HashSet<InstalledInstancesGroup> groups;
			try
			{
				groups = _services.DataFilesService.ReadGroups();
			}
			catch (Exception ex)
			{
				_groupsReadFailed = true;
				Runtime.DebugWrite("Не удалось загрузить группы сборок: " + ex);
				groups = new();
			}

			// Если реестр не прочитан, нельзя отличить недоступную сборку от удалённой.
			bool PreserveUnloaded(string id) => _libraryReadFailed || _unloadedInstances.ContainsKey(id) ||
				(WithDirectory.IsValidInstanceId(id) && Directory.Exists(_services.DirectoryService.GetInstancePath(id)));

			using (var enumerator = groups.GetEnumerator())
			{
				// если нет групп, то создаем группу all и выходим
				if (!enumerator.MoveNext())
				{
					_existsGroups.Add(new InstancesGroup(_installedInstances.Values, _services));
					return;
				}

				var groupInfo = enumerator.Current;
				if (groupInfo.Id != InstancesGroup.AllInctancesGroupId)
				{
					// если первая группа не all, то сначала добавляем группу all, а потом текущую группу
					_existsGroups.Add(new InstancesGroup(_installedInstances.Values, _services));
					_existsGroups.Add(new InstancesGroup(groupInfo, _installedInstances, _services, PreserveUnloaded));
				}
				else
				{
					//если первая группа all, то добавляем в нее сборки, которых не хватает, и закидываем группу в список
					var group = new InstancesGroup(groupInfo, _installedInstances, _services, PreserveUnloaded);
					group.AddIfNotExists(_installedInstances.Values);
					_existsGroups.Add(group);
				}

				// добавляем все остальные группы
				while (enumerator.MoveNext())
				{
					groupInfo = enumerator.Current;
					if (groupInfo.Id == InstancesGroup.AllInctancesGroupId) continue; // группу all мы уже добавили в начале
					_existsGroups.Add(new InstancesGroup(groupInfo, _installedInstances, _services, PreserveUnloaded));
				}
			}
		}

		/// <summary>
		/// Возвращает список модпаков для библиотеки.
		/// </summary>
		/// <returns>Список установленных модпаков.</returns>
		public List<InstanceClient> GetInstalledInstances()
		{
			return new List<InstanceClient>(_installedInstances.Values);
		}

		public IReadOnlyCollection<InstancesGroup> GetExistsGroups()
		{
			return _existsGroups;
		}

		/// <summary>
		/// Возвращает список модпаков для каталога.
		/// </summary>
		/// <returns>Список внешних модпаков.</returns>
		[Obsolete("Use GetOutsideInstancesAsync for asynchronous catalog data loading.")]
		public CatalogResult<InstanceClient> GetOutsideInstances(InstanceSource type, ISearchParams searchParams)
		{
			Runtime.DebugWrite("UploadInstances " + searchParams.PageIndex);

			IInstanceSource source = CreateSourceFactory(type);

			var instances = new List<InstanceClient>();
			CatalogResult<InstanceInfo> catalog = source.GetCatalog(searchParams);

			foreach (var instance in catalog)
			{
				if (string.IsNullOrWhiteSpace(instance.ExternalId)) continue;

				InstanceClient instanceClient;
				if (instance.ExternalId != null && _idsPairs.TryGetValue(instance.ExternalId, out string localId) &&
					_installedInstances.TryGetValue(localId, out instanceClient) && instanceClient.CreatedLocally)
				{
					instanceClient.CheckUpdates();
					instanceClient.UpdateInfo(instance.Name, null, instance.Categories, instance.Summary, instance.Description, instance.Author, instance.WebsiteUrl);
					instanceClient.DownloadLogo(instance.LogoUrl, instanceClient.SaveAssets);
				}
				else
				{
					instanceClient = new InstanceClient(instance.Name, source, _services, SaveInstalledInstancesList, instance.GameVersion, instance.ExternalId, null);
					instanceClient.UpdateInfo(instance.Name, null, instance.Categories, instance.Summary, instance.Description, instance.Author, instance.WebsiteUrl);
					instanceClient.DownloadLogo(instance.LogoUrl, () => { });
				}

				instances.Add(instanceClient);

				instanceClient.DownloadCounts = instance.DownloadCounts;
			}

			return new(instances, catalog.TotalCount);
		}

		public async Task<CatalogResult<InstanceClient>> GetSuggestedInstancesAsync(CancellationToken cancellationToken = default)
		{
			cancellationToken.ThrowIfCancellationRequested();

			IInstanceSource curseforgeSource = CreateSourceFactory(InstanceSource.Curseforge);
			IInstanceSource modrinthSource = CreateSourceFactory(InstanceSource.Modrinth);

			var cfParams = new CurseforgeSearchParams(null, null, [], 20, 0, CfSortField.LastUpdated);
			CatalogResult<InstanceInfo> curseforge = await curseforgeSource.GetCatalogAsync(cfParams);

			var mdParams = new ModrinthSearchParams(null, null, [], 20, 0, ModrinthSortField.Updated);
			CatalogResult<InstanceInfo> modrinth = await modrinthSource.GetCatalogAsync(mdParams);

			var catalog = new List<(InstanceInfo info, IInstanceSource source)>(curseforge.Select(x => (x, curseforgeSource)));
			catalog.AddRange(modrinth.Select(x => (x, modrinthSource)));
			catalog.Sort((a, b) => b.info.DownloadCounts.CompareTo(a.info.DownloadCounts));
			catalog.RemoveRange(10, catalog.Count - 10);

			return await Task.Run(delegate
			{
				var instances = new List<InstanceClient>();
				foreach (var instance in catalog)
				{
					var res = InstanceInfoToInstanceClient(instance.source, instance.info, cancellationToken);
					if (res == null) continue;
					instances.Add(res);
				}

				return new CatalogResult<InstanceClient>(instances, instances.Count);
			}, cancellationToken).ConfigureAwait(false);
		}

		public async Task<CatalogResult<InstanceClient>> GetOutsideInstancesAsync(InstanceSource type, ISearchParams searchParams,
			CancellationToken cancellationToken = default)
		{
			Runtime.DebugWrite("UploadInstances async " + searchParams.PageIndex);
			cancellationToken.ThrowIfCancellationRequested();

			IInstanceSource source = CreateSourceFactory(type);

			CatalogResult<InstanceInfo> catalog = await source.GetCatalogAsync(searchParams, cancellationToken).ConfigureAwait(false);

			cancellationToken.ThrowIfCancellationRequested();

			// InstanceClient creation remains synchronous; logo requests are bounded async I/O.
			return await Task.Run(delegate
			{
				var instances = new List<InstanceClient>();
				foreach (var instance in catalog)
				{
					var res = InstanceInfoToInstanceClient(source, instance, cancellationToken);
					if (res == null) continue;
					instances.Add(res);
				}

				return new CatalogResult<InstanceClient>(instances, catalog.TotalCount);
			}, cancellationToken).ConfigureAwait(false);
		}


		private InstanceClient? InstanceInfoToInstanceClient(IInstanceSource source, InstanceInfo instance, CancellationToken cancellationToken)
		{
			cancellationToken.ThrowIfCancellationRequested();
			if (string.IsNullOrWhiteSpace(instance.ExternalId))
				return null;

			InstanceClient instanceClient;
			if (_idsPairs.TryGetValue(instance.ExternalId, out string localId) &&
				_installedInstances.TryGetValue(localId, out instanceClient) && instanceClient.CreatedLocally)
			{
				instanceClient.CheckUpdates();
				instanceClient.UpdateInfo(instance.Name, null, instance.Categories, instance.Summary, instance.Description, instance.Author, instance.WebsiteUrl);
				_ = instanceClient.DownloadLogoAsync(instance.LogoUrl, instanceClient.SaveAssets, cancellationToken);
			}
			else
			{
				instanceClient = new InstanceClient(instance.Name, source, _services, SaveInstalledInstancesList,
					instance.GameVersion, instance.ExternalId, null);
				instanceClient.UpdateInfo(instance.Name, null, instance.Categories, instance.Summary, instance.Description, instance.Author, instance.WebsiteUrl);
				_ = instanceClient.DownloadLogoAsync(instance.LogoUrl, null, cancellationToken);
			}

			instanceClient.DownloadCounts = instance.DownloadCounts;

			return instanceClient;

		}

		/// <summary>
		/// Получает внешнюю сборку по id
		/// </summary>
		/// <returns>Экземпляр клиента.</returns>
		public InstanceClient GetInstance(InstanceSource type, string instanceId)
		{
			PrototypeInstance.Info instance = PrototypeInstance.GetInstance(type, _services, instanceId);

			InstanceClient instanceClient;
			if (instance != null)
			{
				// TODO: тут пока нет необходимости получать лого, но потом она может появиться
				if (instance.ExternalId != null && _idsPairs.TryGetValue(instance.ExternalId, out string localId) &&
					_installedInstances.TryGetValue(localId, out instanceClient) && instanceClient.CreatedLocally)
				{
					instanceClient.CheckUpdates();
				}
				else
				{
					instanceClient = new InstanceClient(instance.Name, CreateSourceFactory(type), _services, SaveInstalledInstancesList, new MinecraftVersion(instance.GameVersion), instance.ExternalId, null);
				}

				instanceClient.UpdateInfo(instance.Name, null, instance.Categories, instance.Summary, instance.Description, instance.Author, instance.WebsiteUrl);

				return instanceClient;
			}

			return null;
		}

		private void AddToDefaultGroup(InstanceClient client)
		{
			_existsGroups[0].AddInstance(client);
			_existsGroups[0].SaveGroupInfo();
		}

		public void SaveAllGroups()
		{
			if (_groupsReadFailed)
			{
				Runtime.DebugWrite("Сохранение списка групп пропущено: исходный список не загружен.");
				return;
			}

			_services.DataFilesService.RewriteGroupsInfo(_existsGroups.Select(x => x.BuildInstalledInstanceGroup()));
		}

		/// <summary>
		/// Добавляет сборку в библиотеку
		/// </summary>
		public void AddToLibrary(InstanceClient client)
		{
			if (!client.CreatedLocally)
			{
				string localId = GenerateInstanceId(client.Name);
				client.CreateLocalStruct(localId);

				_installedInstances[localId] = client;
				if (client.ExternalId != null)
					_idsPairs[client.ExternalId] = localId;

				AddToDefaultGroup(client);
				SaveInstalledInstancesList();
			}
		}

		/// <summary>
		/// Удаляет сборку к хуям.
		/// </summary>
		public void DeleteFromLibrary(InstanceClient client)
		{
			TryDeleteFromLibrary(client);
		}

		public bool TryDeleteFromLibrary(InstanceClient client)
		{
			if (!client.TryBeginOperation())
				return false;

			try
			{
				return DeleteFromLibraryCore(client);
			}
			finally
			{
				client.EndOperation();
			}
		}

		// Вызывается также рабочим потоком копирования после отмены его собственной операции.
		private bool DeleteFromLibraryCore(InstanceClient client)
		{
			// Устаревший экземпляр клиента не должен удалять другую сборку с тем же идентификатором.
			if (client.LocalId == null || !_installedInstances.TryGetValue(client.LocalId, out var registered) || !ReferenceEquals(client, registered))
				return false;

			// Запись остаётся в реестре, пока игровые файлы не удалены.
			if (!client.DeleteLocalStruct())
				return false;

			if (!((ICollection<KeyValuePair<string, InstanceClient>>)_installedInstances).Remove(new KeyValuePair<string, InstanceClient>(client.LocalId, client)))
				return false;
			if (client.ExternalId != null)
			{
				// Копия сборки может иметь тот же внешний ID, но другой локальный ID.
				((ICollection<KeyValuePair<string, string>>)_idsPairs).Remove(new KeyValuePair<string, string>(client.ExternalId, client.LocalId));
			}

			foreach (var group in _existsGroups)
			{
				group.RemoveInstance(client);
			}

			SaveAllGroups();
			SaveInstalledInstancesList();
			return true;
		}

		private string GenerateInstanceId(string clientName)
		{
			string instanceId = clientName.ToLower();

			// переводим русские символы в транслит
			string[] lat_low = { "a", "b", "v", "g", "d", "e", "yo", "zh", "z", "i", "y", "k", "l", "m", "n", "o", "p", "r", "s", "t", "u", "f", "kh", "ts", "ch", "sh", "shch", "\"", "y", "'", "e", "yu", "ya" };
			string[] rus_up = { "А", "Б", "В", "Г", "Д", "Е", "Ё", "Ж", "З", "И", "Й", "К", "Л", "М", "Н", "О", "П", "Р", "С", "Т", "У", "Ф", "Х", "Ц", "Ч", "Ш", "Щ", "Ъ", "Ы", "Ь", "Э", "Ю", "Я" };
			string[] rus_low = { "а", "б", "в", "г", "д", "е", "ё", "ж", "з", "и", "й", "к", "л", "м", "н", "о", "п", "р", "с", "т", "у", "ф", "х", "ц", "ч", "ш", "щ", "ъ", "ы", "ь", "э", "ю", "я" };
			for (int i = 0; i <= 32; i++)
			{
				instanceId = instanceId.Replace(rus_up[i], lat_low[i]).Replace(rus_low[i], lat_low[i]);
			}

			instanceId = instanceId.Replace("&", "AND");

			if (ForbiddenIsCharsExists(instanceId))
			{
				foreach (char ch in instanceId)
				{
					if (ForbiddenIsCharsExists(ch.ToString()))
						instanceId = instanceId.Replace(ch, '_');
				}
			}

			instanceId = instanceId.Trim().TrimEnd('.', ' ');
			if (string.IsNullOrWhiteSpace(instanceId))
				instanceId = "instance";

			lock (_libraryLock)
			{
				string name = instanceId;
				int index = 1;
				while (_installedInstances.Keys.Contains(instanceId, StringComparer.OrdinalIgnoreCase) ||
					_unloadedInstances.Keys.Contains(instanceId, StringComparer.OrdinalIgnoreCase) ||
					Directory.Exists(_services.DirectoryService.GetInstancePath(instanceId)) ||
					Directory.Exists(_services.DirectoryService.DirectoryPath + "/instances-assets/" + instanceId))
				{
					instanceId = name + " (" + index++ + ")";
				}

				// Резервируем папку до выхода из блокировки: параллельный импорт получит другой идентификатор.
				Directory.CreateDirectory(_services.DirectoryService.GetInstancePath(instanceId));
				return instanceId;
			}
		}

		private void Import(in InstanceClient client, string fileAddr, bool fileAddrIsLocal, ImportData importData)
		{
			client.State = StateType.DownloadPrepare;

			var executor = new ImportExecutor(fileAddr, fileAddrIsLocal, GlobalData.GeneralSettings, _services, client.DownloadStateHandler, importData);
			InstanceInit res = executor.Prepeare(out PrepeareResult result);

			if (res != InstanceInit.Successful)
			{
				importData.ResultHandler(new ClientInitResult(res));
				client.State = StateType.Default;

				return;
			}

			string localId = GenerateInstanceId(result.Name);

			client.UpdateInfo(result.Name, result.GameVersionInfo, categories: null, result.Summary, result.Description, result.Author, null);
			client.SetLogo(result.LogoPath);
			client.CreateLocalStruct(localId);

			InstanceInit importRes = executor.Import(localId, out IReadOnlyCollection<string> errors);

			if (importRes != InstanceInit.Successful)
			{
				client.CompleteInitialization(importRes);
				client.DeleteLocalStruct();

				importData.ResultHandler(new ClientInitResult(importRes, errors));
				client.State = StateType.Default;

				return;
			}

			_installedInstances[localId] = client;
			AddToDefaultGroup(client);
			SaveInstalledInstancesList();

			client.CompleteInitialization(InstanceInit.Successful);
			client.State = StateType.Default;
			importData.ResultHandler(new ClientInitResult(InstanceInit.Successful, errors));
		}

		public InstanceClient Import(string zipFile, ImportData importData)
		{
			var client = new InstanceClient(CreateSourceFactory(InstanceSource.Local), _services, SaveInstalledInstancesList);
			client.MakeFictitiousClient("Importing...");

			new Thread(() =>
			{
				client.State = StateType.DownloadPrepare;
				Import(client, zipFile, true, importData);
			}).Start();

			return client;
		}

		public InstanceClient Import(FileReceiver reciver, ImportData importData)
		{
			var client = new InstanceClient(CreateSourceFactory(InstanceSource.Local), _services, SaveInstalledInstancesList);
			client.MakeFictitiousClient("Importing...");

			new Thread(() =>
			{
				client.State = StateType.DownloadPrepare;

				reciver.DownloadCanceled += () => { client.State = StateType.DownloadInCancellation; };
				reciver.StateChanged += () =>
				{
					var state = reciver.State;
					StateType resState = StateType.InQueue;
					switch (state)
					{
						case FileReceiver.DistributionState.InQueue:
							resState = StateType.InQueue;
							break;
						case FileReceiver.DistributionState.InConnect:
							resState = StateType.InConnect;
							break;
						case FileReceiver.DistributionState.InProcess:
							resState = StateType.DownloadClient;
							break;
					}

					client.State = resState;
				};

				FileRecvResult result = _services.DirectoryService.ReceiveFile(reciver, out string file);
				if (result == FileRecvResult.Successful)
				{
					client.State = StateType.PostProcessing;
					Import(in client, file, true, importData);
				}
				else
				{
					importData.ResultHandler(new ClientInitResult(result == FileRecvResult.Canceled ? InstanceInit.IsCancelled : InstanceInit.DownloadFilesError, new List<string>() { "modpack file" }));
				}
			}).Start();

			return client;
		}

		public InstanceClient Import(Uri fileURL, ImportData importData)
		{
			var client = new InstanceClient(CreateSourceFactory(InstanceSource.Local), _services, SaveInstalledInstancesList);

			client.MakeFictitiousClient("Importing...");

			new Thread(() =>
			{
				client.State = StateType.DownloadPrepare;
				string downloadUrl = null;
				try
				{
					if (fileURL.Host == "drive.google.com")
					{
						string[] parts = fileURL.PathAndQuery.Split('/');
						if (parts.Length < 4 || string.IsNullOrWhiteSpace(parts[3]))
						{
							importData.ResultHandler(new ClientInitResult(InstanceInit.WrongClientFileUrl));
							return;
						}

						downloadUrl = "https://drive.google.com/uc?export=download&confirm=no_antivirus&id=" + parts[3];

						if (_services.WebService.IsHtmlPage(downloadUrl))
						{
							string data = _services.WebService.HttpGet(downloadUrl);
							if (string.IsNullOrWhiteSpace(data))
							{
								importData.ResultHandler(new ClientInitResult(InstanceInit.WrongClientFileUrl));
								return;
							}

							IEnumerable<string> GetSubStrings(string input, string start, string end)
							{
								Regex r = new Regex(Regex.Escape(start) + "(.*?)" + Regex.Escape(end));
								MatchCollection matches = r.Matches(input);
								foreach (Match match in matches)
									yield return match.Groups[1].Value;
							}

							string GetStrBetweenStrings(string input, string start, string end)
							{
								return Regex.Match(input, Regex.Escape(start) + "(.*?)" + Regex.Escape(end)).Groups[1].Value;
							}

							string urlBase = null;
							string formHead = null;
							foreach (string pageForm in GetSubStrings(data, "<form", ">"))
							{
								if (pageForm.Contains("id=\"download-form\"") && pageForm.Contains("action=\""))
								{
									urlBase = GetStrBetweenStrings(pageForm, "action=\"", "\"");
									formHead = "<form" + pageForm + ">";
									break;
								}
							}

							if (urlBase == null)
							{
								importData.ResultHandler(new ClientInitResult(InstanceInit.WrongClientFileUrl));
								return;
							}

							urlBase += "?";
							data = GetStrBetweenStrings(data, formHead, "</form>");
							foreach (string htmlInput in GetSubStrings(data, "<input", ">"))
							{
								if (htmlInput.Contains("name=\"") && htmlInput.Contains("value=\""))
								{
									string name = GetStrBetweenStrings(htmlInput, "name=\"", "\"");
									string value = GetStrBetweenStrings(htmlInput, "value=\"", "\"");
									urlBase += Uri.EscapeDataString(name) + "=" + Uri.EscapeDataString(value) + "&";
								}
							}

							downloadUrl = urlBase;
						}
					}
					else if (fileURL.Host == "yadi.sk" || fileURL.Host == "disk.yandex.ru" || fileURL.Host == "disk.yandex.com" || fileURL.Host == "disk.yandex.by")
					{
						string queryUrl = "https://cloud-api.yandex.net/v1/disk/public/resources/download?public_key=" + Uri.EscapeDataString(fileURL.ToString());

						string result = _services.WebService.HttpGet(queryUrl);
						if (result == null)
						{
							importData.ResultHandler(new ClientInitResult(InstanceInit.WrongClientFileUrl));
							return;
						}

						var data = JsonConvert.DeserializeObject<JToken>(result);
						downloadUrl = data["href"].ToString();
					}
				}
				catch (Exception ex)
				{
					Runtime.DebugWrite("Exception " + ex);
					importData.ResultHandler(new ClientInitResult(InstanceInit.WrongClientFileUrl));
					return;
				}

				Import(client, downloadUrl, false, importData);
			}).Start();

			return client;
		}

		private InstanceClient CopyClientCore(InstanceClient client, BaseInstanceData newClientData, ImportData importData)
		{
			string name = client.Name + " (Copy)";
			string id = GenerateInstanceId(name);

			IInstanceSource source = CreateSourceFactory(client.Type);
			var newClient = new InstanceClient(name, source, _services, SaveInstalledInstancesList, client.GameVersion, client.ExternalId, id);

			BaseInstanceData baseData = newClientData ?? client.GetBaseData;
			newClient.UpdateInfo(null, null, client.Categories, client.Summary, client.Description, client.Author, client.WebsiteUrl);
			newClient.SetLogo(client.Logo);
			newClient.DeployLocally(baseData.Modloader, baseData.IsNwClient, null, baseData.ModloaderVersion, baseData.OptifineVersion, false);

			// Копия ещё создаётся: её нельзя запустить или удалить как готовую сборку.
			newClient.State = StateType.DownloadPrepare;
			_installedInstances[id] = newClient;
			AddToDefaultGroup(newClient);
			SaveInstalledInstancesList();

			new Thread(() =>
			{
				var result = InstanceInit.Successful;
				try
				{
					WithDirectory directoryService = _services.DirectoryService;
					string from = directoryService.GetInstancePath(client.LocalId);
					string to = directoryService.GetInstancePath(newClient.LocalId);

					CopyInstanceFiles(from, to, false, importData.CancelToken);
					newClient.IsInstalled = client.IsInstalled;
				}
				catch (OperationCanceledException) when (importData.CancelToken.IsCancellationRequested)
				{
					result = InstanceInit.IsCancelled;
					newClient.State = StateType.DownloadInCancellation;
					DeleteFromLibraryCore(newClient);
				}
				catch (Exception ex)
				{
					// Частичная копия остаётся на диске, но не считается установленной.
					result = InstanceInit.MoveFilesError;
					Runtime.DebugWrite("Не удалось скопировать сборку " + client.LocalId + ": " + ex);
				}
				finally
				{
					// Исходная сборка больше не используется рабочим потоком.
					client.EndOperation();
					SaveInstalledInstancesList();
					newClient.State = StateType.Default;
					importData.ResultHandler(new ClientInitResult(result));
				}
			}).Start();

			return newClient;
		}

		public InstanceClient CopyClient(InstanceClient client, ImportData importData)
		{
			if (!client.TryBeginOperation())
				return null;

			try
			{
				return CopyClientCore(client, null, importData);
			}
			catch
			{
				client.EndOperation();
				throw;
			}
		}

		public InstanceClient CopyClient(InstanceClient client, MinecraftVersion gameVersion, ClientType clientType, string modloaderVersion, Action<List<InstanceAddon>> getUncopiedAddons, ImportData importData)
		{
			if (!client.TryBeginOperation())
				return null;

			try
			{
				return CopyClientCore(client, gameVersion, clientType, modloaderVersion, getUncopiedAddons, importData);
			}
			catch
			{
				client.EndOperation();
				throw;
			}
		}

		private InstanceClient CopyClientCore(InstanceClient client, MinecraftVersion gameVersion, ClientType clientType, string modloaderVersion, Action<List<InstanceAddon>> getUncopiedAddons, ImportData importData)
		{
			BaseInstanceData baseData = client.GetBaseData;

			if (baseData.Modloader == clientType && baseData.GameVersion == gameVersion)
			{
				baseData.ModloaderVersion = modloaderVersion;
				return CopyClientCore(client, baseData, importData);
			}

			string name = client.Name + " (Copy)";
			string id = GenerateInstanceId(name);

			IInstanceSource source = CreateSourceFactory(InstanceSource.Local);
			var newClient = new InstanceClient(name, source, _services, SaveInstalledInstancesList, gameVersion, null, id);

			newClient.UpdateInfo(null, null, client.Categories, client.Summary, client.Description, client.Author, client.WebsiteUrl);
			newClient.SetLogo(client.Logo);
			newClient.DeployLocally(clientType, baseData.IsNwClient, null, modloaderVersion, baseData.OptifineVersion, false);

			// Копия ещё создаётся: её нельзя запустить или удалить как готовую сборку.
			newClient.State = StateType.DownloadPrepare;
			_installedInstances[id] = newClient;
			AddToDefaultGroup(newClient);
			SaveInstalledInstancesList();

			new Thread(() =>
			{
				var initRes = InstanceInit.Successful;
				try
				{
					WithDirectory directoryService = _services.DirectoryService;

					string from = directoryService.GetInstancePath(client.LocalId);
					string to = directoryService.GetInstancePath(newClient.LocalId);

					CopyInstanceFiles(from, to, true, importData.CancelToken);

					var addonsManager = AddonsManager.GetManager(baseData, _services);

					var addonsToDownload = new List<InstanceAddon>();
					addonsToDownload.AddRange(addonsManager.GetInstalledMods(newClient.GetBaseData));
					addonsToDownload.AddRange(addonsManager.GetInstalledResourcepacks(newClient.GetBaseData));
					addonsToDownload.AddRange(addonsManager.GetInstalledShaders(newClient.GetBaseData));

					int totalAddonsCount = addonsToDownload.Count;

					newClient.DownloadStateHandler(StateType.DownloadClient, new ProgressHandlerArguments()
					{
						Stage = 1,
						StagesCount = 1,
						TotalFilesCount = totalAddonsCount
					});

					var errors = new List<InstanceAddon>();

					int filesCount = 0;
					foreach (var addon in addonsToDownload)
					{
						if (importData.CancelToken.IsCancellationRequested)
						{
							initRes = InstanceInit.IsCancelled;
							newClient.State = StateType.DownloadInCancellation;
							DeleteFromLibraryCore(newClient);
							return;
						}

						DownloadAddonRes result = addon.Update();
						if (result != DownloadAddonRes.Successful) errors.Add(addon);

						filesCount++;

						newClient.DownloadStateHandler(StateType.DownloadClient, new ProgressHandlerArguments()
						{
							Stage = 1,
							StagesCount = 1,
							TotalFilesCount = totalAddonsCount,
							FilesCount = filesCount,
							Procents = (int)(((double)filesCount / totalAddonsCount) * 100)
						});
					}

					importData.CancelToken.ThrowIfCancellationRequested();
					if (errors.Count > 0) getUncopiedAddons(errors);

				}
				catch (OperationCanceledException) when (importData.CancelToken.IsCancellationRequested)
				{
					initRes = InstanceInit.IsCancelled;
					newClient.State = StateType.DownloadInCancellation;
					DeleteFromLibraryCore(newClient);
				}
				catch (Exception ex)
				{
					// Частичная копия остаётся на диске, но не считается установленной.
					initRes = InstanceInit.MoveFilesError;
					Runtime.DebugWrite("Не удалось скопировать сборку " + client.LocalId + ": " + ex);
				}
				finally
				{
					// Исходная сборка больше не используется рабочим потоком.
					client.EndOperation();
					SaveInstalledInstancesList();
					newClient.State = StateType.Default;
					importData.ResultHandler(new ClientInitResult(initRes));
				}

			}).Start();

			return newClient;
		}

		/// <summary>
		/// Копирует файлы сборки, не подменяя манифест новой сборки.
		/// Ошибки файловой системы и отмена передаются вызывающему коду.
		/// </summary>
		internal static void CopyInstanceFiles(string from, string to, bool changeVersion, CancellationToken cancelToken)
		{
			from = Path.GetFullPath(from).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;

			foreach (string directory in Directory.GetDirectories(from, "*", SearchOption.AllDirectories))
			{
				cancelToken.ThrowIfCancellationRequested();
				Directory.CreateDirectory(Path.Combine(to, directory.Substring(from.Length)));
			}

			foreach (string source in Directory.GetFiles(from, "*.*", SearchOption.AllDirectories))
			{
				cancelToken.ThrowIfCancellationRequested();
				string fileName = Path.GetFileName(source);
				if (fileName == DataFilesManager.MANIFEST_FILE || fileName == DataFilesManager.MANIFEST_FILE_OLD ||
					fileName == InstanceRegistrationFile)
					continue;

				string relativePath = source.Substring(from.Length);
				if (changeVersion)
				{
					string firstSegment = relativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
					if (string.Equals(firstSegment, AddonsUtils.GetFolderName(AddonType.Mods), StringComparison.OrdinalIgnoreCase) ||
						string.Equals(firstSegment, AddonsUtils.GetFolderName(AddonType.Resourcepacks), StringComparison.OrdinalIgnoreCase) ||
						string.Equals(firstSegment, AddonsUtils.GetFolderName(AddonType.Shaders), StringComparison.OrdinalIgnoreCase) ||
						fileName == DataFilesManager.INSTANCE_PLATFORM_DATA_FILE ||
						fileName == DataFilesManager.INSTANCE_PLATFORM_DATA_FILE_OLD)
						continue;
				}

				File.Copy(source, Path.Combine(to, relativePath), true);
			}

			cancelToken.ThrowIfCancellationRequested();
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static bool ForbiddenIsCharsExists(string str)
		{
			str = str.Replace("_", "").Replace("[", "").Replace("]", "").Replace("{", "").Replace("}", "").Replace(" ", "").Replace(".", "").Replace("(", "").Replace(")", "");
			return Regex.IsMatch(str, @"[^a-zA-Z0-9]");
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private IInstanceSource CreateSourceFactory(InstanceSource type)
		{
			switch (type)
			{
				case InstanceSource.Local:
					return new LocalSource(_services);
				case InstanceSource.Nightworld:
					return new NightWorldSource(_services);
				case InstanceSource.Curseforge:
					return new CurseforgeSource(_services);
				case InstanceSource.Modrinth:
					return new ModrinthSource(_services);
				case InstanceSource.FreeSource:
					return new FreeSource();
				default:
					{
						Runtime.DebugWrite("CreateSourceFactory error. type: " + type);
						return new LocalSource(_services);
					}
			}
		}


	}
}
