using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Models.Routing;
using SmaHo_C_IDE.Printing;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.Views.Coloring;
using SmaHo_C_IDE.Views.Controls;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace SmaHo_C_IDE.Application
{
    /// <summary>
    /// Haupt-Koordinator des Schaltplaneditors über alle Seiten/Tabs.
    /// </summary>
    public class SchematicEditor : INotifyPropertyChanged
    {
        private GateFactory _gateFactory = new(new IdManager());
        private List<EditorPage> _pages = [];
        private List<LogicGateBaseModel> _logicGates = [];
        private readonly List<GateConnectionModel> _gateConnections;
        private readonly TabControl _tabControl;
        private readonly GateColorOverrides _gateColors;

        private readonly TabItem _addPageTab = new() { Header = "+" };

        private DrawingGrid _grid = new();
        private bool _isUpdatingTabs;
        private PageTabHeader? _editedHeader;

        /// <summary>Verschieben der Reiter mit der Maus.</summary>
        internal PageTabDrag TabDrag { get; }

        private readonly UndoHistory _history = new();
        private SignalDirectory _signals = new([]);
        private IoNameTable _ioNames = new();

        /// <summary>
        /// Letztes Ausschneiden aus diesem Projekt, bis es hier wieder eingefügt wird. Ein geöffnetes oder neues Projekt
        /// ist ein anderes, auch wenn es dieselbe Datei ist.
        /// </summary>
        private Guid? _pendingCutId;

        /// <summary>Stand beim letzten Speichern/Öffnen, Vergleichswert für <see cref="IsModified"/>.</summary>
        private string _savedState = string.Empty;

        /// <summary>Derselbe Stand für die Sternchen; null, wenn es keinen gibt (Sicherung, importiertes Abbild).</summary>
        private (ProjectSnapshot Snapshot, double GridStep)? _savedSnapshot;

        private string? _projectPath;

        /// <summary>Name einer geöffneten Sicherung oder eines importierten Abbilds, bis ein Ziel gewählt ist.</summary>
        private string? _unsavedName;
        private bool _isBackup;

        private EditorPage? _currentPage;
        internal EditorPage CurrentPage => _currentPage!;
        private int _pageCounter;
        private EditMode _currentMode;
        private GateType _currentNewGateType;

        private const string cNoGateTypeText = "Bitte zuerst einen Gattertyp in der Gatter-Leiste auswählen.";

        private string _statusText = "Bereit.";
        private StatusSeverity _statusSeverity = StatusSeverity.Info;
        private string _pageStatsText = string.Empty;
        private string _zoomText = string.Empty;

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>Löschen über das Kontextmenü des Reiters gewünscht; Rückfragen und <see cref="DeletePage"/> übernimmt das Fenster.</summary>
        public event Action<EditorPage>? PageDeletionRequested;

        public EditMode CurrentEditMode
        {
            get => _currentMode;
            set
            {
                if (_currentMode == value)
                    return;

                _currentMode = value;
                if (_currentPage != null)
                {
                    _currentPage.ClearTransientVisuals();
                    _currentPage.Selection.Clear();
                    _currentPage.EditState.EditMode = value;
                }

                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentEditMode)));
                UpdateDefaultModeStatus();
                UpdateActivePaletteType();
            }
        }

        /// <summary>Gatter-Leiste. Anzeige und Breite gehören zu den Programmeinstellungen, Speichern ist Sache des Fensters.</summary>
        public GatePaletteViewModel Palette { get; }

        private void UpdateActivePaletteType() =>
            Palette.SetActive(
                _currentMode == EditMode.AddGate ? _currentNewGateType : GateType.None,
                _currentMode switch
                {
                    EditMode.AddText => AnnotationType.Text,
                    EditMode.AddFrame => AnnotationType.Frame,
                    _ => null
                });

        public string StatusText
        {
            get => _statusText;
            private set
            {
                if (_statusText == value) return;
                _statusText = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusText)));
            }
        }

        public StatusSeverity StatusSeverity
        {
            get => _statusSeverity;
            private set
            {
                if (_statusSeverity == value) return;
                _statusSeverity = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusSeverity)));
            }
        }

        public string PageStatsText
        {
            get => _pageStatsText;
            private set
            {
                if (_pageStatsText == value) return;
                _pageStatsText = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PageStatsText)));
            }
        }

        public string ZoomText
        {
            get => _zoomText;
            private set
            {
                if (_zoomText == value) return;
                _zoomText = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ZoomText)));
            }
        }

        /// <summary>Arbeitsraster in mm, gilt für alle Seiten. Vorhandene Elemente bleiben beim Umstellen unverändert.</summary>
        public double GridStepMillimeters
        {
            get => _grid.StepMillimeters;
            set
            {
                if (_grid.StepMillimeters == value) return;
                _grid.StepMillimeters = value;
                UpdateVisibleGrid();
                NotifyGridChanged();
                UpdateChangeMarks();
                OnPageStatusChanged($"{GridText} – vorhandene Elemente rasten erst beim Verschieben ein.", StatusSeverity.Info);
            }
        }

        private void NotifyGridChanged()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GridStepMillimeters)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GridText)));
        }

        public string GridText => $"Raster: {_grid.StepMillimeters:0.###} mm";

        /// <summary>Programmeinstellungen, unabhängig vom Projekt. Speichern ist Sache des Fensters.</summary>
        public AppSettings AppSettings { get; private set; }

        /// <summary>Einstellungen des offenen Projekts als Kopie.</summary>
        public ProjectSettings ProjectSettings => new() { GridStepMillimeters = GridStepMillimeters };

        /// <summary>Übernimmt geänderte Programmeinstellungen sofort für alle Seiten. Das offene Projekt bleibt unverändert.</summary>
        public void ApplyAppSettings(AppSettings settings)
        {
            AppSettings = settings;
            _gateColors.Apply(settings.GateColors);
            UpdateVisibleGrid();
        }

        /// <summary>
        /// Übernimmt geänderte Projekteinstellungen. Wie das Rastermaß gelten sie als ungespeicherte Änderung,
        /// sind aber nicht Teil des Verlaufs.
        /// </summary>
        public void ApplyProjectSettings(ProjectSettings settings)
        {
            GridStepMillimeters = settings.GridStepMillimeters;
        }

        private void UpdateVisibleGrid()
        {
            foreach (var page in _pages)
                page.Viewport.SetGrid(_grid.Step, AppSettings.GridDisplay);
        }

        /// <param name="settings">Programmeinstellungen; ohne Angabe die Standardwerte, nie die des Benutzers.</param>
        public SchematicEditor(TabControl tabControl, AppSettings? settings = null)
        {
            AppSettings = settings ?? new AppSettings();
            Palette = new GatePaletteViewModel(AppSettings.GatePalette);
            _gateConnections = [];

            _tabControl = tabControl;
            _gateColors = new GateColorOverrides(tabControl);
            _gateColors.Apply(AppSettings.GateColors);
            _currentMode = EditMode.Select;

            _tabControl.SelectionChanged += PageTabSelectChanged;

            TabDrag = new PageTabDrag(tabControl);
            TabDrag.Started += () =>
                OnPageStatusChanged("Zeichnung verschieben: Loslassen setzt sie an der Markierung ein, Esc bricht ab.", StatusSeverity.Info);
            TabDrag.Discarded += UpdateDefaultModeStatus;
            TabDrag.Dropped += (tab, index) => MovePage(_pages[_tabControl.Items.IndexOf(tab)], index);

            NewProject();
        }

        /// <summary>Pfad der Projektdatei; null, solange das Projekt nicht gespeichert wurde.</summary>
        public string? ProjectPath
        {
            get => _projectPath;
            private set
            {
                _projectPath = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ProjectPath)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(WindowTitle)));
            }
        }

        public string ProjectName => ProjectPath == null ? _unsavedName ?? "Unbenannt" : Path.GetFileNameWithoutExtension(ProjectPath);

        /// <summary>Vorschlag zum Speichern einer geöffneten Sicherung: die Projektdatei, zu der sie gehört; sonst null.</summary>
        public string? TargetPath { get; private set; }

        /// <summary>
        /// Wie <see cref="IsModified"/>, aber für die Anzeige: ändert nichts, ist bindbar und zählt eine laufende
        /// Eingabe oder Aktion erst nach ihrem Abschluss.
        /// </summary>
        public bool HasUnsavedChanges { get; private set; }

        /// <summary>Titel des Hauptfensters; ein Sternchen am Projektnamen zeigt ungespeicherte Änderungen.</summary>
        public string WindowTitle => $"{ProjectName}{(HasUnsavedChanges ? "*" : "")}{(_isBackup ? " (Sicherung)" : "")} – SmaHo IDE";

        /// <summary>
        /// True, wenn das Projekt vom zuletzt gespeicherten Stand abweicht. Vergleicht das ganze Projekt und beendet
        /// laufende Eingaben, daher nur für Rückfragen; für die Anzeige gibt es <see cref="HasUnsavedChanges"/>.
        /// </summary>
        public bool IsModified => ProjectSerializer.Serialize(ExportProject()) != _savedState;

        public void NewProject()
        {
            LoadProject(ProjectDocument.CreateEmpty(AppSettings.NewProject));
            MarkAsSaved(null);
            UpdateDefaultModeStatus();
        }

        /// <summary>Öffnet eine Projektdatei oder eine Sicherung (<see cref="OpenBackup"/>).</summary>
        /// <exception cref="InvalidDataException">Datei fehlerhaft; das aktuelle Projekt bleibt unverändert.</exception>
        public void OpenProject(string path)
        {
            if (BackupFiles.IsBackup(path))
            {
                OpenBackup(path, BackupFiles.GetProjectPath(path));
                return;
            }

            LoadProject(ProjectSerializer.Load(path));
            MarkAsSaved(path);
            OnPageStatusChanged($"Projekt \"{ProjectName}\" geöffnet.", StatusSeverity.Info);
        }

        /// <summary>
        /// Öffnet eine Sicherung als ungespeichertes Projekt ohne eigene Datei, damit Speichern nach dem Ziel fragt.
        /// </summary>
        /// <param name="targetPath">Vorschlag für das Ziel; null, wenn das Projekt nie gespeichert wurde.</param>
        /// <exception cref="InvalidDataException">Datei fehlerhaft; das aktuelle Projekt bleibt unverändert.</exception>
        public void OpenBackup(string path, string? targetPath)
        {
            LoadProject(ProjectSerializer.Load(path));
            MarkAsUnsaved();
            SetProject(null, Path.GetFileNameWithoutExtension(path), targetPath, isBackup: true);
            OnPageStatusChanged(
                $"Sicherung von \"{ProjectName}\" vom {File.GetLastWriteTime(path):g} geöffnet. Speichern fragt nach dem Ziel.",
                StatusSeverity.Info);
        }

        /// <summary>
        /// Übernimmt ein aus einem EEPROM-Abbild gewonnenes Projekt mit den Vorgaben des Benutzers. Es gilt als ungespeichert
        /// und kennt die Abbild-Datei nicht, damit Speichern nach dem Ziel fragt.
        /// </summary>
        /// <param name="name">Name bis zum ersten Speichern.</param>
        public void OpenImported(ProjectDocument document, string name)
        {
            document.Settings = AppSettings.NewProject;
            LoadProject(document);
            MarkAsUnsaved();
            SetProject(null, name);
        }

        /// <exception cref="IOException">Nicht möglich oder das Ziel ist eine Sicherung oder ein EEPROM-Abbild.</exception>
        public void SaveProject(string path)
        {
            if (BackupFiles.IsBackup(path))
                throw new IOException("Dateien mit den Endungen .shc0 bis .shc9 sind automatischen Sicherungen vorbehalten.");
            if (Path.GetExtension(path).Equals(EepromFile.FileExtension, StringComparison.OrdinalIgnoreCase))
                throw new IOException($"Die Endung {EepromFile.FileExtension} ist EEPROM-Abbildern vorbehalten. Projekte haben die Endung {ProjectSerializer.FileExtension}.");

            string state = ProjectSerializer.Serialize(ExportProject());
            ProjectSerializer.Save(path, state);
            SetSavedState(state);
            SetProject(path);
            OnPageStatusChanged($"Projekt \"{ProjectName}\" gespeichert.", StatusSeverity.Info);
        }

        private void MarkAsSaved(string? path)
        {
            SetSavedState(ProjectSerializer.Serialize(ExportProject()));
            SetProject(path);
        }

        /// <param name="state">Gerade exportierter Stand; der Export hat laufende Eingaben beendet, der Verlauf passt daher dazu.</param>
        private void SetSavedState(string state)
        {
            _savedState = state;
            _savedSnapshot = (_history.Current, GridStepMillimeters);
            UpdateChangeMarks();
        }

        /// <summary>Das Projekt gilt als ungespeichert, bis es gespeichert wird; Undo ändert daran nichts.</summary>
        private void MarkAsUnsaved()
        {
            _savedState = string.Empty;
            _savedSnapshot = null;
            UpdateChangeMarks();
        }

        /// <summary>
        /// Aktualisiert <see cref="HasUnsavedChanges"/> und die Sternchen in Titelleiste und Reitern. Vergleicht nur fertige Stände
        /// des Verlaufs, kostet daher kaum Zeit und berührt keine laufende Aktion.
        /// </summary>
        private void UpdateChangeMarks()
        {
            var current = _history.Current;
            bool isChanged = true;
            IReadOnlySet<int>? changedPages = null;
            if (_savedSnapshot is var (saved, gridStep))
            {
                isChanged = gridStep != GridStepMillimeters || !current.HasSameFileContent(saved);

                // Ergibt sich dieselbe Datei, ist auch eine gelöschte und gleich wieder angelegte Seite nicht geändert
                changedPages = isChanged ? current.FindPagesChangedSince(saved) : new HashSet<int>();
            }

            for (int i = 0; i < _pages.Count; i++)
                ((PageTabHeader)((TabItem)_tabControl.Items[i]).Header).HasUnsavedChanges = changedPages?.Contains(_pages[i].Id) ?? true;

            if (HasUnsavedChanges != isChanged)
            {
                HasUnsavedChanges = isChanged;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasUnsavedChanges)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(WindowTitle)));
            }
        }

        private void SetProject(string? path, string? unsavedName = null, string? targetPath = null, bool isBackup = false)
        {
            _unsavedName = unsavedName;
            _isBackup = isBackup;
            TargetPath = targetPath;
            ProjectPath = path;
        }

        /// <summary>
        /// Letzter abgeschlossener Stand für die automatische Sicherung. Kostet auch bei großen Projekten keine Zeit und
        /// berührt keine laufende Aktion, weil der Verlauf die Seiten schon fertig beschrieben enthält.
        /// </summary>
        public BackupState CaptureForBackup() => new(ProjectSettings, _history.Current, _savedState);

        /// <summary>Beschreibt das gesamte Projekt unabhängig von der Oberfläche. Beendet laufende Eingaben.</summary>
        public ProjectDocument ExportProject()
        {
            _editedHeader?.FinishEdit();
            return CreateDocument(_pages.Select(p => p.Export()));
        }

        private ProjectDocument CreateDocument(IEnumerable<PageDocument> pages) => new()
        {
            Settings = ProjectSettings,
            IoNames = _ioNames.Export(),
            Pages = pages.ToList()
        };

        /// <summary>
        /// Stand des Projekts zum Drucken und Exportieren. Ändert wie <see cref="CheckSchematic"/> nichts, auch nicht
        /// Auswahl oder Ausschnitt; nur eine offene Eingabe des Seitennamens wird übernommen.
        /// </summary>
        /// <returns>null, solange eine Aktion läuft.</returns>
        public PrintSource? CreatePrintSource()
        {
            _editedHeader?.FinishEdit();
            if (IsBlockedByOperation())
                return null;

            return new PrintSource(
                CreateDocument(_pages.Select(p => p.Describe())),
                _pages.Select(p => p.DescribeWireOrder()).ToList(),
                _pages.IndexOf(CurrentPage),
                ProjectName);
        }

        /// <summary>Ergebnis der letzten Schaltplanprüfung für die Meldungsliste.</summary>
        public SchematicCheckViewModel Check { get; } = new();

        /// <summary>
        /// Prüft den Schaltplan und zeigt das Ergebnis in <see cref="Check"/>. Ändert nichts am Projekt und
        /// lässt anders als <see cref="ExportProject"/> auch laufende Eingaben unberührt.
        /// </summary>
        public void CheckSchematic()
        {
            Compile(alwaysExpand: true);
            OnPageStatusChanged($"Schaltplan geprüft: {Check.SummaryText}.",
                Check.ErrorCount > 0 ? StatusSeverity.Error : Check.WarningCount > 0 ? StatusSeverity.Warning : StatusSeverity.Info);
        }

        /// <summary>
        /// Übersetzt den aktuellen, auch ungespeicherten Stand für den Export und ändert dabei wie
        /// <see cref="CheckSchematic"/> nichts am Projekt. Fehler und Warnungen stehen danach in <see cref="Check"/>.
        /// </summary>
        /// <returns>Vollständiges EEPROM-Abbild; null, wenn der Schaltplan Fehler enthält.</returns>
        /// <param name="errorText">Anfang der Meldung in der Statusleiste, falls der Schaltplan Fehler hat.</param>
        public byte[]? CompileImage(string errorText = "EEPROM-Abbild nicht exportiert")
        {
            byte[]? image = Compile(alwaysExpand: false);
            if (image == null)
                OnPageStatusChanged($"{errorText}, der Schaltplan ist fehlerhaft: {Check.SummaryText}.", StatusSeverity.Error);

            return image;
        }

        /// <param name="alwaysExpand">Meldungsliste auch dann aufklappen, wenn es nichts zu beanstanden gibt.</param>
        private byte[]? Compile(bool alwaysExpand)
        {
            // Die Gatterverweise gelten nur für diese Beschreibung, daher gleich in Gatter übersetzen
            var gates = new List<IReadOnlyList<LogicGateBaseViewModel>>();
            var document = CreateDocument(_pages.Select(page =>
            {
                var description = page.Describe(out var pageGates);
                gates.Add(pageGates);
                return description;
            }));

            var result = EepromCompiler.Compile(document);
            Check.ShowResult(
                result.Messages.Select(m => new CheckMessageViewModel(m.Severity, m.Text, m.Locations.Select(Resolve).ToList())).ToList(),
                result.Usage,
                expand: alwaysExpand || result.Messages.Count > 0);
            return result.Image;

            CheckLocation Resolve(MessageLocation location)
            {
                var page = _pages[location.PageIndex];
                return new CheckLocation(page.Id, GetPageLabel(page), location.GateKey is int key ? gates[location.PageIndex][key] : null);
            }
        }

        /// <summary>Springt zur nächsten Fundstelle einer Meldung; ohne Fundstelle geschieht nichts.</summary>
        public void JumpToNextLocation(CheckMessageViewModel message)
        {
            if (Check.MoveToNextLocation(message) is { } location)
                JumpToLocation(location);
            else
                OnPageStatusChanged("Zu dieser Meldung gibt es keine Stelle im Schaltplan.", StatusSeverity.Info);
        }

        /// <summary>
        /// Springt zu einer Fundstelle der Prüfung. Gibt es das Gatter oder die Seite nicht mehr, bleibt die Ansicht unverändert.
        /// </summary>
        public void JumpToLocation(CheckLocation location)
        {
            if (_pages.Find(p => p.Id == location.PageId) is not { } page || !TryShow(location.PageId, location.Gate))
            {
                OnPageStatusChanged(
                    $"{location.Text}: Diese Stelle wurde seit der Prüfung geändert oder gelöscht. F7 prüft den Schaltplan erneut.",
                    StatusSeverity.Warning);
                return;
            }

            string pageText = $"Zeichnung {GetPageLabel(page)}";
            OnPageStatusChanged(location.GateLabel == null ? $"{pageText}." : $"{location.GateLabel} in {pageText}.", StatusSeverity.Info);
        }

        /// <summary>
        /// Ersetzt den gesamten Schaltplan. Der neue Stand wird zuerst vollständig aufgebaut und erst dann übernommen.
        /// </summary>
        /// <param name="wireOrders">Alter der Leitungen je Seite; ohne Angabe zählt die Reihenfolge im Dokument.</param>
        /// <exception cref="InvalidDataException">Beschreibung fehlerhaft; das aktuelle Projekt bleibt unverändert.</exception>
        public void LoadProject(ProjectDocument document, IReadOnlyList<string>? wireOrders = null)
        {
            var grid = new DrawingGrid();
            try
            {
                grid.StepMillimeters = document.Settings.GridStepMillimeters;
            }
            catch (ArgumentOutOfRangeException ex)
            {
                throw new InvalidDataException($"Rastermaß {document.Settings.GridStepMillimeters} mm ist ungültig.", ex);
            }

            if (document.Pages.Count == 0)
                throw new InvalidDataException("Das Projekt enthält keine Zeichnungen.");

            var ioNames = new IoNameTable(document.IoNames);
            var gateFactory = new GateFactory(new IdManager());
            var logicGates = new List<LogicGateBaseModel>();
            var pages = new List<EditorPage>();
            var tabs = new List<TabItem>();
            foreach (var pageDocument in document.Pages)
            {
                var page = CreatePage(_pageCounter++, grid);
                ImportPage(page, pageDocument, gateFactory, logicGates, wireOrders?[pages.Count] ?? string.Empty);
                if (!page.IsEmpty)
                    page.Viewport.ZoomToFitWhenShown();
                pages.Add(page);
                tabs.Add(CreateTab(page));
            }

            if (CreateSignalDirectory(pages).FindDuplicateSource() is string duplicate)
                throw new InvalidDataException($"Das Signal \"{duplicate}\" hat mehr als eine Quelle.");

            // Ab hier wird der neue Stand übernommen
            _editedHeader?.CancelEdit();
            TabDrag.Cancel();
            _currentPage?.ClearTransientVisuals();
            _pendingCutId = null;
            _grid = grid;
            _ioNames = ioNames;
            _gateFactory = gateFactory;
            _logicGates = logicGates;
            _pages = pages;

            UpdateTabs(() =>
            {
                _tabControl.Items.Clear();
                foreach (var tab in tabs)
                    _tabControl.Items.Add(tab);
                _tabControl.Items.Add(_addPageTab);
                _tabControl.SelectedIndex = 0;
            });

            ActivatePage(pages[0]);
            NotifyGridChanged();

            _history.Reset(new ProjectSnapshot(pages.Select(Capture).ToList(), _ioNames.Export()));
            Check.Clear();
            NotifyHistoryChanged();
        }

        private static void ImportPage(EditorPage page, PageDocument document, GateFactory gateFactory, List<LogicGateBaseModel> logicGates, string wireOrder = "")
        {
            page.Import(document, gateDocument =>
            {
                var (model, control) = gateFactory.RestoreGate(gateDocument);
                logicGates.Add(model);
                return control;
            }, wireOrder);
        }

        public bool CanUndo => _history.CanUndo;
        public bool CanRedo => _history.CanRedo;
        public string UndoText => CanUndo ? $"Rückgängig: {_history.UndoDescription}" : "Rückgängig";
        public string RedoText => CanRedo ? $"Wiederholen: {_history.RedoDescription}" : "Wiederholen";

        /// <summary>
        /// Nimmt die letzte Änderung am Schaltplan zurück. Läuft gerade eine Aktion, wird nur diese abgebrochen.
        /// Das Raster ist eine Arbeitseinstellung und nicht Teil des Verlaufs.
        /// </summary>
        public void Undo() => MoveInHistory(_history.UndoTarget, _history.Undo, UndoText, "Nichts rückgängig zu machen.");

        /// <summary>Stellt die zuletzt zurückgenommene Änderung wieder her; eine laufende Aktion wird nur abgebrochen.</summary>
        public void Redo() => MoveInHistory(_history.RedoTarget, _history.Redo, RedoText, "Nichts zu wiederholen.");

        private void MoveInHistory(ProjectSnapshot? target, Action move, string doneMessage, string emptyMessage)
        {
            if (CancelActiveOperation())
                return;

            if (target == null)
            {
                OnPageStatusChanged(emptyMessage, StatusSeverity.Info);
                return;
            }

            if (!TryRestoreState(target))
                return;

            move();
            NotifyHistoryChanged();
            OnPageStatusChanged($"{doneMessage}.", StatusSeverity.Info);
        }

        private static PageSnapshot Capture(EditorPage page) =>
            new(page.Id, ProjectSerializer.SerializePage(page.Describe()), page.DescribeWireOrder());

        private void RecordPageChange(EditorPage page, string description)
        {
            // Ein umbenanntes Signal oder ein Porttausch ändert auch andere Seiten; alles zusammen ergibt einen Schritt
            var snapshots = _pages
                .Where(p => p == page || p.SignalFlags.Any() || p.IoGates.Any())
                .ToDictionary(p => p.Id, Capture);
            RecordState(description, _history.Current.Pages
                .Select(old => snapshots.TryGetValue(old.PageId, out var current) && current != old ? current : old)
                .ToList());
        }

        private void RecordState(string description, IReadOnlyList<PageSnapshot> pages)
        {
            if (_history.Record(description, new ProjectSnapshot(pages, _ioNames.Export())))
            {
                Check.MarkOutdated();
                NotifyHistoryChanged();
            }
        }

        private void NotifyHistoryChanged()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanUndo)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanRedo)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(UndoText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RedoText)));
            UpdateChangeMarks();
        }

        /// <summary>
        /// Stellt einen Stand aus dem Verlauf her. Nur abweichende Seiten werden neu aufgebaut, sie behalten Reiter
        /// und Ausschnitt; angezeigt wird danach eine geänderte Seite. Seiten, die im Stand fehlen, werden entfernt.
        /// Haben sich nur Namen von Ein-/Ausgängen geändert, gilt die Seite mit dem betroffenen Gatter als geändert.
        /// Bei einem Fehler bleibt alles unverändert.
        /// </summary>
        /// <param name="discardedPageId">Seite, deren Inhalt unabhängig vom Verlauf zu verwerfen ist.</param>
        private bool TryRestoreState(ProjectSnapshot target, int? discardedPageId = null)
        {
            var existing = _pages
                .Select((page, index) => (Page: page, Tab: (TabItem)_tabControl.Items[index]))
                .ToDictionary(p => p.Page.Id);
            var ioNames = new IoNameTable(target.IoNames);
            var gateFactory = new GateFactory(new IdManager());
            var logicGates = new List<LogicGateBaseModel>();
            var pages = new List<EditorPage>();
            var tabs = new List<TabItem>();
            var changedPages = new List<EditorPage>();

            try
            {
                foreach (var snapshot in target.Pages)
                {
                    bool exists = existing.TryGetValue(snapshot.PageId, out var old);
                    if (exists && snapshot.PageId != discardedPageId && _history.Current.Pages.Contains(snapshot))
                    {
                        foreach (var model in old.Page.GateModels)
                        {
                            gateFactory.ReserveId(model);
                            logicGates.Add(model);
                        }

                        pages.Add(old.Page);
                        tabs.Add(old.Tab);
                        if (old.Page.IoGates.Any(g => g.PortName != ioNames.GetName(g.Model.GateType, g.Model.Id)))
                            changedPages.Add(old.Page);
                        continue;
                    }

                    var page = CreatePage(snapshot.PageId, _grid);
                    ImportPage(page, ProjectSerializer.DeserializePage(snapshot.Content), gateFactory, logicGates, snapshot.WireOrder);
                    if (exists)
                        page.Viewport.CopyViewFrom(old.Page.Viewport);
                    else if (!page.IsEmpty)
                        page.Viewport.ZoomToFitWhenShown();

                    pages.Add(page);
                    tabs.Add(exists ? old.Tab : CreateTab(page));
                    changedPages.Add(page);
                }
            }
            catch (InvalidDataException ex)
            {
                OnPageStatusChanged($"Der frühere Stand konnte nicht wiederhergestellt werden: {ex.Message}", StatusSeverity.Error);
                return false;
            }

            // Ab hier wird der neue Stand übernommen
            int currentId = _currentPage?.Id ?? -1;
            int currentIndex = _pages.FindIndex(p => p.Id == currentId);
            var activePage = changedPages.Find(p => p.Id == currentId)
                ?? changedPages.FirstOrDefault()
                ?? pages.Find(p => p.Id == currentId)
                ?? pages[Math.Clamp(currentIndex, 0, pages.Count - 1)];

            _ioNames = ioNames;
            _gateFactory = gateFactory;
            _logicGates = logicGates;
            _pages = pages;

            UpdateTabs(() =>
            {
                for (int i = 0; i < tabs.Count; i++)
                {
                    tabs[i].Content = pages[i].Viewport;
                    ((PageTabHeader)tabs[i].Header).Title = pages[i].Title;
                }

                ArrangeTabs(tabs, tabs[pages.IndexOf(activePage)]);
            });

            ActivatePage(activePage);

            // Auch wenn der Inhalt gleich bleibt (abgebrochenes Verschieben), sind die Gatter der Seite neue Objekte
            Check.MarkOutdated();
            return true;
        }

        /// <summary>
        /// Ordnet die Reiter wie angegeben vor "+" an und entfernt übrige. Der ausgewählte wird dabei nie herausgenommen,
        /// damit Anzeige und Tastaturfokus nicht springen: Landete der Fokus auf "+", entstünde eine neue Seite.
        /// </summary>
        private void ArrangeTabs(IReadOnlyList<TabItem> tabs, TabItem selected)
        {
            var items = _tabControl.Items;
            if (!items.Contains(selected))
                items.Insert(0, selected);
            _tabControl.SelectedItem = selected;

            foreach (var removed in items.Cast<TabItem>().Where(t => t != _addPageTab).Except(tabs).ToList())
                items.Remove(removed);

            for (int i = 0; i < tabs.Count; i++)
            {
                if (tabs[i] == selected)
                {
                    // Was noch davor steht, gehört dahinter und wird danach wieder eingefügt
                    while (items[i] != selected)
                        items.RemoveAt(i);
                }
                else if (items[i] != tabs[i])
                {
                    items.Remove(tabs[i]);
                    items.Insert(i, tabs[i]);
                }
            }
        }

        public void AddGateType(GateType gateType)
        {
            _currentNewGateType = gateType;

            // Bei bereits aktivem Platzieren-Modus ändert sich der Modus nicht -> Vorschau und Hinweis hier erneuern
            if (_currentMode == EditMode.AddGate)
            {
                _currentPage?.ClearTransientVisuals();
                UpdateDefaultModeStatus();
                UpdateActivePaletteType();
            }
        }

        /// <summary>Beginnt das Platzieren eines Gattertyps.</summary>
        public void StartPlacing(GateType gateType)
        {
            AddGateType(gateType);
            CurrentEditMode = EditMode.AddGate;
        }

        /// <summary>Beginnt das Setzen von Texten oder das Aufziehen von Rahmen.</summary>
        public void StartPlacing(AnnotationType annotation) =>
            CurrentEditMode = annotation == AnnotationType.Text ? EditMode.AddText : EditMode.AddFrame;

        /// <summary>
        /// Platziert den zuletzt benutzten Gattertyp und blendet dazu die Gatter-Leiste ein. Wurde noch keiner benutzt,
        /// bleibt der Modus unverändert.
        /// </summary>
        public void StartPlacingLastType()
        {
            Palette.IsVisible = true;
            if (_currentNewGateType == GateType.None)
                OnPageStatusChanged(cNoGateTypeText, StatusSeverity.Info);
            else
                StartPlacing(_currentNewGateType);
        }

        /// <summary>
        /// Lässt für die Dauer von <paramref name="runDragDrop"/> genau ein Gatter dieses Typs auf der aktuellen Seite ablegen.
        /// Danach ist immer der Auswahl-Modus aktiv, auch wenn nichts abgelegt wurde.
        /// </summary>
        public void DragGate(GateType gateType, Action runDragDrop)
        {
            StartPlacing(gateType);
            RunDrop(CurrentPage, runDragDrop);
        }

        /// <summary>Wie <see cref="DragGate"/> für einen Text; nach dem Ablegen wird sofort nach seinem Inhalt gefragt.</summary>
        public void DragText(Action runDragDrop)
        {
            StartPlacing(AnnotationType.Text);
            var page = CurrentPage;
            RunDrop(page, runDragDrop);
            page.PlaceDroppedText();
        }

        private void RunDrop(EditorPage page, Action runDragDrop)
        {
            page.AcceptsDrop = true;
            try
            {
                runDragDrop();
            }
            finally
            {
                page.AcceptsDrop = false;
                CurrentEditMode = EditMode.Select;
            }
        }

        /// <summary>
        /// Entfernt beim Zeichnen per Klick die zuletzt gesetzte Ecke. Gibt false zurück, wenn nichts zu tun war.
        /// </summary>
        public bool HandleBackspace()
        {
            return _currentPage != null && _currentPage.RemoveLastCorner();
        }

        public void ZoomToFit() => _currentPage?.ZoomToFit();

        public void ZoomToOriginalSize() => _currentPage?.ZoomToOriginalSize();

        public bool HandleHorizontalWheel(int delta)
        {
            return _currentPage != null && _currentPage.HandleHorizontalWheel(delta);
        }

        public void HandleEscape()
        {
            if (CancelActiveOperation() || _currentPage?.ClearSelection() == true)
                return;

            CurrentEditMode = EditMode.Select;
        }

        public void SelectAll() => _currentPage?.SelectAll();

        /// <summary>Löscht das auf der aktuellen Seite Ausgewählte. Gibt false zurück, wenn nichts zu tun war.</summary>
        public bool DeleteSelection() => _currentPage != null && _currentPage.DeleteSelection();

        /// <summary>Zwischenablage für <see cref="Copy"/>, <see cref="Cut"/> und <see cref="Paste"/>. In Tests ersetzbar.</summary>
        internal ISchematicClipboard Clipboard { get; set; } = new WindowsSchematicClipboard();

        /// <summary>Mausposition auf einer Seite, null außerhalb der Zeichenfläche. In Tests ersetzbar.</summary>
        internal Func<EditorPage, Point?> GetMousePosition { get; set; } = page => page.Viewport.MousePosition;

        /// <summary>Kopiert die Auswahl der aktuellen Seite in die Zwischenablage. Ändert nichts am Projekt.</summary>
        public void Copy()
        {
            if (TryCopy(cutId: null))
                OnPageStatusChanged($"{PageElementText.GetCount(CurrentPage.Selection.Elements)} kopiert.", StatusSeverity.Info);
        }

        /// <summary>Kopiert die Auswahl und löscht sie danach als einen Undo-Schritt; scheitert das Kopieren, bleibt sie erhalten.</summary>
        public void Cut()
        {
            _editedHeader?.FinishEdit();

            var cutId = Guid.NewGuid();
            if (!TryCopy(cutId))
                return;

            _pendingCutId = cutId;
            CurrentPage.RemoveCutSelection();
        }

        private bool TryCopy(Guid? cutId)
        {
            if (IsBlockedByOperation())
                return false;

            if (CurrentPage.Selection.IsEmpty)
            {
                OnPageStatusChanged("Es ist nichts ausgewählt. Zuerst im Auswahl-Modus etwas auswählen.", StatusSeverity.Info);
                return false;
            }

            try
            {
                Clipboard.Write(ProjectSerializer.SerializeFragment(
                    new FragmentDocument { CutId = cutId, Content = CurrentPage.DescribeSelectedPart() }));
                return true;
            }
            catch (ClipboardUnavailableException ex)
            {
                OnPageStatusChanged(ex.Message, StatusSeverity.Error);
                return false;
            }
        }

        /// <summary>
        /// Fügt den Inhalt der Zwischenablage als einen Undo-Schritt in die aktuelle Seite ein und wählt ihn aus.
        /// Ist er ungültig oder reichen die freien IDs nicht, bleibt alles unverändert.
        /// </summary>
        /// <param name="atMouse">An der Mausposition; sonst oder außerhalb der Zeichenfläche in der Mitte des Ausschnitts.</param>
        public void Paste(bool atMouse)
        {
            _editedHeader?.FinishEdit();
            if (IsBlockedByOperation())
                return;

            var page = CurrentPage;
            PageDocument content;
            PastePlan plan;
            try
            {
                if (Clipboard.Read() is not string text)
                {
                    OnPageStatusChanged("Die Zwischenablage enthält keinen kopierten Teil eines Schaltplans.", StatusSeverity.Info);
                    return;
                }

                var fragment = ProjectSerializer.DeserializeFragment(text);
                content = fragment.Content!;
                var bounds = CheckFragment(content);

                bool isFirstPasteAfterCut = fragment.CutId != null && fragment.CutId == _pendingCutId;
                plan = PastePlan.Apply(content, _logicGates, keepsTargetNames: isFirstPasteAfterCut);
                MoveTo(content, bounds, (atMouse ? GetMousePosition(page) : null) ?? page.Viewport.VisibleCenter);

                if (isFirstPasteAfterCut)
                    _pendingCutId = null;
            }
            catch (Exception ex) when (ex is ClipboardUnavailableException or InvalidDataException or InvalidOperationException)
            {
                OnPageStatusChanged($"Nichts eingefügt: {ex.Message}", StatusSeverity.Error);
                return;
            }

            // Nur hier lässt sich das Eingefügte gleich verschieben
            CurrentEditMode = EditMode.Select;

            int feedbackNets = page.FeedbackNetCount;
            page.Insert(content, RestoreGate);
            ShowPasteResult(PageElementText.GetCount(page.Selection.Elements), plan, hasNewFeedback: page.FeedbackNetCount > feedbackNets);
        }

        private bool IsBlockedByOperation()
        {
            if (!CurrentPage.IsOperationRunning)
                return false;

            OnPageStatusChanged("Bitte zuerst die laufende Aktion abschließen oder mit Esc abbrechen.", StatusSeverity.Info);
            return true;
        }

        /// <summary>
        /// Prüft fremden Inhalt wie eine Projektdatei, indem er auf einer eigenen, nie angezeigten Seite aufgebaut wird.
        /// Gibt den Umfang der Gatter, Texte und Rahmen zurück.
        /// </summary>
        /// <exception cref="InvalidDataException">Inhalt fehlerhaft.</exception>
        private Rect CheckFragment(PageDocument content)
        {
            var page = CreatePage(-1, _grid);
            ImportPage(page, content, new GateFactory(new IdManager()), []);
            if (CreateSignalDirectory([page]).FindDuplicateSource() is string duplicate)
                throw new InvalidDataException($"Das Signal \"{duplicate}\" hat mehr als eine Quelle.");

            return page.GetElementBounds();
        }

        /// <summary>
        /// Verschiebt den Inhalt als starre Gruppe mit der Mitte an die gewünschte Stelle. Das Gatter links oben rastet ein,
        /// damit Pins auf dem Raster liegen; ohne Gatter der Text oder Rahmen links oben.
        /// </summary>
        private void MoveTo(PageDocument content, Rect bounds, Point center)
        {
            var origins = content.Gates.Count > 0
                ? content.Gates.Select(g => new Point(g.X, g.Y))
                : content.Frames.Select(f => new Point(f.X, f.Y)).Concat(content.Texts.Select(t => new Point(t.X, t.Y)));
            var anchor = origins.OrderBy(p => p.X).ThenBy(p => p.Y).First();
            var boundsCenter = bounds.TopLeft + new Vector(bounds.Width, bounds.Height) / 2;
            Vector offset = _grid.Snap(anchor + (center - boundsCenter)) - anchor;

            foreach (var gate in content.Gates)
                (gate.X, gate.Y) = Move(gate.X, gate.Y);
            foreach (var frame in content.Frames)
                (frame.X, frame.Y) = Move(frame.X, frame.Y);
            foreach (var text in content.Texts)
                (text.X, text.Y) = Move(text.X, text.Y);

            foreach (var net in content.Nets)
            {
                foreach (var junction in net.Junctions)
                    (junction.X, junction.Y) = Move(junction.X, junction.Y);

                foreach (var segment in net.Segments)
                    segment.Points = segment.Points.Select(p => Move(p.X, p.Y)).Select(p => new PointDocument(p.X, p.Y)).ToList();
            }

            (double X, double Y) Move(double x, double y)
            {
                var moved = DrawingGrid.Clean(new Point(x, y) + offset);
                return (moved.X, moved.Y);
            }
        }

        private void ShowPasteResult(string countText, PastePlan plan, bool hasNewFeedback)
        {
            var notes = new List<string>();
            if (plan.ChangedPortCount > 0)
                notes.Add($"{(plan.ChangedPortCount == 1 ? "1 Port" : $"{plan.ChangedPortCount} Ports")} geändert, weil bereits belegt.");
            if (plan.RenamedSignals.Count > 0)
                notes.Add($"Umbenannt: {string.Join(", ", plan.RenamedSignals.Select(r => $"\"{r.OldName}\" in \"{r.NewName}\""))}.");
            if (plan.UnresolvedTargetCount > 0)
                notes.Add(plan.UnresolvedTargetCount == 1
                    ? "1 Signal-Eingang braucht noch eine Quelle."
                    : $"{plan.UnresolvedTargetCount} Signal-Eingänge brauchen noch eine Quelle.");
            if (hasNewFeedback)
                notes.Add("Rückkopplung ohne Speicherglied – kann die Logik des Controllers blockieren.");

            OnPageStatusChanged(
                string.Join(" ", notes.Prepend($"{countText} eingefügt.")),
                notes.Count > 0 ? StatusSeverity.Warning : StatusSeverity.Info);
        }

        private LogicGateBaseControl RestoreGate(GateDocument document)
        {
            var (model, control) = _gateFactory.RestoreGate(document);
            _logicGates.Add(model);
            return control;
        }

        /// <summary>Solange ein Seitenname eingegeben wird, gehören Tasten wie Esc, Pos1 oder Strg+Z dem Eingabefeld.</summary>
        public bool IsRenamingPage => _editedHeader != null;

        /// <summary>
        /// Bricht das Verschieben eines Reiters, das Umbenennen oder die laufende Aktion der Seite ab.
        /// Gibt false zurück, wenn nichts zu tun war.
        /// </summary>
        private bool CancelActiveOperation()
        {
            if (TabDrag.Cancel())
                return true;

            if (_editedHeader != null)
            {
                _editedHeader.CancelEdit();
                return true;
            }

            return _currentPage != null && _currentPage.CancelActiveOperation();
        }

        /// <summary>Fügt am Ende eine leere Seite als einen Undo-Schritt hinzu und zeigt sie an.</summary>
        public void AddPage()
        {
            // Laufende Eingaben abschließen, damit der Verlauf den aktuellen Stand enthält
            _editedHeader?.FinishEdit();
            _currentPage?.ClearTransientVisuals();

            var page = CreatePage(_pageCounter++, _grid);
            page.Title = ProjectDocument.GetNewPageTitle(_pages.Count);
            var tab = CreateTab(page);
            _pages.Add(page);

            UpdateTabs(() =>
            {
                _tabControl.Items.Insert(_tabControl.Items.IndexOf(_addPageTab), tab);
                _tabControl.SelectedItem = tab;
            });

            // Behielte "+" den Tastaturfokus, würde WPF es bei jeder Rückkehr ins Fenster erneut auswählen
            // und damit jedes Mal eine weitere Seite anlegen
            tab.Focus();

            ActivatePage(page);
            RecordState("Zeichnung hinzugefügt", [.. _history.Current.Pages, Capture(page)]);
        }

        /// <summary>Die letzte Seite kann nicht gelöscht werden, ein Projekt hat immer mindestens eine.</summary>
        public bool IsLastPage => _pages.Count == 1;

        /// <summary>Nummer und Name der Seite, wie <see cref="SignalLocation.PageLabel"/>.</summary>
        public string GetPageLabel(EditorPage page) => $"{_pages.IndexOf(page) + 1}: {page.Title}";

        /// <summary>
        /// Signale, die die Seite mit anderen Seiten verbinden, je eine Zeile mit den betroffenen Seiten.
        /// Leer, wenn keine Verbindung das Löschen verhindert.
        /// </summary>
        public IReadOnlyList<string> GetCrossPageConnections(EditorPage page) => page.SignalFlags
            .SelectMany(flag => flag.Counterparts, (flag, location) => (flag.SignalName, Location: location))
            .Where(c => c.Location.PageId != page.Id)
            .GroupBy(c => c.SignalName!, c => c.Location, SignalFlagModel.NameComparer)
            .Select(g => $"Signal \"{g.Key}\": Zeichnung {string.Join(", ", g.OrderBy(l => l.PageNumber).Select(l => l.PageLabel).Distinct())}")
            .ToList();

        /// <summary>Löscht eine Seite samt Inhalt als einen Undo-Schritt und gibt die IDs ihrer Gatter frei.</summary>
        /// <exception cref="InvalidOperationException">Letzte Seite oder Seite mit Verbindungen zu anderen Seiten.</exception>
        public void DeletePage(EditorPage page)
        {
            // Laufende Eingaben abschließen, damit der Verlauf den aktuellen Stand enthält
            _editedHeader?.FinishEdit();
            _currentPage?.ClearTransientVisuals();

            if (!_pages.Contains(page))
                throw new ArgumentException("Die Zeichnung gehört nicht zum Projekt.", nameof(page));
            if (IsLastPage)
                throw new InvalidOperationException("Die letzte Zeichnung kann nicht gelöscht werden.");
            if (GetCrossPageConnections(page).Count > 0)
                throw new InvalidOperationException("Die Zeichnung ist über Signale mit anderen Zeichnungen verbunden.");

            var remaining = _history.Current.Pages.Where(s => s.PageId != page.Id).ToList();
            if (!TryRestoreState(_history.Current with { Pages = remaining }))
                return;

            RecordState("Zeichnung gelöscht", remaining);
            OnPageStatusChanged($"Zeichnung \"{page.Title}\" gelöscht.", StatusSeverity.Info);
        }

        /// <summary>
        /// Verschiebt eine Seite als einen Undo-Schritt und zeigt sie an. An der bisherigen Stelle ändert sich nichts,
        /// auch kein Verlauf. Alle Seiten behalten Inhalt, Zoom und Ausschnitt.
        /// </summary>
        /// <param name="newIndex">Position nach dem Verschieben.</param>
        public void MovePage(EditorPage page, int newIndex)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(newIndex);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(newIndex, _pages.Count);
            int oldIndex = _pages.IndexOf(page);
            if (oldIndex < 0)
                throw new ArgumentException("Die Zeichnung gehört nicht zum Projekt.", nameof(page));
            if (newIndex == oldIndex)
                return;

            // Laufende Eingaben abschließen, damit der Verlauf den aktuellen Stand enthält
            _editedHeader?.FinishEdit();
            _currentPage?.ClearTransientVisuals();

            var tabs = _tabControl.Items.Cast<TabItem>().Take(_pages.Count).ToList();
            var tab = tabs[oldIndex];
            tabs.RemoveAt(oldIndex);
            tabs.Insert(newIndex, tab);
            _pages.RemoveAt(oldIndex);
            _pages.Insert(newIndex, page);
            UpdateTabs(() => ArrangeTabs(tabs, tab));

            // Beim Schließen des Kontextmenüs ginge der Fokus sonst an den Reiter zurück, der ihn vorher hatte,
            // und WPF wählte diesen aus
            tab.Focus();

            if (page == _currentPage)
                RefreshStatsAndConnections();
            else
                ActivatePage(page);

            var snapshots = _history.Current.Pages.ToDictionary(s => s.PageId);
            RecordState("Zeichnung verschoben", _pages.Select(p => snapshots[p.Id]).ToList());
            OnPageStatusChanged($"Zeichnung \"{page.Title}\" an Position {newIndex + 1} verschoben.", StatusSeverity.Info);
        }

        private TabItem CreateTab(EditorPage page)
        {
            var header = new PageTabHeader(page.Title);
            var tab = new TabItem { Header = header, Content = page.Viewport, Padding = new Thickness(0) };

            header.EditStarted += () =>
            {
                _editedHeader = header;
                OnPageStatusChanged("Zeichnung umbenennen: Enter übernimmt den Namen, Esc bricht ab.", StatusSeverity.Info);
            };
            header.EmptyTitleRejected += () =>
                OnPageStatusChanged("Der Name der Zeichnung darf nicht leer sein.", StatusSeverity.Warning);
            TabDrag.Attach(tab, header);
            header.CanMove = offset => IsPageIndex(_tabControl.Items.IndexOf(tab) + offset);
            header.MoveRequested += offset =>
            {
                int index = _tabControl.Items.IndexOf(tab);
                if (IsPageIndex(index + offset))
                    MovePage(_pages[index], index + offset);
            };
            header.DeleteRequested += () => PageDeletionRequested?.Invoke(_pages[_tabControl.Items.IndexOf(tab)]);
            header.EditEnded += title =>
            {
                _editedHeader = null;
                UpdateDefaultModeStatus();

                // Undo ersetzt die Seite hinter dem Reiter, daher erst jetzt nachschlagen
                if (title != null)
                    RenamePage(_tabControl.Items.IndexOf(tab), title);
            };

            return tab;

            bool IsPageIndex(int index) => index >= 0 && index < _pages.Count;
        }

        private void RenamePage(int index, string title)
        {
            ((PageTabHeader)((TabItem)_tabControl.Items[index]).Header).Title = title;
            _pages[index].Rename(title);

            // Signal-Flaggen zeigen den Namen der Gegenseite
            RefreshStatsAndConnections();
        }

        private static SignalDirectory CreateSignalDirectory(IEnumerable<EditorPage> pages) => new(
            pages.SelectMany((page, index) => page.SignalFlags.Select(flag => new SignalLocation(page.Id, index + 1, page.Title, flag))));

        // Lambda statt Methodenverweis, weil Undo und Laden die GateFactory austauschen
        private IoPortDirectory CreateIoPortDirectory() => new(
            _pages.SelectMany((page, index) => page.IoGates.Select(gate => new IoPortLocation(index + 1, page.Title, gate))),
            _ioNames,
            (gate, id) => _gateFactory.MoveToFreePort(gate, id));

        /// <summary>Tabelle aller Ein-/Ausgänge zum Bearbeiten ihrer Namen. Beendet laufende Eingaben.</summary>
        public IoOverviewViewModel CreateIoOverview()
        {
            _editedHeader?.FinishEdit();
            _currentPage?.ClearTransientVisuals();
            return new IoOverviewViewModel(CreateIoPortDirectory());
        }

        /// <summary>Übernimmt alle in der Tabelle geänderten Namen als einen Undo-Schritt.</summary>
        /// <exception cref="InvalidOperationException">Die Tabelle enthält ungültige Namen.</exception>
        public void ApplyIoOverview(IoOverviewViewModel overview)
        {
            if (!overview.IsValid)
                throw new InvalidOperationException(overview.ErrorText);

            var changes = overview.Rows.Where(r => r.IsChanged).ToList();
            if (changes.Count == 0)
                return;

            foreach (var row in changes)
                _ioNames.SetName(row.Type, row.Id, row.Name);

            RefreshStatsAndConnections();

            // Die Namen stehen nicht in den Seiten, daher bleiben deren Stände gültig
            RecordState("Namen der Ein-/Ausgänge geändert", _history.Current.Pages);
            OnPageStatusChanged($"Namen der Ein-/Ausgänge geändert: {changes.Count}.", StatusSeverity.Info);
        }

        /// <summary>Signalfluss des gesamten Projekts; Signal-Flaggen verbinden dabei die Seiten.</summary>
        private GateGraph BuildGateGraph()
        {
            var graph = new GateGraph();
            foreach (var page in _pages)
                page.AddConnectionsTo(graph);

            foreach (var source in _signals.Sources)
            {
                foreach (var target in _signals.FindTargets(source.Flag.SignalName))
                    graph.Add(source.Flag, target.Flag);
            }

            return graph;
        }

        private void JumpToSignal(SignalLocation location)
        {
            if (TryShow(location.PageId, location.Flag))
                OnPageStatusChanged($"Signal \"{location.Flag.SignalName}\" in Zeichnung {location.PageLabel}.", StatusSeverity.Info);
        }

        /// <summary>
        /// Wechselt zur Seite, rückt das Gatter in die Mitte und hebt es kurz hervor; ohne Gatter nur der Seitenwechsel.
        /// Gibt false zurück und ändert nichts, wenn Seite oder Gatter nicht mehr zum Projekt gehören.
        /// </summary>
        private bool TryShow(int pageId, LogicGateBaseViewModel? gate)
        {
            int index = _pages.FindIndex(p => p.Id == pageId);
            if (index < 0 || (gate != null && !_pages[index].Contains(gate)))
                return false;

            _tabControl.SelectedIndex = index;
            if (gate != null)
                _pages[index].ShowGate(gate);
            return true;
        }

        private EditorPage CreatePage(int id, DrawingGrid grid)
        {
            var viewport = new SchematicViewport();
            viewport.SetGrid(grid.Step, AppSettings.GridDisplay);
            var page = new EditorPage(id, viewport, grid, BuildGateGraph);
            page.GateRequested = GatePlaced;
            page.GatePreviewRequested = CreateGatePreview;
            page.GateViewModelDeleted += GateViewModelDeleted;
            page.GraphChanged += RefreshStatsAndConnections;
            page.StatusChanged += OnPageStatusChanged;
            page.JumpRequested += JumpToSignal;
            page.ToolEndRequested += () => CurrentEditMode = EditMode.Select;
            page.ChangeCompleted += description => RecordPageChange(page, description);
            page.RevertRequested += () => RevertPage(page);
            viewport.ZoomChanged += RefreshZoomText;

            return page;
        }

        /// <summary>Verwirft ein abgebrochenes Verschieben. Die Seite wird dabei neu aufgebaut, die Auswahl bleibt bestehen.</summary>
        private void RevertPage(EditorPage page)
        {
            var selection = page.DescribeSelection();
            if (TryRestoreState(_history.Current, page.Id))
                _pages.Find(p => p.Id == page.Id)?.RestoreSelection(selection);
        }

        private void ActivatePage(EditorPage page)
        {
            if (_currentPage != null)
            {
                _currentPage.ClearTransientVisuals();
                _currentPage.Selection.Clear();
                _currentPage.EditState.IsActivated = false;
            }

            _currentPage = page;
            page.EditState.IsActivated = true;
            page.EditState.EditMode = _currentMode;
            RefreshStatsAndConnections();
            RefreshZoomText();
        }

        /// <summary>Ändert die Reiter, ohne dass die Zwischenzustände als Seitenwechsel ausgewertet werden.</summary>
        private void UpdateTabs(Action update)
        {
            _isUpdatingTabs = true;
            try
            {
                update();
            }
            finally
            {
                _isUpdatingTabs = false;
            }
        }

        private void RefreshZoomText()
        {
            if (_currentPage != null)
                ZoomText = $"Zoom: {_currentPage.Zoom * 100:0} %";
        }

        /// <summary>Zeigt einen Hinweis in der Statusleiste.</summary>
        public void ShowInfo(string message) => OnPageStatusChanged(message, StatusSeverity.Info);

        /// <summary>Zeigt eine Warnung in der Statusleiste.</summary>
        public void ShowWarning(string message) => OnPageStatusChanged(message, StatusSeverity.Warning);

        private void OnPageStatusChanged(string message, StatusSeverity severity)
        {
            StatusText = message;
            StatusSeverity = severity;
        }

        private void RefreshStatsAndConnections()
        {
            _gateConnections.Clear();
            foreach (var page in _pages)
            {
                _gateConnections.AddRange(page.LogicalConnections);
            }

            _signals = CreateSignalDirectory(_pages);
            foreach (var location in _signals.All)
                location.Flag.Update(_signals);

            var ports = CreateIoPortDirectory();
            foreach (var location in ports.All)
                location.Gate.Update(ports);

            Check.UpdatePageLabels(_pages.ToDictionary(p => p.Id, GetPageLabel));

            var graph = BuildGateGraph();
            foreach (var page in _pages)
                page.UpdateFeedback(graph);

            if (_currentPage != null)
            {
                // Offene Signale projektweit, damit sie auf anderen Seiten nicht übersehen werden
                int unresolved = _signals.UnresolvedTargetCount;
                PageStatsText =
                    $"Gatter: {_currentPage.GateCount}  |  " +
                    $"Netze: {_currentPage.NetCount}  |  " +
                    $"Offene Teilnetze: {_currentPage.UndrivenNetCount}  |  " +
                    $"Rückkopplungen: {_currentPage.FeedbackNetCount}" +
                    (unresolved > 0 ? $"  |  Offene Signale: {unresolved}" : string.Empty);
            }
        }

        private void GateViewModelDeleted(LogicGateBaseViewModel viewModel, LogicGateBaseModel model)
        {
            _logicGates.Remove(model);
            _gateFactory.FreeId(model);
        }

        private LogicGateBaseControl? GatePlaced()
        {
            if (_currentNewGateType == GateType.None)
            {
                OnPageStatusChanged(cNoGateTypeText, StatusSeverity.Warning);
                return null;
            }

            try
            {
                (LogicGateBaseModel m, LogicGateBaseControl ct) gate = _gateFactory.CreateGate(_currentNewGateType);
                _logicGates.Add(gate.m);
                return gate.ct;
            }
            catch (Exception ex) when (ex is NotImplementedException or InvalidOperationException)
            {
                OnPageStatusChanged(ex.Message, StatusSeverity.Error);
                return null;
            }
        }

        private LogicGateBaseControl? CreateGatePreview()
        {
            return _currentNewGateType == GateType.None ? null : _gateFactory.CreatePreview(_currentNewGateType);
        }

        private void PageTabSelectChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isUpdatingTabs || !ReferenceEquals(e.OriginalSource, _tabControl))
                return;

            int index = _tabControl.SelectedIndex;
            if (ReferenceEquals(_tabControl.SelectedItem, _addPageTab))
                AddPage();
            else if (index >= 0 && index < _pages.Count)
                ActivatePage(_pages[index]);
        }

        internal void UpdateDefaultModeStatus()
        {
            StatusSeverity = StatusSeverity.Info;
            StatusText = _currentMode switch
            {
                EditMode.Select => "Auswählen: Klick oder Aufziehen wählt aus (Umschalt/Strg erweitert), Ziehen verschiebt, Doppelklick öffnet Einstellungen.",
                EditMode.AddGate => $"Gatter platzieren ({GateTypeInfo.GetDisplayName(_currentNewGateType)}): Auf Zeichenfläche klicken (Esc/Rechtsklick = Zurück).",
                EditMode.AddText => "Text setzen: Auf Zeichenfläche klicken und Text eingeben (Esc/Rechtsklick = Zurück).",
                EditMode.AddFrame => "Rahmen aufziehen: Mit gedrückter Maustaste von Ecke zu Ecke ziehen (Esc/Rechtsklick = Zurück).",
                EditMode.Connect => "Verbinden: Von Pin, Knotenpunkt oder Leitung zu Pin/Leitung ziehen oder nacheinander anklicken (Rechtsklick/Esc = Abbrechen).",
                EditMode.SplitWire => "Leitung teilen: Auf ein gerades Leitungsstück klicken, danach lassen sich beide Stücke getrennt verschieben (Esc/Rechtsklick = Zurück).",
                EditMode.Remove => "Löschen / Trennen: Klick löscht Gatter, Texte und Rahmen (ohne deren Inhalt) oder trennt eine Leitung.",
                _ => "Bereit."
            };
        }
    }
}
