using System.Windows.Controls;

namespace SmaHo_C_IDE.Views.Dialogs
{
    /// <summary>
    /// Titel, seine Lage und Farbe eines Rahmens (Inhalt des <see cref="GateSettingsDialog"/>).
    /// </summary>
    public partial class FrameSettingsView : UserControl
    {
        public FrameSettingsView()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                TitleBox.Focus();
                TitleBox.SelectAll();
            };
        }
    }
}
