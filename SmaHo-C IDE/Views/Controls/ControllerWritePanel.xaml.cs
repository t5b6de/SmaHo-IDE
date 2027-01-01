using SmaHo_C_IDE.ViewModels;
using System.Windows;
using System.Windows.Controls;

namespace SmaHo_C_IDE.Views.Controls
{
    /// <summary>
    /// Leiste am unteren Fensterrand mit Rückfrage, Fortschritt und Ergebnis beim Übertragen an die Steuerung. DataContext ist
    /// ein <see cref="ControllerWriteViewModel"/>.
    /// </summary>
    public partial class ControllerWritePanel : UserControl
    {
        /// <summary>Die gescheiterte Übertragung soll wiederholt werden.</summary>
        public event Action? RetryRequested;

        public ControllerWritePanel()
        {
            InitializeComponent();
        }

        private ControllerWriteViewModel ViewModel => (ControllerWriteViewModel)DataContext;

        private void ConfirmButton_Click(object sender, RoutedEventArgs e) => ViewModel.Confirm();

        private void CancelButton_Click(object sender, RoutedEventArgs e) => ViewModel.Cancel();

        private void RetryButton_Click(object sender, RoutedEventArgs e) => RetryRequested?.Invoke();

        private void CloseButton_Click(object sender, RoutedEventArgs e) => ViewModel.Close();
    }
}
