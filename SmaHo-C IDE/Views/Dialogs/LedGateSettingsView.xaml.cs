using System.Windows.Controls;

namespace SmaHo_C_IDE.Views.Dialogs
{
    /// <summary>
    /// Einstellungsansicht für Benutzer-LEDs (Inhalt des <see cref="GateSettingsDialog"/>).
    /// </summary>
    public partial class LedGateSettingsView : UserControl
    {
        public LedGateSettingsView()
        {
            InitializeComponent();
            Loaded += (_, _) => BoardBox.Focus();
        }
    }
}
