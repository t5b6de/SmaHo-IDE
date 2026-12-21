using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Routing;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.Views.Controls;
using System.ComponentModel;
using System.Windows.Controls;

namespace SmaHo_C_IDE.Application
{
    /// <summary>
    /// Haupt-Koordinator des Schaltplaneditors über alle Seiten/Tabs.
    /// </summary>
    public class SchematicEditor : INotifyPropertyChanged
    {
        private readonly GateFactory _gateFactory;
        private readonly IdManager _idManager;
        private readonly List<EditorPage> _pages;
        private readonly List<LogicGateBaseModel> _logicGates;
        private readonly List<GateConnectionModel> _gateConnections;
        private readonly TabControl _tabControl;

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

        public SchematicEditor(TabControl tabControl)
        {
            _idManager = new IdManager();
            _gateFactory = new GateFactory(_idManager);
            _pages = [];
            _logicGates = [];
            _gateConnections = [];

            _tabControl = tabControl;
            _currentMode = EditMode.Select;

            AddNewPage();

            _tabControl.SelectionChanged += PageTabSelectChanged;
            UpdateDefaultModeStatus();
            RefreshStatsAndConnections();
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
            var ti = new TabItem();
            var viewport = new SchematicViewport();

            string pageTitle = "Seite " + (_pages.Count + 1);
            ti.Header = pageTitle;
            ti.Content = viewport;

            if (_currentPage != null)
            {
                _currentPage.ClearTransientVisuals();
                _currentPage.EditState.IsActivated = false;
            }

            _currentPage = new EditorPage(_pageCounter++, viewport)
            {
                Title = pageTitle
            };
            _currentPage.EditState.IsActivated = true;
            _currentPage.EditState.EditMode = _currentMode;
            _currentPage.GateRequested = GatePlaced;
            _currentPage.GatePreviewRequested = CreateGatePreview;
            _currentPage.GateViewModelDeleted += GateViewModelDeleted;
            _currentPage.GraphChanged += RefreshStatsAndConnections;
            _currentPage.StatusChanged += OnPageStatusChanged;
            viewport.ZoomChanged += RefreshZoomText;

            _pages.Add(_currentPage);

            if (_tabControl.Items.Count > 0)
            {
                _tabControl.Items.RemoveAt(_tabControl.Items.Count - 1);
            }

            _tabControl.Items.Add(ti);
            _tabControl.SelectedIndex = _tabControl.Items.Count - 1;

            var plusTab = new TabItem { Header = "+" };
            _tabControl.Items.Add(plusTab);

            RefreshStatsAndConnections();
            RefreshZoomText();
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
            if (sender is not TabControl s || s.SelectedIndex < 0 || s.SelectedIndex >= s.Items.Count)
                return;

            if (s.Items[s.SelectedIndex] is not TabItem ti)
                return;

            if (_currentPage != null)
            {
                _currentPage.ClearTransientVisuals();
                _currentPage.EditState.IsActivated = false;
            }

            if (ti.Header as string == "+")
            {
                AddNewPage();
            }
            else if (s.SelectedIndex < _pages.Count)
            {
                _currentPage = _pages[s.SelectedIndex];
                _currentPage.EditState.IsActivated = true;
                _currentPage.EditState.EditMode = _currentMode;
                RefreshStatsAndConnections();
                RefreshZoomText();
            }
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
