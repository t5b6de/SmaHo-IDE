using System.Windows;
using System.Windows.Input;

namespace SmaHo_C_IDE.Views.Dialogs
{
    /// <summary>Kurze Bedienungshilfe, die neben der Arbeit geöffnet bleiben kann.</summary>
    public partial class HelpWindow : Window
    {
        public HelpWindow()
        {
            InitializeComponent();
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
                Close();
        }
    }
}
