using Microsoft.Win32;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Layout;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Printing;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.ViewModels.Settings;
using SmaHo_C_IDE.Views.Coloring;
using SmaHo_C_IDE.Views.Dialogs;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace SmaHo_C_IDE
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private const int WM_MOUSEHWHEEL = 0x020E;

        private const string cProjectFilter = "SmaHo-Projekt (*.smaho)|*.smaho";
        private const string cImageFilter = "EEPROM-Abbild (*.bin)|*.bin";
        private const string cAllFilesFilter = "Alle Dateien (*.*)|*.*";

        internal static string OpenFilter =>
            $"{cProjectFilter}|Automatische Sicherungen (*.shc0 bis *.shc9)|{BackupFiles.DialogPattern}|{cAllFilesFilter}";

        /// <summary>Eigenes Format, damit andere Programme das Gezogene nicht als Text annehmen.</summary>
        private const string cGateDragFormat = "SmaHo-C IDE Gattertyp";

        private readonly SchematicEditor _Editor;

        private readonly AppSettingsStore? _settingsStore;

        private readonly IPrintOutput? _printOutput;

        private readonly RecentProjectsStore? _recentProjects;

        private readonly ThemeSwitcher? _theme;

        /// <summary>Im Menü angezeigte Projekte.</summary>
        private IReadOnlyList<string> _shownRecentProjects = [];

        /// <summary>So lange darf die Suche nach einem Projekt die Oberfläche anhalten; danach wird sie sichtbar gesperrt.</summary>
        private static readonly TimeSpan cUnnoticedSearchTime = TimeSpan.FromMilliseconds(200);

        /// <summary>So viele Meldungen des Dekoders passen in ein Meldungsfenster.</summary>
        private const int cMaxShownMessages = 10;

        /// <summary>Läuft gerade eine Arbeit, während der das Fenster keine Eingaben annimmt (<see cref="RunLockedAsync"/>)?</summary>
        private bool _isLocked;
        private bool _isClosingWhileLocked;

        /// <summary>Lesen der Steuerung; verbindet sich nur über den Menüpunkt.</summary>
        internal ControllerReadViewModel ControllerRead { get; } = new();

        /// <summary>Übertragen an die Steuerung; verbindet sich nur über die Menüpunkte.</summary>
        internal ControllerWriteViewModel ControllerWrite { get; } = new();

        /// <summary>Automatische Sicherung; null = ausgeschaltet, z. B. in Tests.</summary>
        internal AutoBackup? Backups { get; }

        /// <summary>Prüft, ob eine Datei vorhanden ist; läuft im Hintergrund. In Tests ersetzbar.</summary>
        internal Func<string, bool> FileExists { get; set; } = File.Exists;

        /// <summary>Danach gilt ein Projekt als nicht erreichbar, z. B. auf einem getrennten Netzlaufwerk.</summary>
        internal TimeSpan ProjectSearchTimeout { get; set; } = TimeSpan.FromSeconds(5);

        /// <summary>Fragt nach der zu öffnenden Datei, null = abgebrochen. In Tests ersetzbar.</summary>
        internal Func<string?> ChooseFileToOpen { get; set; }

        /// <summary>Fragt nach dem Ziel zum Speichern: vorgeschlagener Name und Ordner (null = zuletzt benutzter). In Tests ersetzbar.</summary>
        internal Func<string, string?, string?> ChooseFileToSave { get; set; }

        /// <summary>Fragt nach dem Ziel für das EEPROM-Abbild, Angaben wie bei <see cref="ChooseFileToSave"/>. In Tests ersetzbar.</summary>
        internal Func<string, string?, string?> ChooseImageToSave { get; set; }

        /// <summary>Fragt nach dem zu importierenden EEPROM-Abbild, null = abgebrochen. In Tests ersetzbar.</summary>
        internal Func<string?> ChooseImageToOpen { get; set; }

        /// <summary>Fragt nach der Sicherung, die in die Steuerung soll, null = abgebrochen. In Tests ersetzbar.</summary>
        internal Func<string?> ChooseImageToRestore { get; set; }

        /// <summary>Frage mit Ja, Nein und Abbrechen. In Tests ersetzbar.</summary>
        internal Func<string, MessageBoxResult> Ask { get; set; }

        /// <summary>Zeigt eine Fehlermeldung. In Tests ersetzbar.</summary>
        internal Action<string> ShowError { get; set; }

        /// <summary>Zeigt einen Hinweis. In Tests ersetzbar.</summary>
        internal Action<string> ShowNotice { get; set; }

        /// <summary>Zeigt Name und Version. In Tests ersetzbar.</summary>
        internal Action ShowAbout { get; set; }

        /// <summary>Zeigt das Fenster mit der Bedienungshilfe. In Tests ersetzbar.</summary>
        internal Action<HelpWindow> ShowHelp { get; set; }

        private HelpWindow? _help;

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
        /// <param name="createBackups">Automatische Sicherung für den Editor des Fensters; null = keine.</param>
        /// <param name="recentProjects">Zuletzt geöffnete Projekte des Benutzers; null = keine Liste führen.</param>
        /// <param name="theme">Umschalter für das Design; null = immer hell.</param>
        /// <param name="controllerBackups">Ablage für den Inhalt der Steuerung vor dem Übertragen; null = keine, Übertragen ist dann nicht möglich.</param>
        public MainWindow(
            AppSettingsStore? settingsStore,
            IPrintOutput? printOutput = null,
            Func<SchematicEditor, AutoBackup>? createBackups = null,
            RecentProjectsStore? recentProjects = null,
            ThemeSwitcher? theme = null,
            ControllerBackupFolder? controllerBackups = null)
        {
            InitializeComponent();
            ControllerPanel.DataContext = ControllerRead;
            ControllerWritePanel.DataContext = ControllerWrite;
            ControllerWrite.Backups = controllerBackups;
            ControllerRead.PropertyChanged += (_, _) => UpdateControllerMenu();
            ControllerWrite.PropertyChanged += (_, _) => UpdateControllerMenu();
            _settingsStore = settingsStore;
            _printOutput = printOutput;
            _recentProjects = recentProjects;
            _theme = theme;
            ShowPrintDialog = print => PrintPreviewDialog.ShowFor(print, this);
            ShowAbout = () => new AboutDialog { Owner = this }.ShowDialog();
            ShowHelp = help =>
            {
                help.Owner = this;
                help.Show();
            };
            ShowSettingsDialog = settings => SettingsDialog.ShowFor(settings, this);
            RunDragDrop = entry => DragDrop.DoDragDrop(PalettePanel, new DataObject(cGateDragFormat, entry.Name), DragDropEffects.Copy);
            Confirm = question =>
                MessageBox.Show(this, question, "SmaHo IDE", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

            Ask = question => MessageBox.Show(this, question, "SmaHo IDE", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            ShowError = message => MessageBox.Show(this, message, "SmaHo IDE", MessageBoxButton.OK, MessageBoxImage.Error);
            ShowNotice = message => MessageBox.Show(this, message, "SmaHo IDE", MessageBoxButton.OK, MessageBoxImage.Information);
            ChooseFileToOpen = () => ShowOpenDialog(OpenFilter);
            ChooseImageToOpen = () => ShowOpenDialog($"{cImageFilter}|{cAllFilesFilter}");
            ChooseImageToRestore = () => ShowOpenDialog($"{cImageFilter}|{cAllFilesFilter}", ControllerWrite.Backups?.Folder);
            ChooseFileToSave = (name, folder) => ShowSaveDialog(cProjectFilter, ProjectSerializer.FileExtension, name, folder);
            ChooseImageToSave = (name, folder) => ShowSaveDialog(cImageFilter, EepromFile.FileExtension, name, folder);

            bool isDamaged = false;
            _Editor = new SchematicEditor(PagesTabControl, settingsStore?.Load(out isDamaged));
            if (isDamaged)
                _Editor.ShowWarning("Die Programmeinstellungen konnten nicht vollständig gelesen werden, für den Rest gelten die Standardwerte.");

            // Vor dem Anzeigen, damit das Fenster nicht erst hell erscheint
            _theme?.Apply(_Editor.AppSettings.Theme);

            _Editor.PageDeletionRequested += DeletePage;
            this.DataContext = _Editor;
            BuildGridMenu();

            // Das Ereignis kommt auch vom Untermenü selbst: Beide Male den aktuellen Stand aller Fenster zeigen
            FileMenu.SubmenuOpened += (_, _) => UpdateRecentMenu();
            Backups = createBackups?.Invoke(_Editor);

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

        /// <param name="folder">Ordner beim Öffnen; null oder nicht vorhanden = zuletzt benutzter.</param>
        private string? ShowOpenDialog(string filter, string? folder = null)
        {
            var dialog = new OpenFileDialog { Filter = filter };
            if (Directory.Exists(folder))
                dialog.InitialDirectory = folder;
            return dialog.ShowDialog(this) == true ? dialog.FileName : null;
        }

        private string? ShowSaveDialog(string filter, string extension, string name, string? folder)
        {
            var dialog = new SaveFileDialog
            {
                Filter = $"{filter}|{cAllFilesFilter}",
                DefaultExt = extension,
                FileName = name
            };
            if (folder != null)
                dialog.InitialDirectory = folder;
            return dialog.ShowDialog(this) == true ? dialog.FileName : null;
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

        /// <summary>
        /// Liest die Liste neu ein. Ob die Projekte vorhanden sind, wird erst beim Anklicken geprüft, weil ein nicht
        /// erreichbares Netzlaufwerk sonst das Menü aufhielte.
        /// </summary>
        private void UpdateRecentMenu()
        {
            if (_recentProjects == null)
                return;

            IReadOnlyList<string> projects;
            try
            {
                projects = _recentProjects.Load();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Bis die Datei wieder lesbar ist, bleibt der zuletzt gelesene Stand stehen
                return;
            }

            if (projects.SequenceEqual(_shownRecentProjects))
                return;

            _shownRecentProjects = projects;
            RecentMenu.Items.Clear();
            RecentMenu.IsEnabled = projects.Count > 0;
            if (projects.Count == 0)
            {
                RecentMenu.IsSubmenuOpen = false;
                return;
            }

            foreach (var (project, label) in projects.Zip(ProjectLabels.Create(projects)))
            {
                // Ein einzelner Unterstrich würde als Zugriffstaste verschwinden
                var item = new MenuItem { Header = label.Replace("_", "__"), ToolTip = project };
                item.Click += async (_, _) => await OpenRecentAsync(project);
                RecentMenu.Items.Add(item);
            }

            var clear = new MenuItem { Header = "Liste _leeren" };
            clear.Click += (_, _) => ChangeRecentProjects(r => r.Clear());
            RecentMenu.Items.Add(new Separator());
            RecentMenu.Items.Add(clear);
        }

        /// <summary>Ändert die Liste. Ein Fehler steht nur in der Statusleiste, weil das Projekt selbst nicht betroffen ist.</summary>
        private void ChangeRecentProjects(Action<RecentProjectsStore> change)
        {
            if (_recentProjects == null)
                return;

            try
            {
                change(_recentProjects);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _Editor.ShowWarning($"Die Liste der zuletzt geöffneten Projekte konnte nicht gespeichert werden: {ex.Message}");
            }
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
            if (!e.Cancel && ControllerWrite.IsWriting)
            {
                e.Cancel = true;
                ShowNotice(
                    "Gerade werden Daten in die Steuerung geschrieben. Ein Abbruch würde sie mit unvollständiger Logik zurücklassen.\n\n" +
                    "Bitte warten, bis die Übertragung beendet ist. Den Fortschritt zeigt die Leiste am unteren Fensterrand.");
                return;
            }

            _isClosingWhileLocked = true;
            if (!e.Cancel && !ConfirmDiscardChanges())
                e.Cancel = true;

            // Erst jetzt ist Ungespeichertes gespeichert oder bewusst verworfen
            if (!e.Cancel)
            {
                ControllerRead.Cancel();
                ControllerWrite.Cancel();
                Backups?.Close();
            }
        }

        /// <summary>
        /// Öffnet nach dem Anzeigen des Fensters die auf der Befehlszeile übergebene Datei und bietet danach die Sicherungen
        /// abgestürzter Fenster an.
        /// </summary>
        /// <param name="arguments">Dateipfade, auch relativ; geöffnet wird nur der erste.</param>
        internal async Task StartAsync(params string[] arguments)
        {
            // Vor dem Öffnen beginnen: Danach gälte das Projekt als in einem Fenster offen, und seine Sicherung würde nicht angeboten
            var search = Backups?.FindCrashedAsync() ?? Task.FromResult<IReadOnlyList<CrashedSession>>([]);

            string[] files = arguments.Where(a => !string.IsNullOrWhiteSpace(a)).ToArray();
            string? openedFile = null;
            if (files.Length > 0)
            {
                // Beim Öffnen ginge eine Warnung aus dem Konstruktor unbemerkt verloren
                string? warning = _Editor.StatusSeverity == StatusSeverity.Warning ? _Editor.StatusText : null;
                string path;
                try
                {
                    path = Path.GetFullPath(files[0]);
                }
                catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException)
                {
                    path = files[0]; // wird nicht gefunden und so gemeldet
                }

                if (BackupFiles.IsBackup(path))
                {
                    if (!search.IsCompleted)
                    {
                        await RunLockedAsync($"Öffne {path}…", () => Task.WhenAny(search, Task.Delay(ProjectSearchTimeout)));
                        if (_isClosingWhileLocked)
                            return;
                    }

                    // Genau die Sicherung, die sonst angeboten würde: Der Benutzer hat sich schon für sie entschieden
                    if (search.IsCompleted
                        && (await search).FirstOrDefault(s => string.Equals(s.BackupPath, path, StringComparison.OrdinalIgnoreCase)) is { } chosen
                        && ConfirmDiscardChanges() && OpenCrashed(chosen))
                    {
                        foreach (var remaining in (await search).Where(s => s != chosen))
                            Backups!.Release(remaining);
                        ShowSkippedFiles(files);
                        return;
                    }
                }

                if (await FindProjectAsync(path) is not bool isFound)
                    return;

                if (!isFound)
                    ShowError($"Die Datei wurde nicht gefunden oder ist nicht erreichbar:\n\n{path}");
                else if (ConfirmDiscardChanges() && OpenFile(path))
                    openedFile = Path.GetFileName(path);

                if (warning != null && _Editor.StatusSeverity != StatusSeverity.Warning)
                    _Editor.ShowWarning(warning);
                ShowSkippedFiles(files);
            }

            OfferCrashedSessions(await search, openedFile);
        }

        private void ShowSkippedFiles(string[] files)
        {
            if (files.Length > 1)
                ShowNotice($"Jedes Fenster öffnet nur ein Projekt. Nicht geöffnet:\n\n{string.Join("\n", files.Skip(1))}");
        }

        /// <summary>
        /// Bietet nach einem Absturz die Sicherungen an, die neueste zuerst. Sobald eine geöffnet ist, bleiben die übrigen
        /// für den nächsten Start.
        /// </summary>
        /// <param name="openedFile">Beim Start übergebene und schon geöffnete Datei, die eine Sicherung ersetzen würde.</param>
        private void OfferCrashedSessions(IReadOnlyList<CrashedSession> crashed, string? openedFile)
        {
            for (int i = 0; i < crashed.Count; i++)
            {
                var session = crashed[i];
                switch (Ask(GetCrashQuestion(session, openedFile)))
                {
                    case MessageBoxResult.Yes when ConfirmDiscardChanges() && OpenCrashed(session):
                        foreach (var remaining in crashed.Skip(i + 1))
                            Backups!.Release(remaining);
                        return;
                    case MessageBoxResult.No:
                        Backups!.Decline(session);
                        break;
                    default:
                        Backups!.Release(session);
                        break;
                }
            }
        }

        private bool OpenCrashed(CrashedSession session)
        {
            if (!TryFileAction("Die Sicherung konnte nicht geöffnet werden.", () => _Editor.OpenBackup(session.BackupPath, session.TargetPath)))
                return false;

            Backups!.Recovered(session);
            return true;
        }

        private static string GetCrashQuestion(CrashedSession session, string? openedFile) =>
            $"Das Projekt \"{session.ProjectName}\" wurde nicht ordentlich beendet. " +
            $"Es gibt eine automatische Sicherung vom {session.Time:dd.MM.yyyy, HH:mm:ss} mit ungespeicherten Änderungen.\n\n" +
            (session.IsProjectNewer ? "Achtung: Die Projektdatei wurde danach noch einmal gespeichert.\n\n" : string.Empty) +
            "Sicherung öffnen?\n\n" +
            $"Ja: öffnen{(openedFile == null ? string.Empty : $" anstelle von \"{openedFile}\"")}; Speichern fragt danach nach dem Ziel.\n" +
            (session.IsInUserFolder
                ? "Nein: verwerfen. Der Stand ist nirgends sonst gespeichert und wird endgültig gelöscht.\n"
                : "Nein: nicht mehr anbieten. Die Sicherung bleibt neben dem Projekt erhalten.\n") +
            "Abbrechen: beim nächsten Start erneut fragen.";

        private void NewProject_Click(object sender, RoutedEventArgs e) => NewProject();

        private void OpenProject_Click(object sender, RoutedEventArgs e) => OpenProject();

        private void SaveProject_Click(object sender, RoutedEventArgs e) => SaveProject();

        private void SaveProjectAs_Click(object sender, RoutedEventArgs e) => SaveProjectAs();

        // Close löst OnClosing aus und damit die Nachfrage bei ungespeicherten Änderungen
        private void Exit_Click(object sender, RoutedEventArgs e) => Close();

        private void Print_Click(object sender, RoutedEventArgs e) => Print(PrintTarget.Printer);

        private void ExportPdf_Click(object sender, RoutedEventArgs e) => Print(PrintTarget.Pdf);

        private void ExportImage_Click(object sender, RoutedEventArgs e) => ExportImage();

        /// <summary>Exportiert den aktuellen Stand als EEPROM-Abbild. Projekt, Verlauf und Änderungsstatus bleiben unverändert.</summary>
        private void ExportImage()
        {
            if (_Editor.CompileImage() is not { } image)
                return;

            int warnings = _Editor.Check.WarningCount;
            if (!Confirm(
                $"{(warnings > 0 ? $"{GetWarningText(warnings)}\n\n" : string.Empty)}Das Abbild hat das Format {EepromFormat.Current} und passt zum aktuellen Stand der Firmware " +
                $"{EepromLayout.MinFirmwareVersion}. Ältere Firmware, auch frühe Stände von {EepromLayout.MinFirmwareVersion}, prüft das Format nicht; bis Version 2.1 liest sie daraus eine " +
                "falsche Logik.\n\n" +
                (warnings > 0 ? "EEPROM-Abbild trotzdem exportieren?" : "EEPROM-Abbild exportieren?")))
                return;

            string? project = _Editor.ProjectPath ?? _Editor.TargetPath;
            if (ChooseImageToSave(_Editor.ProjectName + EepromFile.FileExtension, Path.GetDirectoryName(project)) is not string path)
                return;

            if (SaveImage(path, image))
                _Editor.ShowInfo($"EEPROM-Abbild \"{Path.GetFileName(path)}\" exportiert.");
        }

        /// <returns>Leer, wenn es keine Warnungen gibt.</returns>
        private static string GetWarningText(int warnings) => warnings switch
        {
            0 => string.Empty,
            1 => "Der Schaltplan hat 1 Warnung, sie steht in der Meldungsliste.",
            _ => $"Der Schaltplan hat {warnings} Warnungen, sie stehen in der Meldungsliste."
        };

        private bool SaveImage(string path, byte[] image) =>
            TryFileAction("Das EEPROM-Abbild konnte nicht gespeichert werden.", () =>
            {
                if (BackupFiles.IsBackup(path) || Path.GetExtension(path).Equals(ProjectSerializer.FileExtension, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Diese Dateiendung ist Projekten und ihren Sicherungen vorbehalten.");

                EepromFile.Save(path, image);
            });

        private async void ReadController_Click(object sender, RoutedEventArgs e) => await ReadControllerAsync();

        /// <summary>
        /// Liest das EEPROM der Steuerung. Währenddessen lässt sich weiterarbeiten; was mit dem Abbild geschieht, entscheidet
        /// der Benutzer danach in der Leiste.
        /// </summary>
        internal async Task ReadControllerAsync()
        {
            if (_isLocked || IsControllerBusy || !EnsureControllerAddress())
                return;

            await ControllerRead.ReadAsync(_Editor.AppSettings.Controller);
        }

        /// <summary>Das Netzwerkmodul bedient nur eine Verbindung: Lesen und Übertragen schließen sich gegenseitig aus.</summary>
        private bool IsControllerBusy => ControllerRead.IsReading || ControllerWrite.IsRunning;

        private void UpdateControllerMenu()
        {
            foreach (var item in new[] { UploadMenuItem, DownloadMenuItem, RestoreMenuItem })
                item.IsEnabled = !IsControllerBusy;
        }

        /// <summary>Führt in die Einstellungen, falls die Adresse der Steuerung fehlt.</summary>
        private bool EnsureControllerAddress()
        {
            if (_Editor.AppSettings.Controller.Address.Length == 0
                && Confirm("Es ist noch keine Adresse der Steuerung eingetragen (Werkzeuge > Einstellungen..., Bereich \"Steuerung\").\n\nEinstellungen jetzt öffnen?"))
                EditSettings();
            return _Editor.AppSettings.Controller.Address.Length > 0;
        }

        private async void WriteController_Click(object sender, RoutedEventArgs e) => await WriteControllerAsync();

        /// <summary>
        /// Überträgt den aktuellen Stand, auch ungespeichert, in die Steuerung. Bei Fehlern im Schaltplan wird nicht verbunden.
        /// Das Abbild steht danach fest; während der Übertragung lässt sich weiterarbeiten.
        /// </summary>
        internal async Task WriteControllerAsync()
        {
            if (_isLocked || IsControllerBusy || _Editor.CompileImage("Nicht übertragen") is not { } image || !EnsureControllerAddress())
                return;

            await ControllerWrite.WriteAsync(_Editor.AppSettings.Controller, new ControllerWriteRequest(
                image,
                $"Schaltplan \"{_Editor.ProjectName}\" (Stand {DateTime.Now:HH:mm} Uhr)",
                GetWarningText(_Editor.Check.WarningCount)));
        }

        private async void RestoreController_Click(object sender, RoutedEventArgs e) => await RestoreControllerAsync();

        /// <summary>
        /// Schreibt ein Abbild aus einer Datei in die Steuerung, nach denselben Regeln wie einen Schaltplan. Ein Abbild im Format 2.2
        /// wird nach Rückfrage umgestellt, die Datei bleibt unverändert. Passt der Inhalt nicht zum heutigen Aufbau, wird vorher gewarnt.
        /// </summary>
        internal async Task RestoreControllerAsync()
        {
            if (_isLocked || IsControllerBusy || !EnsureControllerAddress() || ChooseImageToRestore() is not string path)
                return;

            byte[]? image = null;
            if (!TryFileAction("Die Sicherung konnte nicht gelesen werden.", () => image = EepromFile.Load(path)))
                return;

            if (PrepareRestore(image!) is not var (target, hint))
                return;

            await ControllerWrite.WriteAsync(
                _Editor.AppSettings.Controller, new ControllerWriteRequest(target, $"Sicherung \"{Path.GetFileName(path)}\"", hint));
        }

        /// <summary>Stellt ein Abbild bei Bedarf auf das aktuelle Format um und fragt nach, wenn etwas nicht stimmt.</summary>
        /// <returns>Was in die Steuerung soll und der Hinweis für die Rückfrage dort; null = abgelehnt oder abgebrochen.</returns>
        private (byte[] Image, string Hint)? PrepareRestore(byte[] image)
        {
            var format = EepromFormat.Read(image);
            if (format.Kind == EepromFormatKind.UnknownVersion)
            {
                ShowError($"Die Sicherung wird nicht übertragen. {format.Description}");
                return null;
            }

            byte[] target = format.CanUpgrade ? EepromFormat.Upgrade(image) : image;
            var decoded = EepromDecoder.Decode(target);
            if (decoded.Project == null && format.CanUpgrade)
            {
                // Unverändert schreiben: Ohne gültige Formatseite führt die Firmware diesen Inhalt nicht aus, und die alte findet alles wieder
                return Confirm(
                    $"Achtung: Der Inhalt dieser Datei passt nicht zum Speicheraufbau ab Format {EepromFormat.Legacy}. Wahrscheinlich stammt er von einer " +
                    "älteren Firmware (1.x, 2.0 oder 2.1). Er wird unverändert geschrieben und nicht als gültig gekennzeichnet: Die Logik der Steuerung " +
                    "läuft danach leer, und alle Ausgänge sind aus. Frühe Stände der Firmware 2.3 prüfen das nicht, bei ihnen können Ausgänge unerwartet " +
                    "schalten. Sinnvoll ist das nur, wenn gleich danach wieder die alte Firmware aufgespielt wird.\n\n" +
                    $"{DescribeMessages(decoded, MessageSeverity.Error)}\n\nDie Datei trotzdem in die Steuerung schreiben?")
                    ? (image, "Achtung: Diese Datei gehört zu einer alten Firmware oder ist beschädigt. Die Logik der Steuerung läuft danach leer.")
                    : null;
            }

            string? risk = DescribeRisk(decoded);
            if (format.Kind == EepromFormatKind.Empty)
                return (target, "Achtung: Die Datei ist leer. Danach hat die Steuerung keine Logik und keine Namen mehr, alle Ausgänge sind aus.");
            if (format.Kind == EepromFormatKind.Valid && risk == null)
                return (target, string.Empty);

            var question = new List<string>();
            if (format.CanUpgrade)
                question.Add($"{format.Description}\n\nFür die Steuerung wird er auf das Format {EepromFormat.Current} umgestellt, die Datei bleibt unverändert.");
            if (risk != null)
                question.Add(risk);
            bool isSuspicious = risk != null || format.Kind == EepromFormatKind.Damaged;
            if (!Confirm($"{(isSuspicious ? "Achtung: " : string.Empty)}{string.Join("\n\n", question)}\n\n" +
                $"Die Datei {(isSuspicious ? "trotzdem " : string.Empty)}in die Steuerung schreiben?"))
                return null;

            return (target, isSuspicious
                ? "Achtung: Diese Datei ist beschädigt oder fehlerhaft, wie schon gemeldet."
                : $"Die Datei wurde dafür auf das Format {EepromFormat.Current} umgestellt.");
        }

        /// <returns>Warum das Abbild nicht in die Steuerung gehört; null = nichts Auffälliges.</returns>
        private static string? DescribeRisk(EepromDecodeResult decoded)
        {
            string messages = DescribeMessages(decoded, decoded.Project == null ? MessageSeverity.Error : MessageSeverity.Warning);
            if (messages.Length > 0)
                return "Der Inhalt dieser Datei ist fehlerhaft. Die Steuerung kann daraus eine falsche Logik lesen: Ausgänge können unerwartet schalten, " +
                    $"und die Logik kann blockieren.\n\n{messages}";

            // Der Dekoder lässt schwingende Schleifen zu, in der Steuerung blockieren sie die Logik
            string errors = ToList(EepromCompiler.Compile(decoded.Project!).Messages.Where(m => m.Severity == MessageSeverity.Error).Select(m => m.Text));
            return errors.Length > 0 ? $"Die Schaltung in dieser Datei ist fehlerhaft und kann die Logik der Steuerung blockieren.\n\n{errors}" : null;
        }

        private async void ControllerWritePanel_RetryRequested()
        {
            if (!_isLocked && !IsControllerBusy && ControllerWrite.LastRequest is { } request && EnsureControllerAddress())
                await ControllerWrite.WriteAsync(_Editor.AppSettings.Controller, request);
        }

        private void ControllerPanel_SaveRequested()
        {
            if (ControllerRead.Image is { } image
                && ChooseImageToSave(ControllerRead.ImageName + EepromFile.FileExtension, null) is string path
                && SaveImage(path, image))
                _Editor.ShowInfo($"EEPROM der Steuerung als \"{Path.GetFileName(path)}\" gespeichert.");
        }

        private async void ControllerPanel_OpenRequested() => await OpenControllerImageAsync();

        /// <summary>Öffnet das gelesene Abbild wie eine importierte Datei. Die Leiste bleibt, damit es sich noch speichern lässt.</summary>
        internal async Task OpenControllerImageAsync()
        {
            if (_isLocked || ControllerRead.Image is not { } image || !ConfirmDiscardChanges())
                return;

            string oldContent = $"Nach dem Flashen kann noch der Inhalt einer Firmware vor Version {EepromFormat.Legacy} im EEPROM stehen";
            bool mayBeOld = EepromFormat.Read(image).Kind != EepromFormatKind.UnknownVersion;
            await OpenImageAsync(
                () => image,
                ControllerRead.ImageName,
                ControllerRead.ImageName,
                (mayBeOld ? $"{oldContent}, der anders aufgebaut ist. " : string.Empty) + "Das Abbild lässt sich trotzdem als Sicherung speichern.",
                $"Bitte die Schaltung genau prüfen: {oldContent}.\n\n");
        }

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
            if (!ConfirmDiscardChanges())
                return;

            _Editor.NewProject();
            Backups?.ProjectOpened(openedFrom: null);
        }

        private void OpenProject()
        {
            if (!ConfirmDiscardChanges())
                return;

            if (ChooseFileToOpen() is string path)
                OpenFile(path);
        }

        /// <summary>Öffnet einen Eintrag aus "Zuletzt geöffnet". Fehlt die Datei, bleibt das aktuelle Projekt offen.</summary>
        internal async Task OpenRecentAsync(string path)
        {
            if (_isLocked)
                return;

            // Erst suchen, dann fragen: Ohne Datei gibt es keinen Grund, das aktuelle Projekt zu speichern
            if (await FindProjectAsync(path) is not bool isFound)
                return;

            if (!isFound)
            {
                if (Confirm(
                    $"Das Projekt wurde nicht gefunden oder ist nicht erreichbar:\n\n{path}\n\n" +
                    "Eintrag aus der Liste \"Zuletzt geöffnet\" entfernen?"))
                    ChangeRecentProjects(r => r.Remove(path));
                return;
            }

            if (ConfirmDiscardChanges())
                OpenFile(path);
        }

        /// <summary>
        /// Sucht die Datei im Hintergrund. Dauert es länger, nimmt das Fenster solange keine Eingaben an, damit sich das
        /// aktuelle Projekt bis zum Öffnen nicht ändert; schließen lässt es sich weiterhin.
        /// </summary>
        /// <returns>null = das Fenster wurde inzwischen geschlossen oder sollte es werden.</returns>
        private async Task<bool?> FindProjectAsync(string path)
        {
            var search = Task.Run(() => FileExists(path));
            if (search.Wait(cUnnoticedSearchTime))
                return search.Result;

            bool isFound = false;
            await RunLockedAsync($"Suche {path}…", async () =>
                isFound = await Task.WhenAny(search, Task.Delay(ProjectSearchTimeout)) == search && await search);
            return _isClosingWhileLocked ? null : isFound;
        }

        /// <summary>
        /// Sperrt das Fenster während einer Arbeit im Hintergrund und nennt sie in der Statusleiste. Ob das Fenster inzwischen
        /// geschlossen wurde oder werden sollte, steht danach in <see cref="_isClosingWhileLocked"/>.
        /// </summary>
        private async Task RunLockedAsync(string status, Func<Task> action)
        {
            var content = (UIElement)Content;
            _isLocked = true;
            _isClosingWhileLocked = false;
            content.IsEnabled = false;
            _Editor.ShowInfo(status);
            try
            {
                await action();
            }
            finally
            {
                content.IsEnabled = true;
                _isLocked = false;
                _Editor.UpdateDefaultModeStatus();
            }
        }

        private async void ImportImage_Click(object sender, RoutedEventArgs e) => await ImportImageAsync();

        /// <summary>
        /// Öffnet ein EEPROM-Abbild als neues, ungespeichertes Projekt mit automatischer Anordnung. Bei Fehlern bleibt das
        /// aktuelle Projekt unverändert.
        /// </summary>
        internal async Task ImportImageAsync()
        {
            if (_isLocked || !ConfirmDiscardChanges() || ChooseImageToOpen() is not string path)
                return;

            await OpenImageAsync(
                () => EepromFile.Load(path),
                Path.GetFileName(path),
                Path.GetFileNameWithoutExtension(path),
                $"Lesbar sind nur Abbilder im Format {EepromFormat.Legacy} (Firmware 2.2) und {EepromFormat.Current}.",
                warningHint: string.Empty);
        }

        /// <summary>
        /// Öffnet ein Abbild. Fehlt eine gültige Formatseite, wird es nur nach Rückfrage gelesen, und zwar als Format 2.2.
        /// </summary>
        /// <param name="load">Liefert das Abbild, läuft im Hintergrund.</param>
        /// <param name="name">Bezeichnung des Abbilds in Meldungen.</param>
        /// <param name="errorHint">Erklärung, wenn sich das Abbild nicht dekodieren lässt.</param>
        /// <param name="warningHint">Zusatz, wenn Teile des Abbilds weggelassen wurden.</param>
        private async Task OpenImageAsync(Func<byte[]> load, string name, string projectName, string errorHint, string warningHint)
        {
            const string errorText = "Das EEPROM-Abbild konnte nicht importiert werden. Das aktuelle Projekt bleibt unverändert.";
            EepromDecodeResult? decoded = null;
            ProjectDocument? project = null;
            bool isOpened = false;
            bool isDeclined = false;
            string upgradeNote = string.Empty;
            try
            {
                await RunLockedAsync($"EEPROM-Abbild \"{name}\" wird gelesen und angeordnet…", async () =>
                {
                    byte[] image = await Task.Run(load);
                    if (_isClosingWhileLocked)
                        return;

                    var format = EepromFormat.Read(image);
                    if (format.CanUpgrade && format.Kind != EepromFormatKind.Empty)
                    {
                        isDeclined = !Confirm(
                            $"{(format.Kind == EepromFormatKind.Damaged ? "Achtung: " : string.Empty)}{format.Description}\n\n" +
                            $"\"{name}\" {(format.Kind == EepromFormatKind.Damaged ? "trotzdem " : string.Empty)}als Abbild im Format {EepromFormat.Legacy} öffnen?");
                        if (isDeclined)
                            return;

                        image = EepromFormat.Upgrade(image);
                        upgradeNote = $"Das Abbild hat keine gültige Formatseite und wurde als Format {EepromFormat.Legacy} gelesen. Bitte die Schaltung prüfen" +
                            (format.Kind == EepromFormatKind.Damaged ? "; Namen von Q252 bis Q255 können fehlen.\n\n" : ".\n\n");
                    }

                    await Task.Run(() =>
                    {
                        decoded = EepromDecoder.Decode(image);
                        if (decoded is { Project: not null, Netlist: not null })
                            project = AutoLayout.Arrange(decoded.Project, decoded.Netlist);
                    });
                    if (project == null || _isClosingWhileLocked)
                        return;

                    // Die Zeichnungen lassen sich nur in diesem Thread aufbauen, bei vollen Abbildern dauert das Sekunden.
                    // Vorher und nachher zeichnen lassen, damit Statuszeile und Wartezeiger die ganze Zeit zu sehen sind.
                    _Editor.ShowInfo($"EEPROM-Abbild \"{name}\": Zeichnungen werden aufgebaut…");
                    Mouse.OverrideCursor = Cursors.Wait;
                    try
                    {
                        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                        if (_isClosingWhileLocked)
                            return;

                        _Editor.OpenImported(project, projectName);
                        isOpened = true;
                        Backups?.ProjectOpened(openedFrom: null);
                        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                    }
                    finally
                    {
                        Mouse.OverrideCursor = null;
                    }
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                ShowError($"{errorText}\n\n{ex.Message}");
                return;
            }

            if (_isClosingWhileLocked || isDeclined)
                return;

            if (!isOpened)
            {
                ShowError($"{errorText}\n\n{DescribeMessages(decoded!, MessageSeverity.Error)}\n\n{errorHint}");
                return;
            }

            _Editor.ShowInfo($"EEPROM-Abbild \"{name}\" importiert, noch nicht als Projekt gespeichert.");
            string warnings = DescribeMessages(decoded!, MessageSeverity.Warning);
            ShowNotice(
                upgradeNote +
                (project!.Pages.All(p => p.Gates.Count == 0) ? "Das EEPROM-Abbild enthält keine Schaltung.\n\n" : string.Empty) +
                (warnings.Length > 0 ? $"Diese Teile des Abbilds wurden weggelassen:\n\n{warnings}\n\n{warningHint}" : string.Empty) +
                "Ein EEPROM-Abbild enthält nur die Logik, die Zeiten und die Namen der Ein-/Ausgänge. Die Zeichnungen wurden daraus " +
                "automatisch neu angeordnet.\n\n" +
                "Nicht enthalten sind die ursprüngliche Anordnung, Texte, Rahmen und Signal-Flaggen sowie unbenutzte Ein-/Ausgänge " +
                "und Modus-Schalter.");
        }

        private static string DescribeMessages(EepromDecodeResult result, MessageSeverity severity) =>
            ToList(result.Messages.Where(m => m.Severity == severity).Select(m => m.Text));

        private static string ToList(IEnumerable<string> messages)
        {
            var texts = messages.Select(m => $"• {m}").ToList();
            return string.Join("\n", texts.Take(cMaxShownMessages)) + (texts.Count > cMaxShownMessages ? "\n• … und weitere" : string.Empty);
        }

        /// <returns>false = nicht möglich und gemeldet; das bisherige Projekt bleibt offen.</returns>
        private bool OpenFile(string path)
        {
            bool isOpened = TryFileAction("Das Projekt konnte nicht geöffnet werden.", () =>
            {
                // Neben einer Sicherung im Benutzerprofil liegt kein Projekt, das sich als Ziel vorschlagen ließe
                if (BackupFiles.IsBackup(path) && Backups?.IsInUserFolder(path) == true)
                    _Editor.OpenBackup(path, targetPath: null);
                else
                    _Editor.OpenProject(path);
            });
            if (!isOpened)
                return false;

            Backups?.ProjectOpened(openedFrom: path);
            if (!BackupFiles.IsBackup(path))
                ChangeRecentProjects(r => r.Add(path));
            return true;
        }

        private bool SaveProject()
        {
            return _Editor.ProjectPath is string path ? SaveProjectTo(path) : SaveProjectAs();
        }

        private bool SaveProjectAs()
        {
            string? target = _Editor.TargetPath;
            string? path = target == null
                ? ChooseFileToSave(_Editor.ProjectName, null)
                : ChooseFileToSave(Path.GetFileName(target), Path.GetDirectoryName(target));
            if (path == null || !SaveProjectTo(path))
                return false;

            ChangeRecentProjects(r => r.Add(path));
            return true;
        }

        private bool SaveProjectTo(string path)
        {
            if (!TryFileAction("Das Projekt konnte nicht gespeichert werden.", () => _Editor.SaveProject(path)))
                return false;

            Backups?.ProjectSaved();
            return true;
        }

        /// <summary>Bietet bei ungespeicherten Änderungen das Speichern an. False = Vorgang abbrechen.</summary>
        private bool ConfirmDiscardChanges()
        {
            if (!_Editor.IsModified)
                return true;

            return Ask($"Änderungen am Projekt \"{_Editor.ProjectName}\" speichern?") switch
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
                ShowError($"{errorMessage}\n\n{ex.Message}");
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

        private void AddPage_Click(object sender, RoutedEventArgs e) => _Editor.AddPage();

        private void About_Click(object sender, RoutedEventArgs e) => ShowAbout();

        /// <summary>Die Hilfe bleibt neben der Arbeit offen; ein weiterer Aufruf holt sie nur nach vorn.</summary>
        private void Help_Click(object sender, RoutedEventArgs e)
        {
            if (_help != null)
            {
                if (_help.WindowState == WindowState.Minimized)
                    _help.WindowState = WindowState.Normal;
                _help.Activate();
                return;
            }

            _help = new HelpWindow();
            _help.Closed += (_, _) => _help = null;
            ShowHelp(_help);
        }

        private void CheckSchematic_Click(object sender, RoutedEventArgs e) => _Editor.CheckSchematic();

        private void Settings_Click(object sender, RoutedEventArgs e) => EditSettings();

        private void EditSettings()
        {
            var dialog = new SettingsDialogViewModel(_Editor.AppSettings, _Editor.ProjectSettings);
            if (!ShowSettingsDialog(dialog))
                return;

            _Editor.ApplyProjectSettings(dialog.Project.ToSettings());

            var settings = dialog.App.ToSettings();
            if (settings == _Editor.AppSettings)
                return;

            _Editor.ApplyAppSettings(settings);
            _theme?.Apply(settings.Theme);
            Backups?.ApplySettings(settings.Backup);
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
            switch (key, KeyboardModifiers.Current)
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
            if (_isLocked)
                return;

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
            else if (e.Key is Key.D0 or Key.NumPad0 && KeyboardModifiers.Current == ModifierKeys.Control)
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
