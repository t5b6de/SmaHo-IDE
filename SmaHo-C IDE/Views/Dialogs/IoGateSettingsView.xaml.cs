using System.Windows.Controls;

namespace SmaHo_C_IDE.Views.Dialogs
{
    /// <summary>
    /// Einstellungsansicht für Ein-/Ausgänge (Inhalt des <see cref="GateSettingsDialog"/>).
    /// </summary>
    public partial class IoGateSettingsView : UserControl
    {
        public IoGateSettingsView()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                NameBox.Focus();
                NameBox.SelectAll();
            };
        }
    }
}
