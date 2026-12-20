using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SmaHo_C_IDE.ViewModels.Settings
{
    /// <summary>
    /// Basis für den Inhalt eines Gatter-Einstellungsdialogs.
    /// Arbeitet auf einer Kopie der Modellwerte: Abbrechen verwirft sie, erst <see cref="Apply"/>
    /// schreibt sie ins Modell (zentraler Punkt für ein späteres Undo/Redo-Kommando).
    /// Die Ansicht wird über ein <c>DataTemplate</c> im <c>GateSettingsDialog</c> zugeordnet.
    /// </summary>
    public abstract class GateSettingsViewModelBase : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>
        /// Fenstertitel des Dialogs.
        /// </summary>
        public abstract string Title { get; }

        /// <summary>
        /// Prüft die eingegebenen Werte.
        /// </summary>
        /// <returns>Fehlermeldung für den Benutzer oder <c>null</c>, wenn alles gültig ist.</returns>
        public abstract string? Validate();

        /// <summary>
        /// Überträgt die (gültigen) Werte ins Modell. Wird nur nach erfolgreichem <see cref="Validate"/> aufgerufen.
        /// </summary>
        public abstract void Apply();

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
