using SmaHo_C_IDE.ViewModels;
using System.Windows;
using System.Windows.Controls;

namespace SmaHo_C_IDE.Views.Controls
{
    /// <summary>
    /// Leiste am unteren Fensterrand mit Fortschritt und Ergebnis beim Lesen der Steuerung. DataContext ist ein
    /// <see cref="ControllerReadViewModel"/>.
    /// </summary>
    public partial class ControllerReadPanel : UserControl
    {
        /// <summary>Das gelesene Abbild soll in eine Datei.</summary>
        public event Action? SaveRequested;

        /// <summary>Das gelesene Abbild soll als Projekt geöffnet werden.</summary>
        public event Action? OpenRequested;

        public ControllerReadPanel()
        {
            InitializeComponent();
        }

        private ControllerReadViewModel ViewModel => (ControllerReadViewModel)DataContext;

        private void CancelButton_Click(object sender, RoutedEventArgs e) => ViewModel.Cancel();

        private void CloseButton_Click(object sender, RoutedEventArgs e) => ViewModel.Close();

        private void SaveButton_Click(object sender, RoutedEventArgs e) => SaveRequested?.Invoke();

        private void OpenButton_Click(object sender, RoutedEventArgs e) => OpenRequested?.Invoke();
    }
}
