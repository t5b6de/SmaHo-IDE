namespace SmaHo_C_IDE.ViewModels.Settings
{
    /// <summary>
    /// Basis für den Inhalt des Einstellungsdialogs von Gattern, Texten und Rahmen.
    /// Arbeitet auf einer Kopie der Modellwerte: Abbrechen verwirft sie, erst <see cref="Apply"/>
    /// schreibt sie ins Modell.
    /// Die Ansicht wird über ein <c>DataTemplate</c> im <c>GateSettingsDialog</c> zugeordnet.
    /// </summary>
    public abstract class GateSettingsViewModelBase : SettingsViewModelBase
    {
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
    }
}
