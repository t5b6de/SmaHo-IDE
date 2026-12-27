using Microsoft.Win32;
using SmaHo_C_IDE.ViewModels;
using System.ComponentModel;
using System.Windows;

namespace SmaHo_C_IDE.Views.Dialogs
{
    /// <summary>Drucken und PDF-Export mit gemeinsamer Vorschau. Schließt sich nach erfolgreicher Ausgabe selbst.</summary>
    public partial class PrintPreviewDialog : Window
    {
        private readonly PrintViewModel _print;
        private bool _isClosed;

        /// <summary>Fragt nach der PDF-Datei; null = abgebrochen. In Tests ersetzbar.</summary>
        internal Func<string?> ChoosePdfPath { get; set; }

        public PrintPreviewDialog(PrintViewModel print)
        {
            InitializeComponent();
            DataContext = _print = print;
            ChoosePdfPath = AskForPdfPath;
            Loaded += async (_, _) => await _print.LoadAsync();
        }

        /// <summary>Öffnet den Dialog modal.</summary>
        public static void ShowFor(PrintViewModel print, Window? owner) => new PrintPreviewDialog(print) { Owner = owner }.ShowDialog();

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if (e.Cancel)
                return;

            _isClosed = true;
            _print.Cancel();
        }

        private async void ExecuteButton_Click(object sender, RoutedEventArgs e)
        {
            string? path = null;
            if (!_print.IsForPrinter && (path = ChoosePdfPath()) == null)
                return;

            if (await _print.ExecuteAsync(path) && !_isClosed)
                Close();
        }

        private string? AskForPdfPath()
        {
            var dialog = new SaveFileDialog { Filter = "PDF-Datei (*.pdf)|*.pdf", DefaultExt = ".pdf", FileName = _print.ProjectName };
            return dialog.ShowDialog(this) == true ? dialog.FileName : null;
        }

        private void PreviousButton_Click(object sender, RoutedEventArgs e) => _print.ShowPrevious();

        private void NextButton_Click(object sender, RoutedEventArgs e) => _print.ShowNext();
    }
}
