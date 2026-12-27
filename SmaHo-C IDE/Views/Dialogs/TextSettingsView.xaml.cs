using System.Windows.Controls;

namespace SmaHo_C_IDE.Views.Dialogs
{
    /// <summary>
    /// Eigenschaften eines freien Textes (Inhalt des <see cref="GateSettingsDialog"/>).
    /// </summary>
    public partial class TextSettingsView : UserControl
    {
        public TextSettingsView()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                InputBox.Focus();
                InputBox.SelectAll();
            };
        }
    }
}
