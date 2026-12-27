using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SmaHo_C_IDE.ViewModels.Settings
{
    /// <summary>Änderungsmeldungen für alle Einstellungs-ViewModels.</summary>
    public abstract class SettingsViewModelBase : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        protected bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
                return false;

            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }
    }
}
