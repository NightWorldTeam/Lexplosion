using Lexplosion.Logic.Management.Import;
using Lexplosion.Logic.Management.Instances;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Core.Objects;
using Lexplosion.UI.WPF.Core.ViewModel;
using Lexplosion.UI.WPF.Mvvm.Models.Mvvm.InstanceModel;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Lexplosion.UI.WPF.Mvvm.Models.InstanceControllers
{
    public sealed class LibraryController : ObservableObject, ILibraryInstanceController
    {
        public event Action<InstanceModelBase> InstanceAdded;
        public event Action<InstanceModelBase> InstanceRemoved;


        private readonly AppCore _appCore;
        private readonly Action<InstanceClient> _exportFunc;
        private readonly Action<InstanceModelBase> _setRunningGame;
        private readonly Func<InstanceClient, InstanceModelBase> _getInstanceModelByInstanceClient;
        private readonly Action<InstanceModelBase> _addInstanceModel;
        private readonly ClientsManager _clientsManager;

        private ObservableCollection<InstanceModelBase> _instances = new();
        private ObservableCollection<InstancesGroup> _groups = new();


        #region Properties


        /// <summary>
        /// Сборки выбранной группы
        /// </summary>
        public IReadOnlyCollection<InstanceModelBase> Instances { get => _instances; }
        /// <summary>
        /// Выбранная группа
        /// </summary>
        private InstancesGroup _selectedGroup;
        public InstancesGroup SelectedGroup
        {
            get => _selectedGroup; set
            {
                //if (_selectedGroup != null) 
                //{
                //    _selectedGroup.NewInstanceAdded -= OnNewInstanceAddedToGroup;
                //}

                _selectedGroup = value;
                //_selectedGroup.NewInstanceAdded += OnNewInstanceAddedToGroup;
            }
        }
        /// <summary>
        /// Группы сборок
        /// </summary>
        public IReadOnlyCollection<InstancesGroup> InstancesGroups { get => _groups; }


        #endregion Properties


        #region Constructors


        public LibraryController(AppCore appCore, ClientsManager clientsManager, Action<InstanceClient> export, Action<InstanceModelBase> setRunningGame, 
            Func<InstanceClient, InstanceModelBase> getInstanceModelByInstanceClient, Action<InstanceModelBase> addInstanceModel)
        {
            _appCore = appCore;
            _clientsManager = clientsManager;
            _groups = new(_clientsManager.GetExistsGroups());
            _exportFunc = export;
            _setRunningGame = setRunningGame;
            
            _getInstanceModelByInstanceClient = getInstanceModelByInstanceClient;
            _addInstanceModel = addInstanceModel;

            InstanceModelBase.GlobalAddedToLibrary += (im) => Add(im);
            // Удаление карточек определяется изменениями выбранной группы, а не глобальным событием.
        }


        #endregion Constructors


        #region Public Methods


        public void Add(InstanceModelBase instanceModelBase, [CallerMemberName] string member = "")
        {
            _appCore.UiDispatcher.Invoke(() =>
            {
                if (_instances.Any(instance => instance.CheckInstanceClient(instanceModelBase.InstanceClient)))
                    return;

                Runtime.DebugWrite(instanceModelBase.Id, color: ConsoleColor.Red);
                _instances.Add(instanceModelBase);
                InstanceAdded?.Invoke(instanceModelBase);
                OnPropertyChanged(nameof(Instances));
            });
        }

        /// <summary>
        /// Добавляет сборку используется только при раздаче.
        /// Может получать instanceclient для которого существует уже созданных экземлпяр instancemodel,
        /// что будет создавать дубликаты например в уведомлениях.
        /// </summary>
        public InstanceModelBase? Add(InstanceClient instanceClient, [CallerMemberName] string member = "")
        {
            InstanceModelBase? instanceModelBase = _getInstanceModelByInstanceClient(instanceClient);

            if (instanceModelBase != null) 
            {
                instanceModelBase.UpdateInstancesGroup(SelectedGroup);
            }

            _appCore.UiDispatcher.Invoke(() =>
            {
                if (instanceModelBase == null)
                {
                    var args = new InstanceModelArgs(_appCore, instanceClient, _exportFunc, _setRunningGame, addToLibrary: (ic, id) => Add(ic, id), group: SelectedGroup);
                    instanceModelBase = new InstanceModelBase(args);
                    _addInstanceModel(instanceModelBase);
                }
                Add(instanceModelBase);
            });

            return instanceModelBase;
        }

        /// <summary>
        /// Добавляет сборку используется только при раздаче.
        /// Следовательно, добавляется всегда единственный экземпляр без существующих копий
        /// </summary>
        public InstanceModelBase? Add(InstanceClient instanceClient, InstanceDistribution instanceDistribution, [CallerMemberName] string member = "")
        {
            InstanceModelBase? instanceModelBase = null;
            _appCore.UiDispatcher.Invoke(() =>
            {
                var args = new InstanceModelArgs(_appCore, instanceClient, _exportFunc, _setRunningGame, instanceDistribution, addToLibrary: (ic, id) => Add(ic, id), group: SelectedGroup);
                instanceModelBase = new InstanceModelBase(args);
                Add(instanceModelBase);
            });

            return instanceModelBase;
        }

        /// <summary>
        /// Добавляет сборку используется только в случае наличия ImportData (импорт, копирование).
        /// Следовательно, добавляется всегда единственный экземпляр без существующих копий
        /// </summary>
        public InstanceModelBase? Add(InstanceClient instanceClient, ImportData? importData)
        {
            InstanceModelBase? instanceModelBase = null;
            _appCore.UiDispatcher.Invoke(() =>
            {
                instanceModelBase = _getInstanceModelByInstanceClient(instanceClient);
                if (instanceModelBase == null)
                {
                    var args = new InstanceModelArgs(_appCore, instanceClient, _exportFunc, _setRunningGame, addToLibrary: (ic, id) => Add(ic, id), importData: importData, group: SelectedGroup);
                    instanceModelBase = new InstanceModelBase(args);
                    _addInstanceModel(instanceModelBase);
                }

                Add(instanceModelBase);
            });

            return instanceModelBase;
        }

        public void Remove(InstanceClient instanceClient)
        {
            _appCore.UiDispatcher.Invoke(() =>
            {
                var instance = _instances.FirstOrDefault(item => item.CheckInstanceClient(instanceClient));
                if (instance != null)
                    Remove(instance);
            });
        }

        public void Remove(InstanceModelBase instanceModelBase)
        {
            _appCore.UiDispatcher.Invoke(() => Remove(instanceModelBase, SelectedGroup, false));
        }

        private void Remove(InstanceModelBase instance, InstancesGroup group, bool removedFromGroup)
        {
            Runtime.TaskRun(() =>
            {
                // Сохраняем анимацию, но не удаляем карточку из другой группы или после повторного добавления.
                Thread.Sleep(320);
                _appCore.UiDispatcher.Invoke(() =>
                {
                    if (!ReferenceEquals(SelectedGroup, group))
                        return;

                    if (removedFromGroup && group.Clients.Contains(instance.InstanceClient))
                        return;

                    if (_instances.Remove(instance))
                        InstanceRemoved?.Invoke(instance);
                });
            });
        }

        private void OnSelectedGroupCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action != NotifyCollectionChangedAction.Remove && e.Action != NotifyCollectionChangedAction.Move)
                return;

            _appCore.UiDispatcher.Post(() =>
            {
                var group = SelectedGroup;
                if (group == null || !ReferenceEquals(sender, group.Clients))
                    return;

                var client = (InstanceClient)e.OldItems[0];
                var instance = _instances.FirstOrDefault(item => item.CheckInstanceClient(client));
                if (instance == null)
                    return;

                if (e.Action == NotifyCollectionChangedAction.Remove)
                {
                    Remove(instance, group, true);
                }
                else
                {
                    // Пока событие ожидало UI-поток, позиция могла снова измениться.
                    int newIndex = ((IList<InstanceClient>)group.Clients).IndexOf(client);
                    if (newIndex >= 0)
                        _instances.Move(_instances.IndexOf(instance), Math.Min(newIndex, _instances.Count - 1));
                }
            });
        }

        public void Clear()
        {
            _instances.Clear();
        }


        public InstanceModelBase? Get(InstanceClient instanceClient)
        {
            if (instanceClient == null)
                return null;

            return _instances.FirstOrDefault(i => i.Equals(instanceClient));
        }

        public void GroupItemsChanged(InstanceClient client)
        {
            // Не блокируем изменение группы и даём вызову импорта создать модель с ImportData.
            _appCore.UiDispatcher.Post(() =>
            {
                if (SelectedGroup != null && SelectedGroup.Clients.Contains(client) &&
                    !_instances.Any(instance => instance.CheckInstanceClient(client)))
                {
                    Add(client);
                }
            });
        }

        public void SelectGroup(InstancesGroup instancesGroup)
        {
            if (SelectedGroup != null)
            {
                SelectedGroup.NewInstanceAdded -= GroupItemsChanged;
                if (SelectedGroup.Clients is INotifyCollectionChanged previousCollection)
                    previousCollection.CollectionChanged -= OnSelectedGroupCollectionChanged;

                SelectedGroup.IsSelected = false;
            }

            SelectedGroup = instancesGroup;
            SelectedGroup.IsSelected = true;
            SelectedGroup.NewInstanceAdded += GroupItemsChanged;
            if (SelectedGroup.Clients is INotifyCollectionChanged currentCollection)
                currentCollection.CollectionChanged += OnSelectedGroupCollectionChanged;

            _instances.Clear();

            foreach (var ic in SelectedGroup.Clients)
            {
                var im = _getInstanceModelByInstanceClient(ic); 
                if (im == null)
                {
                    Add(ic);
                }
                else
                {
                    im.UpdateInstancesGroup(instancesGroup);
                    Add(im);
                }
            }

            OnPropertyChanged(nameof(SelectedGroup));
            OnPropertyChanged(nameof(Instances));
        }

        public void AddGroup(InstancesGroup instancesGroup)
        {
            _groups.Add(instancesGroup);
        }

        public void RemoveGroup(InstancesGroup instancesGroup)
        {
            _groups.Remove(instancesGroup);
            _clientsManager.DeleteGroup(instancesGroup);
        }


        #endregion Public Methods
    }
}
