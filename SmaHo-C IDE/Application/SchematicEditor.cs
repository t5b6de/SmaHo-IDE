using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Models.Routing;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.Views.Controls;
using System.ComponentModel;
using System.IO;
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

        private readonly TabItem _addPageTab = new() { Header = "+" };

        private DrawingGrid _grid = new();
        private bool _isUpdatingTabs;

        /// <summary>Stand beim letzten Speichern/Öffnen, Vergleichswert für <see cref="IsModified"/>.</summary>
        private string _savedState = string.Empty;
        private string? _projectPath;

        private EditorPage? _currentPage;
        private int _pageCounter;
        private EditMode _currentMode;
        private GateType _currentNewGateType;

        private string _statusText = "Bereit.";
        private StatusSeverity _statusSeverity = StatusSeverity.Info;
        private string _pageStatsText = string.Empty;
        private string _zoomText = string.Empty;

        public event PropertyChangedEventHandler? PropertyChanged;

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
                    _currentPage.EditState.EditMode = value;
                }

                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentEditMode)));
                UpdateDefaultModeStatus();
            }
        }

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
                NotifyGridChanged();
                OnPageStatusChanged($"{GridText} – vorhandene Elemente rasten erst beim Verschieben ein.", StatusSeverity.Info);
            }
        }

        private void NotifyGridChanged()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GridStepMillimeters)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(GridText)));
        }

        public string GridText => $"Raster: {_grid.StepMillimeters:0.###} mm";

        public SchematicEditor(TabControl tabControl)
        {
            _gateConnections = [];

            _tabControl = tabControl;
            _currentMode = EditMode.Select;

            _tabControl.SelectionChanged += PageTabSelectChanged;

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

        public string ProjectName => ProjectPath == null ? "Unbenannt" : Path.GetFileNameWithoutExtension(ProjectPath);

        public string WindowTitle => $"{ProjectName} – SmaHo IDE";

        /// <summary>True, wenn das Projekt vom zuletzt gespeicherten Stand abweicht.</summary>
        public bool IsModified => ProjectSerializer.Serialize(ExportProject()) != _savedState;

        public void NewProject()
        {
            LoadProject(ProjectDocument.CreateEmpty());
            MarkAsSaved(null);
            UpdateDefaultModeStatus();
        }

        /// <exception cref="InvalidDataException">Datei fehlerhaft; das aktuelle Projekt bleibt unverändert.</exception>
        public void OpenProject(string path)
        {
            LoadProject(ProjectSerializer.Load(path));
            MarkAsSaved(path);
            OnPageStatusChanged($"Projekt \"{ProjectName}\" geöffnet.", StatusSeverity.Info);
        }

        public void SaveProject(string path)
        {
            string state = ProjectSerializer.Serialize(ExportProject());
            ProjectSerializer.Save(path, state);
            _savedState = state;
            ProjectPath = path;
            OnPageStatusChanged($"Projekt \"{ProjectName}\" gespeichert.", StatusSeverity.Info);
        }

        private void MarkAsSaved(string? path)
        {
            _savedState = ProjectSerializer.Serialize(ExportProject());
            ProjectPath = path;
        }

        /// <summary>Beschreibt das gesamte Projekt unabhängig von der Oberfläche.</summary>
        public ProjectDocument ExportProject() => new()
        {
            Settings = new ProjectSettings { GridStepMillimeters = GridStepMillimeters },
            Pages = _pages.Select(p => p.Export()).ToList()
        };

        /// <summary>
        /// Ersetzt den gesamten Schaltplan. Der neue Stand wird zuerst vollständig aufgebaut und erst dann übernommen.
        /// </summary>
        /// <exception cref="InvalidDataException">Beschreibung fehlerhaft; das aktuelle Projekt bleibt unverändert.</exception>
        public void LoadProject(ProjectDocument document)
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
                throw new InvalidDataException("Das Projekt enthält keine Seiten.");

            var gateFactory = new GateFactory(new IdManager());
            var logicGates = new List<LogicGateBaseModel>();
            var pages = new List<EditorPage>();
            var tabs = new List<TabItem>();
            foreach (var pageDocument in document.Pages)
            {
                var (page, tab) = CreatePage(grid);
                page.Import(pageDocument, gateDocument =>
                {
                    var (model, control) = gateFactory.RestoreGate(gateDocument);
                    logicGates.Add(model);
                    return control;
                });
                tab.Header = page.Title;
                pages.Add(page);
                tabs.Add(tab);
            }

            // Ab hier wird der neue Stand übernommen
            _currentPage?.ClearTransientVisuals();
            _grid = grid;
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
        }

        public void AddGateType(GateType gateType)
        {
            _currentNewGateType = gateType;

            // Bei bereits aktivem Platzieren-Modus ändert sich der Modus nicht -> Vorschau und Hinweis hier erneuern
            if (_currentMode == EditMode.AddGate)
            {
                _currentPage?.ClearTransientVisuals();
                UpdateDefaultModeStatus();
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
            if (_currentPage != null && _currentPage.CancelActiveOperation())
                return;

            CurrentEditMode = EditMode.Select;
        }

        private void AddNewPage()
        {
            var (page, tab) = CreatePage(_grid);
            page.Title = "Seite " + (_pages.Count + 1);
            tab.Header = page.Title;
            _pages.Add(page);

            UpdateTabs(() =>
            {
                _tabControl.Items.Insert(_tabControl.Items.IndexOf(_addPageTab), tab);
                _tabControl.SelectedItem = tab;
            });

            ActivatePage(page);
        }

        private (EditorPage Page, TabItem Tab) CreatePage(DrawingGrid grid)
        {
            var viewport = new SchematicViewport();
            var page = new EditorPage(_pageCounter++, viewport, grid);
            page.GateRequested = GatePlaced;
            page.GatePreviewRequested = CreateGatePreview;
            page.GateViewModelDeleted += GateViewModelDeleted;
            page.GraphChanged += RefreshStatsAndConnections;
            page.StatusChanged += OnPageStatusChanged;
            viewport.ZoomChanged += RefreshZoomText;

            return (page, new TabItem { Content = viewport });
        }

        private void ActivatePage(EditorPage page)
        {
            if (_currentPage != null)
            {
                _currentPage.ClearTransientVisuals();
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

            if (_currentPage != null)
            {
                PageStatsText =
                    $"Gatter: {_currentPage.GateCount}  |  " +
                    $"Netze: {_currentPage.NetCount}  |  " +
                    $"Offene Teilnetze: {_currentPage.UndrivenNetCount}  |  " +
                    $"Rückkopplungen: {_currentPage.FeedbackNetCount}";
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
                OnPageStatusChanged("Bitte zuerst ein Gatter über das Werkzeugmenü auswählen.", StatusSeverity.Warning);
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
                AddNewPage();
            else if (index >= 0 && index < _pages.Count)
                ActivatePage(_pages[index]);
        }

        private void UpdateDefaultModeStatus()
        {
            StatusSeverity = StatusSeverity.Info;
            StatusText = _currentMode switch
            {
                EditMode.Select => "Auswählen: Gatter oder Verzweigungspunkte per Drag & Drop verschieben, Doppelklick öffnet Gattereinstellungen.",
                EditMode.AddGate => $"Gatter platzieren ({GateTypeInfo.GetDisplayName(_currentNewGateType)}): Auf Zeichenfläche klicken (Esc = Zurück).",
                EditMode.Connect => "Verbinden: Von Pin, Knotenpunkt oder Leitung zu Pin/Leitung ziehen oder nacheinander anklicken (Rechtsklick/Esc = Abbrechen).",
                EditMode.Remove => "Löschen / Trennen: Auf Gatter klicken (löscht Gatter) oder auf Leitung klicken (trennt Segment/Netz).",
                _ => "Bereit."
            };
        }
    }
}
