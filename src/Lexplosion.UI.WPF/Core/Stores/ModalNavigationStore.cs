using Lexplosion.UI.WPF.Core.Modal;
using Lexplosion.UI.WPF.Mvvm.ViewModels.ModalFactory;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Lexplosion.UI.WPF.Stores
{
    public sealed class ModalNavigationStore
    {
        public event CurrentViewModelChangedEventHandler CurrentViewModelChanged;
        public event Action Opened;
        public event Action Closed;

        private static readonly Dictionary<Type, Func<IModalViewModel>> _modalAbstractFactoriesByType = new();

        public string LatestModal;

        public IModalViewModel SuspendedViewModel { get; private set; }

        private IModalViewModel _currentViewModel;
        public IModalViewModel CurrentViewModel
        {
            get => _currentViewModel; private set
            {
                _currentViewModel = value;
                OnCurrentViewModelChanged();
            }
        }

        public void Open(IModalViewModel viewModel)
        {
            if (viewModel == null)
                throw new ArgumentNullException(nameof(viewModel));

            if (ReferenceEquals(CurrentViewModel, viewModel))
                return;

            if (CurrentViewModel != null)
                CurrentViewModel.CloseCommandExecutedEvent -= CloseInternal;

            LatestModal = viewModel.ToString().Split('.').LastOrDefault();
            viewModel.CloseCommandExecutedEvent += CloseInternal;
            CurrentViewModel = viewModel;
            if (ReferenceEquals(CurrentViewModel, viewModel))
                Opened?.Invoke();
        }

        /// <summary>
        /// Hides the current modal without closing it or discarding its state.
        /// </summary>
        public bool Suspend(IModalViewModel viewModel)
        {
            if (SuspendedViewModel != null || !ReferenceEquals(CurrentViewModel, viewModel) || viewModel == null)
                return false;

            SuspendedViewModel = viewModel;
            viewModel.CloseCommandExecutedEvent -= CloseInternal;
            CurrentViewModel = null;
            Closed?.Invoke();
            return true;
        }

        /// <summary>
        /// Restores a suspended modal once any intervening modal has been closed.
        /// </summary>
        public bool Resume()
        {
            if (CurrentViewModel != null || SuspendedViewModel == null)
                return false;

            var viewModel = SuspendedViewModel;
            SuspendedViewModel = null;
            Open(viewModel);
            return true;
        }

        public void RegisterAbstractFactory(Type type, ModalFactoryBase factory) 
        {
            if (_modalAbstractFactoriesByType.ContainsKey(type))
                throw new ArgumentException($"{type.ToString()} уже существует в словаре абстрактных фабрик модального окна");

            _modalAbstractFactoriesByType.Add(type, factory.Create);
        }

        public void RegisterAbstractFactory(Type type, Func<IModalViewModel> factory)
        {
            if (_modalAbstractFactoriesByType.ContainsKey(type))
                throw new ArgumentException($"{type.ToString()} уже существует в словаре абстрактных фабрик модального окна");

            _modalAbstractFactoriesByType.Add(type, factory);
        }

        public void OpenModalPageByType(Type type) 
        {
            if (!_modalAbstractFactoriesByType.ContainsKey(type))
                throw new ArgumentException($"{type.ToString()} не существует в словаре абстрактных фабрик модального окна");

            Open(_modalAbstractFactoriesByType[type]?.Invoke());
        }

        public void Close()
        {
            if (CurrentViewModel == null) 
            {
                return;
            }

            CurrentViewModel.CloseCommandExecutedEvent -= CloseInternal;
            var tmpVM = CurrentViewModel;
            CurrentViewModel = null;
            tmpVM.ExecuteClosedEvent();
            Closed?.Invoke();
        }

        private void CloseInternal(object obj) 
        {
            Close();
        }

        private void OnCurrentViewModelChanged()
        {
            Runtime.DebugWrite("TESLTLKTSEKLTETKS");
            CurrentViewModelChanged?.Invoke();
        }
    }
}
