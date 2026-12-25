using Microsoft.Win32;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels;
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

        private readonly SchematicEditor _Editor;

        public MainWindow()
        {
            InitializeComponent();
            _Editor = new SchematicEditor(PagesTabControl);
            _Editor.PageDeletionRequested += DeletePage;
            this.DataContext = _Editor;
            BuildGridMenu();
        }

        private void BuildGridMenu()
        {
            foreach (double step in DrawingGrid.AvailableStepsMillimeters)
            {
                string note = step == DrawingGrid.DefaultStepMillimeters ? " (Standard)" : string.Empty;
                var item = new MenuItem { Header = $"{step:0.###} mm{note}", Tag = step };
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
                if (Confirm("Die letzte Seite kann nicht gelöscht werden.\n\nStattdessen ein neues, leeres Projekt erstellen?"))
                    NewProject();
                return;
            }

            string label = _Editor.GetPageLabel(page);
            var connections = _Editor.GetCrossPageConnections(page);
            if (connections.Count > 0)
            {
                MessageBox.Show(
                    this,
                    $"Die Seite \"{label}\" kann nicht gelöscht werden, weil sie über Signale mit anderen Seiten verbunden ist:\n\n" +
                    $"{string.Join("\n", connections)}\n\n" +
                    "Bitte zuerst die Signal-Flaggen auf einer der Seiten löschen oder ihnen ein anderes Signal zuweisen.",
                    "SmaHo IDE",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            if (page.GateCount == 0 || Confirm($"Die Seite \"{label}\" enthält {page.GateCount} Gatter. Seite mit Inhalt löschen?"))
                _Editor.DeletePage(page);
        }

        private bool Confirm(string question) =>
            MessageBox.Show(this, question, "SmaHo IDE", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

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

        private void CheckPanel_MessageActivated(CheckMessageViewModel message) => _Editor.JumpToNextLocation(message);

        private void CheckPanel_LocationActivated(CheckLocation location) => _Editor.JumpToLocation(location);

        private void ZoomToFit_Click(object sender, RoutedEventArgs e) => _Editor.ZoomToFit();

        private void ZoomToOriginalSize_Click(object sender, RoutedEventArgs e) => _Editor.ZoomToOriginalSize();

        private void StandardGatterButton_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (sender is ToggleButton button && button.ContextMenu != null)
            {
                button.ContextMenu.PlacementTarget = button;
                button.ContextMenu.IsOpen = true;
            }
        }

        private void AddGate(object sender, RoutedEventArgs e)
        {
            if (sender is MenuItem menuItem && menuItem.Tag is GateType gateType)
            {
                _Editor.AddGateType(gateType);
                _Editor.CurrentEditMode = EditMode.AddGate;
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
                if (e.Key is Key.N or Key.O or Key.S or Key.F7 && HandleShortcut(e.Key))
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
