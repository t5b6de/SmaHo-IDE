using System.Windows.Controls;

namespace SmaHo_C_IDE.Views.Dialogs
{
    /// <summary>
    /// Einstellungsansicht für einen Signal-Eingang (Inhalt des <see cref="GateSettingsDialog"/>).
    /// </summary>
    public partial class SignalTargetSettingsView : UserControl
    {
        public SignalTargetSettingsView()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                // Den gewählten Eintrag fokussieren, sonst beginnen die Pfeiltasten wieder am Listenanfang
                if (SignalList.SelectedItem != null)
                {
                    SignalList.ScrollIntoView(SignalList.SelectedItem);
                    SignalList.UpdateLayout();
                }

                if (SignalList.ItemContainerGenerator.ContainerFromItem(SignalList.SelectedItem) is ListBoxItem item)
                    item.Focus();
                else
                    SignalList.Focus();
            };
        }
    }
}
