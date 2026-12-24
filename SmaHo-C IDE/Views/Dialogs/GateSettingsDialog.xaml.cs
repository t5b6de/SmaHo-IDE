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
        /// Öffnet den Einstellungsdialog modal. Das Übernehmen der Werte ist Sache des Aufrufers.
        /// </summary>
        /// <returns>true, wenn der Dialog mit gültigen Werten bestätigt wurde.</returns>
        public static bool ShowFor(GateSettingsViewModelBase settings, Window? owner)
        {
            return new GateSettingsDialog(settings) { Owner = owner }.ShowDialog() == true;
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
