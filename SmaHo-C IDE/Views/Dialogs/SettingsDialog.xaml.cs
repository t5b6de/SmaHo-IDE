using SmaHo_C_IDE.ViewModels.Settings;
using System.Windows;

namespace SmaHo_C_IDE.Views.Dialogs
{
    /// <summary>
    /// Einstellungen des Programms und des offenen Projekts. Einstellungen einzelner Gatter stehen im
    /// <see cref="GateSettingsDialog"/>.
    /// </summary>
    public partial class SettingsDialog : Window
    {
        public SettingsDialog(SettingsDialogViewModel settings)
        {
            InitializeComponent();
            DataContext = settings;
        }

        /// <summary>Öffnet den Dialog modal. Das Übernehmen der Werte ist Sache des Aufrufers.</summary>
        /// <returns>true, wenn der Dialog mit OK bestätigt wurde.</returns>
        public static bool ShowFor(SettingsDialogViewModel settings, Window? owner) =>
            new SettingsDialog(settings) { Owner = owner }.ShowDialog() == true;

        private void OkButton_Click(object sender, RoutedEventArgs e) => DialogResult = true;
    }
}
