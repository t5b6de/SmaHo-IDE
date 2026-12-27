using Microsoft.Win32;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Printing;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.ViewModels.Settings;
using SmaHo_C_IDE.Views.Dialogs;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;

namespace SmaHo_C_IDE
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private const int WM_MOUSEHWHEEL = 0x020E;

        private const string cProjectFileFilter = "SmaHo-Projekt (*.smaho)|*.smaho|Alle Dateien (*.*)|*.*";

        /// <summary>Eigenes Format, damit andere Programme das Gezogene nicht als Text annehmen.</summary>
        private const string cGateDragFormat = "SmaHo-C IDE Gattertyp";

        private readonly SchematicEditor _Editor;

        private readonly AppSettingsStore? _settingsStore;

        private readonly IPrintOutput? _printOutput;

        /// <summary>Zeigt den Druckdialog bis zum Schließen. In Tests ersetzbar.</summary>
        internal Action<PrintViewModel> ShowPrintDialog { get; set; }

        /// <summary>Zeigt den Einstellungsdialog. In Tests ersetzbar.</summary>
        internal Func<SettingsDialogViewModel, bool> ShowSettingsDialog { get; set; }

        /// <summary>Führt das Ziehen aus der Gatter-Leiste aus und kehrt nach dem Loslassen zurück. In Tests ersetzbar.</summary>
        internal Action<GatePaletteEntryViewModel> RunDragDrop { get; set; }

        /// <summary>Stellt eine Ja/Nein-Frage, true = Ja. In Tests ersetzbar.</summary>
        internal Func<string, bool> Confirm { get; set; }

        /// <summary>Fenster mit Standardeinstellungen, das keine Einstellungsdatei liest oder schreibt und nicht druckt.</summary>
        public MainWindow()
            : this(null)
        {
        }

        /// <param name="settingsStore">Einstellungsdatei des Benutzers; null = nur Standardwerte, nichts speichern.</param>
        /// <param name="printOutput">Drucker und PDF-Export; null = nicht möglich.</param>
        public MainWindow(AppSettingsStore? settingsStore, IPrintOutput? printOutput = null)
        {
            InitializeComponent();
            _settingsStore = settingsStore;
            _printOutput = printOutput;
            ShowPrintDialog = print => PrintPreviewDialog.ShowFor(print, this);
            ShowSettingsDialog = settings => SettingsDialog.ShowFor(settings, this);
            RunDragDrop = entry => DragDrop.DoDragDrop(PalettePanel, new DataObject(cGateDragFormat, entry.Name), DragDropEffects.Copy);
            Confirm = question =>
                MessageBox.Show(this, question, "SmaHo IDE", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

            bool isDamaged = false;
            _Editor = new SchematicEditor(PagesTabControl, settingsStore?.Load(out isDamaged));
            if (isDamaged)
                _Editor.ShowWarning("Die Programmeinstellungen konnten nicht vollständig gelesen werden, für den Rest gelten die Standardwerte.");

            _Editor.PageDeletionRequested += DeletePage;
            this.DataContext = _Editor;
            BuildGridMenu();

            _Editor.Palette.PropertyChanged += (_, e) =>
            {
                // Die Breite ändert sich beim Ziehen laufend und wird erst beim Loslassen gespeichert
                if (e.PropertyName == nameof(GatePaletteViewModel.IsVisible))
                    SavePaletteSettings();
            };
            foreach (var group in _Editor.Palette.Groups)
            {
                group.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(GatePaletteGroupViewModel.IsExpanded))
                        SavePaletteSettings();
                };
            }
        }

        private void BuildGridMenu()
        {
            foreach (double step in DrawingGrid.AvailableStepsMillimeters)
            {
                var item = new MenuItem { Header = DrawingGrid.GetStepText(step), Tag = step };
                item.Click += (_, _) => _Editor.GridStepMillimeters = step;
                GridMenu.Items.Add(item);
            }

            GridMenu.SubmenuOpened += (_, _) =>
            {
                foreach (MenuItem item in GridMenu.Items)
                    item.IsChecked = item.Tag is double step && step == _Editor.GridStepMillimeters;
            };
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            (PresentationSource.FromVisual(this) as HwndSource)?.AddHook(WndProc);
        }

        /// <summary>WPF kennt kein Ereignis für das waagerechte Mausrad, daher direkt über die Fensternachricht.</summary>
        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_MOUSEHWHEEL)
            {
                int delta = (short)((wParam.ToInt64() >> 16) & 0xFFFF);
                handled = _Editor.HandleHorizontalWheel(delta);
            }

            return IntPtr.Zero;
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if (!e.Cancel && !ConfirmDiscardChanges())
                e.Cancel = true;
        }

        private void NewProject_Click(object sender, RoutedEventArgs e) => NewProject();

        private void OpenProject_Click(object sender, RoutedEventArgs e) => OpenProject();

        private void SaveProject_Click(object sender, RoutedEventArgs e) => SaveProject();

        private void SaveProjectAs_Click(object sender, RoutedEventArgs e) => SaveProjectAs();

        // Close löst OnClosing aus und damit die Nachfrage bei ungespeicherten Änderungen
        private void Exit_Click(object sender, RoutedEventArgs e) => Close();

        private void Print_Click(object sender, RoutedEventArgs e) => Print(PrintTarget.Printer);

        private void ExportPdf_Click(object sender, RoutedEventArgs e) => Print(PrintTarget.Pdf);

        private async void Print(PrintTarget target) => await PrintAsync(target);

        /// <summary>Druckt oder exportiert über den gemeinsamen Dialog. Das Projekt bleibt dabei unverändert.</summary>
        internal async Task PrintAsync(PrintTarget target)
        {
            if (_Editor.CreatePrintSource() is not { } source)
                return;

            var print = new PrintViewModel(source, _Editor.AppSettings.Print, target, _printOutput, DateTime.Now);
            ShowPrintDialog(print);
            if (!print.WasStarted)
                return;

            if (print.Settings != _Editor.AppSettings.Print)
                SaveUsageSettings(s => s with { Print = print.Settings }, "Die Druckoptionen konnten nicht gespeichert werden");

            // Ein Druckauftrag läuft weiter, auch wenn der Dialog schon geschlossen ist
            if (!print.Execution.IsCompleted && print.IsForPrinter)
                _Editor.ShowInfo("Der Druckauftrag wird im Hintergrund übergeben…");
            await print.Execution;

            if (print.ResultText != null)
                _Editor.ShowInfo(print.ResultText);
            else if (print.ErrorText.Length > 0)
                _Editor.ShowWarning(print.ErrorText);
        }

        private void NewProject()
        {
            if (ConfirmDiscardChanges())
                _Editor.NewProject();
        }

        private void OpenProject()
        {
            if (!ConfirmDiscardChanges())
                return;

            var dialog = new OpenFileDialog { Filter = cProjectFileFilter };
            if (dialog.ShowDialog(this) == true)
                TryFileAction("Das Projekt konnte nicht geöffnet werden.", () => _Editor.OpenProject(dialog.FileName));
        }

        private bool SaveProject()
        {
            return _Editor.ProjectPath is string path ? SaveProjectTo(path) : SaveProjectAs();
        }

        private bool SaveProjectAs()
        {
            var dialog = new SaveFileDialog
            {
                Filter = cProjectFileFilter,
                DefaultExt = ProjectSerializer.FileExtension,
                FileName = _Editor.ProjectName
            };
            return dialog.ShowDialog(this) == true && SaveProjectTo(dialog.FileName);
        }

        private bool SaveProjectTo(string path)
        {
            return TryFileAction("Das Projekt konnte nicht gespeichert werden.", () => _Editor.SaveProject(path));
        }

        /// <summary>Bietet bei ungespeicherten Änderungen das Speichern an. False = Vorgang abbrechen.</summary>
        private bool ConfirmDiscardChanges()
        {
            if (!_Editor.IsModified)
                return true;

            var answer = MessageBox.Show(
                this,
                $"Änderungen am Projekt \"{_Editor.ProjectName}\" speichern?",
                "SmaHo IDE",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);

            return answer switch
            {
                MessageBoxResult.Yes => SaveProject(),
                MessageBoxResult.No => true,
                _ => false
            };
        }

        private void DeletePage(EditorPage page)
        {
            if (_Editor.IsLastPage)
            {
                if (Confirm("Die letzte Zeichnung kann nicht gelöscht werden.\n\nStattdessen ein neues, leeres Projekt erstellen?"))
                    NewProject();
                return;
            }

            string label = _Editor.GetPageLabel(page);
            var connections = _Editor.GetCrossPageConnections(page);
            if (connections.Count > 0)
            {
                MessageBox.Show(
                    this,
                    $"Die Zeichnung \"{label}\" kann nicht gelöscht werden, weil sie über Signale mit anderen Zeichnungen verbunden ist:\n\n" +
                    $"{string.Join("\n", connections)}\n\n" +
                    "Bitte zuerst die Signal-Flaggen in einer der Zeichnungen löschen oder ihnen ein anderes Signal zuweisen.",
                    "SmaHo IDE",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            if (page.IsEmpty || Confirm($"Die Zeichnung \"{label}\" enthält {page.ContentText}. Zeichnung mit Inhalt löschen?"))
                _Editor.DeletePage(page);
        }

        private bool TryFileAction(string errorMessage, Action action)
        {
            try
            {
                action();
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                MessageBox.Show(this, $"{errorMessage}\n\n{ex.Message}", "SmaHo IDE", MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }
        }

        private void Undo_Click(object sender, RoutedEventArgs e) => _Editor.Undo();

        private void Redo_Click(object sender, RoutedEventArgs e) => _Editor.Redo();

        private void Cut_Click(object sender, RoutedEventArgs e) => _Editor.Cut();

        private void Copy_Click(object sender, RoutedEventArgs e) => _Editor.Copy();

        // Die Maus steht auf dem Menüeintrag und sagt nichts über die gewünschte Stelle aus
        private void Paste_Click(object sender, RoutedEventArgs e) => _Editor.Paste(atMouse: false);

        private void IoOverview_Click(object sender, RoutedEventArgs e)
        {
            var overview = _Editor.CreateIoOverview();
            if (IoOverviewDialog.ShowFor(overview, this))
                _Editor.ApplyIoOverview(overview);
        }

        private void CheckSchematic_Click(object sender, RoutedEventArgs e) => _Editor.CheckSchematic();

        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new SettingsDialogViewModel(_Editor.AppSettings, _Editor.ProjectSettings);
            if (!ShowSettingsDialog(dialog))
                return;

            _Editor.ApplyProjectSettings(dialog.Project.ToSettings());

            var settings = dialog.App.ToSettings();
            if (settings == _Editor.AppSettings)
                return;

            _Editor.ApplyAppSettings(settings);
            if (_settingsStore != null)
                TryFileAction(
                    "Die Programmeinstellungen konnten nicht gespeichert werden und gelten nur, bis das Programm beendet wird.",
                    () => _settingsStore.Save(settings));
        }

        private void CheckPanel_MessageActivated(CheckMessageViewModel message) => _Editor.JumpToNextLocation(message);

        private void CheckPanel_LocationActivated(CheckLocation location) => _Editor.JumpToLocation(location);

        private void ZoomToFit_Click(object sender, RoutedEventArgs e) => _Editor.ZoomToFit();

        private void ZoomToOriginalSize_Click(object sender, RoutedEventArgs e) => _Editor.ZoomToOriginalSize();

        private void AddGateButton_Click(object sender, RoutedEventArgs e)
        {
            _Editor.StartPlacingLastType();

            // Der Klick hat den Knopf bereits umgeschaltet; gültig ist allein der Modus
            AddGateButton.GetBindingExpression(ToggleButton.IsCheckedProperty)?.UpdateTarget();
        }

        private void PalettePanel_EntryActivated(GatePaletteEntryViewModel entry)
        {
            if (entry.Annotation is { } annotation)
                _Editor.StartPlacing(annotation);
            else
                _Editor.StartPlacing(entry.Type);
        }

        private void PalettePanel_EntryDragStarted(GatePaletteEntryViewModel entry)
        {
            switch (entry.Annotation)
            {
                case null:
                    _Editor.DragGate(entry.Type, () => RunDragDrop(entry));
                    break;
                case AnnotationType.Text:
                    _Editor.DragText(() => RunDragDrop(entry));
                    break;
                default:
                    // Ein Rahmen braucht zwei Ecken und wird erst auf der Zeichenfläche aufgezogen
                    _Editor.StartPlacing(entry.Annotation.Value);
                    break;
            }
        }

        /// <summary>Speichert die Anzeige der Gatter-Leiste, sobald sie sich geändert hat.</summary>
        private void SavePaletteSettings()
        {
            var palette = _Editor.Palette.ToSettings();
            if (palette == _Editor.AppSettings.GatePalette)
                return;

            SaveUsageSettings(s => s with { GatePalette = palette }, "Die Anzeige der Gatter-Leiste konnte nicht gespeichert werden");
        }

        /// <summary>Übernimmt und speichert Einstellungen, die sich allein durch die Bedienung ändern.</summary>
        private void SaveUsageSettings(Func<AppSettings, AppSettings> change, string errorMessage)
        {
            _Editor.ApplyAppSettings(change(_Editor.AppSettings));
            if (_settingsStore == null)
                return;

            // Nur diesen Teil ändern: Ein anderes Fenster der IDE kann inzwischen übrige Einstellungen gespeichert haben
            var saved = _settingsStore.Load(out bool isDamaged);
            try
            {
                _settingsStore.Save(change(isDamaged ? _Editor.AppSettings : saved));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Kein Meldungsfenster, das z. B. bei jedem Auf- und Zuklappen der Leiste erschiene
                _Editor.ShowWarning($"{errorMessage}: {ex.Message}");
            }
        }

        private bool HandleShortcut(Key key)
        {
            switch (key, Keyboard.Modifiers)
            {
                case (Key.N, ModifierKeys.Control):
                    NewProject();
                    return true;
                case (Key.O, ModifierKeys.Control):
                    OpenProject();
                    return true;
                case (Key.S, ModifierKeys.Control):
                    SaveProject();
                    return true;
                case (Key.S, ModifierKeys.Control | ModifierKeys.Shift):
                    SaveProjectAs();
                    return true;
                case (Key.P, ModifierKeys.Control):
                    Print(PrintTarget.Printer);
                    return true;
                case (Key.Z, ModifierKeys.Control):
                    _Editor.Undo();
                    return true;
                case (Key.Y, ModifierKeys.Control):
                case (Key.Z, ModifierKeys.Control | ModifierKeys.Shift):
                    _Editor.Redo();
                    return true;
                case (Key.A, ModifierKeys.Control):
                    _Editor.SelectAll();
                    return true;
                case (Key.X, ModifierKeys.Control):
                    _Editor.Cut();
                    return true;
                case (Key.C, ModifierKeys.Control):
                    _Editor.Copy();
                    return true;
                case (Key.V, ModifierKeys.Control):
                    _Editor.Paste(atMouse: true);
                    return true;
                case (Key.Delete, ModifierKeys.None):
                    return _Editor.DeleteSelection();
                case (Key.F7, ModifierKeys.None):
                    _Editor.CheckSchematic();
                    return true;
                default:
                    return false;
            }
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_Editor.IsRenamingPage)
            {
                // Dateibefehle bleiben möglich (sie übernehmen den Namen), Prüfen lässt die Eingabe offen,
                // alles andere gehört dem Eingabefeld
                if (e.Key is Key.N or Key.O or Key.S or Key.P or Key.F7 && HandleShortcut(e.Key))
                    e.Handled = true;
                return;
            }

            // Entf, Strg+A und die Tasten der Zwischenablage gehören einem Textfeld oder offenen Menü, solange dieses den Fokus hat
            if (e.Key is Key.Delete or Key.A or Key.X or Key.C or Key.V && e.OriginalSource is TextBoxBase or PasswordBox or MenuItem)
                return;

            if (e.Key == Key.Escape)
            {
                _Editor.HandleEscape();
                e.Handled = true;
            }
            else if (e.Key == Key.Home && Keyboard.FocusedElement is not MenuItem && !CheckPanel.IsKeyboardFocusWithin)
            {
                _Editor.ZoomToFit();
                e.Handled = true;
            }
            else if (e.Key is Key.D0 or Key.NumPad0 && Keyboard.Modifiers == ModifierKeys.Control)
            {
                _Editor.ZoomToOriginalSize();
                e.Handled = true;
            }
            else if (HandleShortcut(e.Key))
            {
                e.Handled = true;
            }
            else if (e.Key == Key.Back && _Editor.HandleBackspace())
            {
                e.Handled = true;
            }
        }
    }
}
