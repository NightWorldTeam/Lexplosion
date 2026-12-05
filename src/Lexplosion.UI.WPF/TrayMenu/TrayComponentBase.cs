using Lexplosion.UI.WPF.Core.ViewModel;
using System;

namespace Lexplosion.UI.WPF.TrayMenu
{
    public abstract class TrayComponentBase : ObservableObject, IComparable
    {
        public int Id { get; }

        private bool _isEnabled;
        public bool IsEnabled
        {
            get => _isEnabled; set
            {
                _isEnabled = value;
                OnPropertyChanged();
            }
        }

        protected TrayComponentBase(int id)
        {
            Id = id;
        }

        public int CompareTo(object obj)
        {
            return ((int)obj).CompareTo(Id);
        }
    }
}
