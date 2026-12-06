using Lexplosion.UI.WPF.Core;
using System;

namespace Lexplosion.UI.WPF.Stores
{
    public sealed class NavigationStore : INavigationStore
    {
        public event CurrentViewModelChangedEventHandler CurrentViewModelChanged;

        private ViewModelBase _currentViewModel;
        public ViewModelBase CurrentViewModel
        {
            get => _currentViewModel; set
            {
                if (ReferenceEquals(_currentViewModel, value))
                    return;

                var previous = _currentViewModel;
                _currentViewModel = value;
                try
                {
                    CurrentViewModelChanged?.Invoke();
                }
                finally
                {
                    (previous as IDisposable)?.Dispose();
                }
            }
        }

    }
}
