using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.ViewModels.Settings;
using System.Windows;

namespace SmaHo_C_IDE.Views.Dialogs
{
    /// <summary>
    /// Gemeinsamer Dialograhmen (OK/Abbrechen, Fehleranzeige) für alle Gatter-Einstellungen.
    /// Der gatterspezifische Inhalt wird über ein DataTemplate für das jeweilige
    /// <see cref="GateSettingsViewModelBase"/> eingesetzt.
    /// </summary>
    public partial class GateSettingsDialog : Window
    {
        private readonly GateSettingsViewModelBase _settings;

        public GateSettingsDialog(GateSettingsViewModelBase settings)
        {
            InitializeComponent();
            _settings = settings;
            DataContext = settings;
            Title = settings.Title;
        }

        /// <summary>
        /// Öffnet den Einstellungsdialog eines Gatters modal und übernimmt die Werte bei OK.
        /// </summary>
        /// <returns>true, wenn Einstellungen übernommen wurden.</returns>
        public static bool ShowFor(LogicGateBaseViewModel gate, Window? owner)
        {
            var settings = gate.CreateSettingsViewModel();
            if (settings == null)
                return false;

            var dialog = new GateSettingsDialog(settings) { Owner = owner };
            if (dialog.ShowDialog() != true)
                return false;

            settings.Apply();
            gate.NotifySettingsApplied();
            return true;
        }

        private void OkButton_Click(object sender, RoutedEventArgs e)
        {
            string? error = _settings.Validate();
            if (error != null)
            {
                ErrorText.Text = error;
                ErrorText.Visibility = Visibility.Visible;
                return;
            }

            DialogResult = true;
        }
    }
}
