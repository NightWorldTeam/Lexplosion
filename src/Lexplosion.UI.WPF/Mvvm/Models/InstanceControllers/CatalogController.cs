using Lexplosion.Logic.Management.Instances;
using Lexplosion.UI.WPF.Core;
using Lexplosion.UI.WPF.Mvvm.Models.Mvvm.InstanceModel;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Lexplosion.UI.WPF.Mvvm.Models.InstanceControllers
{
    public sealed class CatalogController : IInstanceController
    {
        public event Action<InstanceModelBase> InstanceAdded;
        public event Action<InstanceModelBase> InstanceRemoved;

        private readonly AppCore _appCore;
        private readonly Action<InstanceClient> _exportFunc;
        private readonly Action<InstanceModelBase> _setRunningGame;
        private readonly Func<InstanceClient, InstanceModelBase> _getInstanceModelByInstanceClient;
        private readonly Action<InstanceModelBase> _addInstanceModel;
        private BulkObservableCollection<InstanceModelBase> _instances = new BulkObservableCollection<InstanceModelBase>();


        #region Properties


        public IReadOnlyCollection<InstanceModelBase> Instances { get => _instances; }


        #endregion Properties


        #region Constructors


        public CatalogController(AppCore appCore, Action<InstanceClient> exportFunc, Action<InstanceModelBase> setRunningGame, Func<InstanceClient, InstanceModelBase> getInstanceModelByInstanceClient, Action<InstanceModelBase> addInstanceModel)
        {
            _appCore = appCore;

            //InstanceModelBase.GlobalAddedToLibrary += Add;
            // Лол, а зачем удалять из каталога?
            //InstanceModelBase.GlobalDeletedEvent += Remove;

            _exportFunc = exportFunc;
            _setRunningGame = setRunningGame;
            _getInstanceModelByInstanceClient = getInstanceModelByInstanceClient;
            _addInstanceModel = addInstanceModel;
        }


        #endregion Constructors


        #region Public Methods


        public void Add(InstanceModelBase instanceModelBase, [CallerMemberName] string member = "")
        {
            Runtime.DebugWrite($"{member} {instanceModelBase.Name}");
            _appCore.UiDispatcher.Invoke(() =>
            {
                _instances.Add(instanceModelBase);
            });
        }

        public InstanceModelBase? Add(InstanceClient instanceClient, [CallerMemberName] string member = "")
        {
            InstanceModelBase? instanceModelBase = null;

            _appCore.UiDispatcher.Invoke(() =>
            {
                instanceModelBase = _getInstanceModelByInstanceClient(instanceClient);
                if (instanceModelBase == null) 
                {
                    var args = new InstanceModelArgs(_appCore, instanceClient, _exportFunc, _setRunningGame, group: null, instanceLocation: InstanceLocation.Catalog);
                    instanceModelBase = new InstanceModelBase(args);
                    _addInstanceModel(instanceModelBase);
                }
                _instances.Add(instanceModelBase);
            });

            return instanceModelBase;
        }

        public void ReplaceAll(IEnumerable<InstanceClient> clients)
        {
            if (!_appCore.UiDispatcher.CheckAccess())
                throw new InvalidOperationException("Catalog collection must be updated on the UI thread.");

            var models = new List<InstanceModelBase>();
            foreach (var instanceClient in clients)
            {
                var model = _getInstanceModelByInstanceClient(instanceClient);
                if (model == null)
                {
                    var args = new InstanceModelArgs(_appCore, instanceClient, _exportFunc,
                        _setRunningGame, group: null, instanceLocation: InstanceLocation.Catalog);
                    model = new InstanceModelBase(args);
                    _addInstanceModel(model);
                }

                models.Add(model);
            }

            // One Reset replaces a Clear followed by an Add for each result.
            _instances.ReplaceAll(models);
        }

        public void Remove(InstanceClient instanceClient)
        {
            var i = Instances.Where(i => i.CheckInstanceClient(instanceClient)).ToArray()[0];
            Remove(i);
        }

        public void Remove(InstanceModelBase instanceModelBase)
        {
            Runtime.TaskRun(() =>
            {
                // задержка, чтобы успела анимация проиграть, так или иначе сборка удалена, далее только "визуальная часть".
                Thread.Sleep(320);
                _appCore.UiDispatcher.Invoke(() =>
                {
                    if (_instances.Contains(instanceModelBase))
                    {
                        _instances.Remove(instanceModelBase);
                    }
                });
            });
        }

        public void Clear()
        {
            _appCore.UiDispatcher.Invoke(() => { 
                _instances.Clear();
            });
        }


        #endregion Public Methods
    }
}
