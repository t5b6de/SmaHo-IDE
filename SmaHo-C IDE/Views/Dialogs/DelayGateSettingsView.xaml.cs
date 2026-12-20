using System.Windows;
using System.Windows.Controls;

namespace SmaHo_C_IDE.Views.Dialogs
{
    /// <summary>
    /// Einstellungsansicht für Verzögerungsglieder (Inhalt des <see cref="GateSettingsDialog"/>).
    /// </summary>
    public partial class DelayGateSettingsView : UserControl
    {
        public DelayGateSettingsView()
        {
            InitializeComponent();
            Loaded += OnLoaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            Time1Box.Focus();
            Time1Box.SelectAll();
        }
    }
}
