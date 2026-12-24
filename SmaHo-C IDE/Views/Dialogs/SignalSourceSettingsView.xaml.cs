using System.Windows.Controls;

namespace SmaHo_C_IDE.Views.Dialogs
{
    /// <summary>
    /// Einstellungsansicht für einen Signal-Ausgang (Inhalt des <see cref="GateSettingsDialog"/>).
    /// </summary>
    public partial class SignalSourceSettingsView : UserControl
    {
        public SignalSourceSettingsView()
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
