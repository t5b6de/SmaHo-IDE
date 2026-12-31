using SmaHo_C_IDE.EventHandler;
using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Models.Routing;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.ViewModels.Routing;
using SmaHo_C_IDE.ViewModels.Settings;
using SmaHo_C_IDE.Views.Coloring;
using SmaHo_C_IDE.Views;
using SmaHo_C_IDE.Views.Controls;
using SmaHo_C_IDE.Views.Controls.Routing;
using SmaHo_C_IDE.Views.Dialogs;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace SmaHo_C_IDE.Application
{
    /// <summary>
    /// Controller einer einzelnen Zeichenfläche (<see cref="SchematicViewport"/>).
    /// Verwaltet platzierte Gatter, Benutzerinteraktionen und delegiert Netz-/Graph-Operationen an <see cref="NetGraphManager"/>.
    /// </summary>
    public partial class EditorPage
    {
        // Fangradien in Bildschirmeinheiten (siehe HitScale)
        private const double cAnchorHitRadius = 10.0;
        private const double cWireHitRadius = 8.0;
        private const double cLegSnapDistance = 8.0;
        private const double cSnapIndicatorSize = 12.0;
        private const double cMaxHitScale = 2.0;

        public int Id { get; }
        public string Title { get; set; }
        public string Description { get; set; }
        public EditState EditState { get; }

        public Func<LogicGateBaseControl?>? GateRequested;

        /// <summary>Liefert ein Anzeige-Gatter mit Platzhalter-ID für die Vorschau unter dem Mauszeiger.</summary>
        public Func<LogicGateBaseControl?>? GatePreviewRequested;
        public event GateViewModelDeletedEventHandler? GateViewModelDeleted;
        public event Action? GraphChanged;
        public event Action<string, StatusSeverity>? StatusChanged;

        /// <summary>Eine Änderung am Schaltplan ist abgeschlossen (Beschreibung für Undo/Redo); jede Änderung muss dies melden.</summary>
        public event Action<string>? ChangeCompleted;

        /// <summary>Ein Verschieben wurde abgebrochen; der letzte gemeldete Stand der Seite ist wiederherzustellen.</summary>
        public event Action? RevertRequested;

        /// <summary>Zur Gegenstelle einer Signal-Flagge auf dieser oder einer anderen Seite springen.</summary>
        public event Action<SignalLocation>? JumpRequested;

        /// <summary>Das Platzieren oder Teilen soll enden und der Auswahl-Modus zurückkehren.</summary>
        public event Action? ToolEndRequested;

        /// <summary>Aus der Gatter-Leiste wird gerade etwas gezogen; nur dann nimmt die Zeichenfläche etwas an.</summary>
        internal bool AcceptsDrop { get; set; }

        /// <summary>Zeigt den Einstellungsdialog an, true = OK. In Tests ersetzbar.</summary>
        internal Func<GateSettingsViewModelBase, Window?, bool> ShowSettingsDialog { get; set; }

        private readonly List<LogicGateBaseControl> _gates = [];
        private readonly NetGraphManager _netManager;
        private readonly SchematicViewport _viewport;
        private readonly Canvas _canvas;
        private readonly FrameworkElement _surface;

        private const double cClickTolerance = 4.0;

        private const string cJunctionMoved = "Verzweigungspunkt verschoben";
        private const string cWireMoved = "Leitungsführung angepasst";
        private const string cConnected = "Leitung verbunden";

        private bool _isDraggingWire;
        private PreConnectedEndpoint? _dragStartTarget;
        private Point _wireMouseDownPos;

        // Zeichnen per Klick (KiCad-/Eagle-Stil): Klick setzt Ecke, Klick auf gültiges Ziel verbindet,
        // zweiter Klick auf dieselbe Stelle ohne Verbindung bricht ab
        private bool _isClickRouting;
        private readonly List<Point> _wirePoints = [];
        private readonly Stack<int> _wireCornerHistory = new();
        private Point? _lastWireClickPos;
        private JunctionNetNode? _draggingJunction;

        private readonly List<Point> _junctionGuides = [];

        private SegmentDragSession? _segmentDrag;

        /// <summary>Läuft, sobald ein gezogenes Element wirklich bewegt wurde.</summary>
        private ElementMoveSession? _elementMove;
        private string _elementMoveDescription = string.Empty;

        /// <summary>Änderung der Auswahl beim Loslassen; entfällt, wenn stattdessen gezogen wird.</summary>
        private Action? _selectionOnClick;

        private readonly Rectangle _selectionBand;
        private bool _isBandActive;
        private bool _bandExtendsSelection;
        private Point _bandEnd;

        // Erst nach merklicher Mausbewegung verschieben, damit ein bloßer Klick nichts ins Raster zieht
        private Point _selectMouseDownPos;
        private bool _hasDragMoved;

        private const double cGatePreviewOpacity = 0.5;

        // Reine Anzeige: weder in _gates noch im ID-Pool oder Netzgraphen bekannt
        private LogicGateBaseControl? _gatePreview;
        private Point? _lastPlacedGatePos;

        private readonly Polyline _temporaryLine;
        private readonly Ellipse _snapIndicator;
        private readonly SplitMarks _splitMarks = new();

        /// <summary>
        /// Umrechnung von Bildschirm- in Zeichenmaß, damit sich das Fangen bei jedem Zoom gleich anfühlt.
        /// Beim Herauszoomen begrenzt, damit sich die Fangbereiche benachbarter Pins nicht zu weit überlagern.
        /// </summary>
        private double HitScale => Math.Min(1.0 / _viewport.Zoom, cMaxHitScale);
        private double AnchorHitRadius => cAnchorHitRadius * HitScale;
        private double WireHitRadius => cWireHitRadius * HitScale;
        private double GuideSnapDistance => cLegSnapDistance * HitScale;
        private DrawingGrid Grid => EditState.Grid;

        public double Zoom => _viewport.Zoom;
        public SchematicViewport Viewport => _viewport;
        public IEnumerable<LogicGateBaseModel> GateModels => GateViewModels.Select(g => g.Model);
        public IEnumerable<SignalFlagViewModel> SignalFlags => GateViewModels.OfType<SignalFlagViewModel>();
        public IEnumerable<IoGateViewModel> IoGates => GateViewModels.OfType<IoGateViewModel>();
        private IEnumerable<LogicGateBaseViewModel> GateViewModels => _gates.Select(g => g.ViewModel);
        private LogicGateBaseControl? DraggedGate => _gates.Find(g => g.IsDragging);

        /// <summary>Ausgewählte Gatter samt den Leitungen dazwischen sowie Texte und Rahmen.</summary>
        public PageSelection Selection { get; }

        /// <summary>Es wird gerade etwas gezogen oder eine Leitung gezeichnet.</summary>
        public bool IsOperationRunning =>
            _isDraggingWire || _draggingJunction != null || _segmentDrag != null || _isBandActive || DraggedGate != null
            || IsAnnotationOperationRunning;

        public IReadOnlyList<GateConnectionModel> LogicalConnections => _netManager.LogicalConnections;
        public int GateCount => _gates.Count;
        public int NetCount => _netManager.Nets.Count;
        public int UndrivenNetCount => _netManager.Nets.Count(n => !n.IsDriven);
        public int FeedbackNetCount => _netManager.FeedbackCycleNetCount;

        public EditorPage(int id, SchematicViewport viewport, DrawingGrid grid, Func<GateGraph> getProjectGraph)
        {
            _viewport = viewport;
            _canvas = viewport.Canvas;
            _surface = viewport.Surface;
            Id = id;
            EditState = new EditState(grid);
            _netManager = new NetGraphManager(_canvas, grid, getProjectGraph);
            Selection = new PageSelection(() => Elements, _netManager);
            Selection.Changed += UpdateFrameHandles;

            ShowSettingsDialog = (settings, owner) => GateSettingsDialog.ShowFor(settings, owner, _previewedAnnotation);

            _surface.MouseLeftButtonDown += CanvasOnMouseDown;
            _surface.MouseMove += CanvasOnMouseMove;
            _surface.MouseLeftButtonUp += CanvasOnMouseUp;
            _surface.MouseRightButtonDown += CanvasOnMouseRightButtonDown;
            _surface.MouseLeave += CanvasOnMouseLeave;
            _surface.AllowDrop = true;
            _surface.DragEnter += SurfaceOnDragOver;
            _surface.DragOver += SurfaceOnDragOver;
            _surface.DragLeave += (_, _) => RemoveGatePreview();
            _surface.Drop += SurfaceOnDrop;
            _surface.LostMouseCapture += (_, e) =>
            {
                // Maus entzogen (z. B. Fensterwechsel): Das Loslassen käme nie an
                if (e.OriginalSource != _surface)
                    return;

                EndSelectionBand();
                EndFrameDrawing();
                CompleteAnnotationDrag();
            };

            Title = string.Empty;
            Description = string.Empty;

            _temporaryLine = new Polyline
            {
                StrokeThickness = 2,
                StrokeDashArray = [4, 2],
                IsHitTestVisible = false
            };
            _temporaryLine.SetResourceReference(Shape.StrokeProperty, SchemeColors.ActionPreview);
            Panel.SetZIndex(_temporaryLine, 9);

            _snapIndicator = new Ellipse
            {
                Width = cSnapIndicatorSize,
                Height = cSnapIndicatorSize,
                StrokeThickness = 2,
                Fill = Brushes.Transparent,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            _snapIndicator.SetResourceReference(Shape.StrokeProperty, SchemeColors.ActionPreview);
            Panel.SetZIndex(_snapIndicator, 10);
            _canvas.Children.Add(_snapIndicator);
            _canvas.Children.Add(_splitMarks);
            _canvas.Children.Add(_frameHandles);

            _selectionBand = new Rectangle { IsHitTestVisible = false };
            _selectionBand.SetResourceReference(Shape.StrokeProperty, SchemeColors.SelectionOutline);
            _selectionBand.SetResourceReference(Shape.FillProperty, SchemeColors.SelectionBand);
            Panel.SetZIndex(_selectionBand, 11);

            GraphChanged += _viewport.InvalidateExtent;
            _viewport.ViewChanged += OnViewChanged;
        }

        public void ZoomToFit()
        {
            // Die Vorschau gehört nicht zum Inhalt
            RemoveGatePreview();
            _viewport.ZoomToFit();
        }

        public void ZoomToOriginalSize() => _viewport.ZoomToCenter(1.0);

        /// <summary>Waagerechtes Mausrad; wirkt nur, wenn sich die Maus über der Zeichenfläche befindet.</summary>
        public bool HandleHorizontalWheel(int delta)
        {
            if (!_viewport.IsMouseOver)
                return false;

            _viewport.ScrollHorizontallyByWheel(delta);
            return true;
        }

        /// <summary>Beendet laufende Aktionen; bereits Verschobenes bleibt an der erreichten Stelle.</summary>
        public void ClearTransientVisuals()
        {
            string? completedMove = EndMove();
            EndSelectionBand();
            EndFrameDrawing();

            if (_isDraggingWire)
            {
                _canvas.Children.Remove(_temporaryLine);
                _isDraggingWire = false;
                _dragStartTarget = null;
                if (_surface.IsMouseCaptured)
                    _surface.ReleaseMouseCapture();
            }

            _isClickRouting = false;
            _wirePoints.Clear();
            _wireCornerHistory.Clear();
            _lastWireClickPos = null;

            RemoveGatePreview();
            _lastPlacedGatePos = null;

            _surface.Cursor = null;
            _snapIndicator.Visibility = Visibility.Collapsed;
            _splitMarks.Clear();
            _netManager.ClearSegmentHighlight();

            if (completedMove != null)
                ChangeCompleted?.Invoke(completedMove);
        }

        /// <summary>
        /// Beendet das Verschieben von Gatter, Text, Rahmen, Verzweigungspunkt oder Leitung.
        /// Gibt die Beschreibung der Änderung zurück; null, wenn nichts bewegt wurde.
        /// </summary>
        private string? EndMove()
        {
            if (DraggedGate is LogicGateBaseControl gate)
            {
                gate.EndDrag();
                return EndElementMove();
            }

            if (_pressedAnnotation != null || _frameResize != null)
                return EndAnnotationDrag();

            if (_draggingJunction == null && _segmentDrag == null)
                return null;

            string description = _draggingJunction != null ? cJunctionMoved : cWireMoved;
            if (_draggingJunction != null)
                _netManager.CompleteMove();
            _draggingJunction = null;
            _segmentDrag?.End();
            _segmentDrag = null;
            if (_surface.IsMouseCaptured)
                _surface.ReleaseMouseCapture();

            return _hasDragMoved ? description : null;
        }

        private string? EndElementMove()
        {
            if (_elementMove is not { } move)
                return null;

            _elementMove = null;
            move.End();
            _netManager.CompleteMove();
            return _elementMoveDescription;
        }

        /// <summary>Bricht die laufende Aktion ab und nimmt ein begonnenes Verschieben zurück. False, wenn keine lief.</summary>
        public bool CancelActiveOperation()
        {
            bool hadOperation = IsOperationRunning;
            bool hasMoved = EndMove() != null;
            ClearTransientVisuals();
            if (hasMoved)
                RevertRequested?.Invoke();
            if (hadOperation)
                StatusChanged?.Invoke("Aktion abgebrochen.", StatusSeverity.Info);

            return hadOperation;
        }

        private void CanvasOnMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (!EditState.IsActivated)
                return;

            var pos = e.GetPosition(_canvas);

            switch (EditState.EditMode)
            {
                case EditMode.AddGate:
                    // Klicks auf vorhandene Gatter behandelt LogicGateBaseControl
                    if (HandleToolClickOnAnnotation(pos, e.ClickCount))
                        break;

                    // Der zweite Klick eines Doppelklicks kann neben dem eingerasteten neuen Gatter landen
                    if (e.ClickCount < 2)
                        HandlePlaceGate(pos);
                    break;

                case EditMode.AddText:
                    if (!HandleToolClickOnAnnotation(pos, e.ClickCount) && e.ClickCount < 2)
                        PlaceText(pos);
                    break;

                case EditMode.AddFrame:
                    // Ein neuer Rahmen darf auf einem vorhandenen beginnen, erst der Doppelklick öffnet dessen Dialog
                    HandleToolClickOnAnnotation(pos, e.ClickCount);
                    if (e.ClickCount < 2)
                        StartFrame(pos);
                    break;

                case EditMode.Connect:
                    var gate = FindGateControl(e.OriginalSource);
                    if (_isClickRouting)
                    {
                        EditState.ClickedGate = null;
                        HandleRoutingClick(pos, e.ClickCount);
                    }
                    else if (e.ClickCount < 2)
                    {
                        // Doppelklick nach abgeschlossener Verbindung startet keine neue Leitung
                        HandleStartWireDrag(pos);

                        // Beginnt der Klick eine Leitung (Pin), gehört auch der zweite Klick zum Zeichnen
                        EditState.ClickedGate = _isDraggingWire ? null : (object?)gate ?? FindAnnotation(pos);
                    }
                    else if (gate != null && ReferenceEquals(EditState.ClickedGate, gate) && gate.ViewModel.HasSettings)
                    {
                        e.Handled = true;
                        GateSettingsHandler(gate, gate.ViewModel);
                    }
                    else if (gate == null)
                    {
                        TryOpenAnnotationSettings(pos);
                    }
                    break;

                case EditMode.Remove:
                    HandleRemoveAtPoint(pos);
                    break;

                case EditMode.SplitWire:
                    // Klicks auf Gatter behandelt LogicGateBaseControl. Ein Doppelklick teilt nur einmal.
                    if (_netManager.FindSplit(pos, WireHitRadius) == null && HandleToolClickOnAnnotation(pos, e.ClickCount))
                        break;

                    EditState.ClickedGate = null;
                    if (e.ClickCount < 2)
                        HandleSplitAtPoint(pos);
                    break;

                case EditMode.Select:
                    HandleSelectMouseDown(pos, e.ClickCount);
                    break;
            }
        }

        private void CanvasOnMouseMove(object sender, MouseEventArgs e)
        {
            if (!EditState.IsActivated)
                return;

            var pos = e.GetPosition(_canvas);

            if (EditState.EditMode == EditMode.AddGate)
            {
                // Über Vorhandenem würde ein Klick nichts platzieren
                if (IsOccupied(e.OriginalSource, pos))
                    RemoveGatePreview();
                else
                    UpdateGatePreview(pos);
                return;
            }

            if (EditState.EditMode == EditMode.AddText)
            {
                _surface.Cursor = IsOccupied(e.OriginalSource, pos) ? null : Cursors.IBeam;
                return;
            }

            if (EditState.EditMode == EditMode.AddFrame)
            {
                _surface.Cursor = _frameStart == null && FindGateControl(e.OriginalSource) != null ? null : Cursors.Cross;
                UpdateFramePreview(pos);
                return;
            }

            if (EditState.EditMode == EditMode.Select)
            {
                if (_draggingJunction != null || _segmentDrag != null || _isBandActive || IsAnnotationOperationRunning)
                {
                    HandleSelectMouseMove(pos);
                    return;
                }

                UpdateSelectHover(pos, e.OriginalSource);
                return;
            }

            if (EditState.EditMode == EditMode.Connect)
            {
                UpdateConnectHoverAndDrag(pos);
                return;
            }

            if (EditState.EditMode == EditMode.SplitWire)
            {
                UpdateSplitHover(FindGateControl(e.OriginalSource) == null ? pos : null);
                return;
            }

            if (EditState.EditMode == EditMode.Remove)
            {
                var hit = _netManager.FindNearestSegment(pos, WireHitRadius);
                _netManager.SetSegmentHighlight(hit?.Net, hit?.Segment, hit != null ? SchemeColors.DeletionPreview : null);
            }
        }

        internal void HandleSelectMouseMove(Point pos)
        {
            if (!_hasDragMoved && IsSameClickPosition(pos, _selectMouseDownPos))
                return;

            _hasDragMoved = true;

            if (_draggingJunction != null)
            {
                _draggingJunction.SetPosition(SnapToGridOrGuides(pos, _junctionGuides));
                ShowSnapIndicator(_draggingJunction.Position, SchemeColors.ActionPreview);
            }

            _segmentDrag?.Move(pos, GuideSnapDistance);
            MoveAnnotationOrHandle(pos);

            if (_isBandActive)
                UpdateSelectionBand(pos);
        }

        private Point SnapToGridOrGuides(Point pos, IReadOnlyCollection<Point> guides)
        {
            return new Point(
                Grid.Snap(pos.X, guides.Select(g => g.X), GuideSnapDistance),
                Grid.Snap(pos.Y, guides.Select(g => g.Y), GuideSnapDistance));
        }

        /// <summary>Verbindungsziel unter der Maus; Abzweige richten sich an der gerade gezeichneten Leitung aus.</summary>
        private PreConnectedEndpoint? FindConnectTarget(Point pos)
        {
            Point? alignWith = _isDraggingWire && _wirePoints.Count > 0 ? _wirePoints[^1] : null;
            return _netManager.FindConnectTarget(pos, GateViewModels, AnchorHitRadius, WireHitRadius, alignWith);
        }

        private void CanvasOnMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!EditState.IsActivated)
                return;

            if (_isBandActive)
            {
                CompleteSelectionBand();
                return;
            }

            if (_frameStart != null)
            {
                CompleteFrame();
                return;
            }

            if (_pressedAnnotation != null || _frameResize != null)
            {
                bool isClick = _pressedAnnotation != null && !_hasDragMoved;
                CompleteAnnotationDrag();
                if (isClick)
                    CompleteElementClick();
                return;
            }

            if (_draggingJunction != null || _segmentDrag != null)
            {
                string description = _draggingJunction != null ? cJunctionMoved : cWireMoved;
                ClearTransientVisuals();
                StatusChanged?.Invoke($"{description}.", StatusSeverity.Info);
                return;
            }

            if (!_isDraggingWire || _isClickRouting)
                return;

            HandleWireMouseUp(e.GetPosition(_canvas));
        }

        internal void HandleWireMouseUp(Point endPos)
        {
            // Nur geklickt (nicht gezogen) -> Zeichnen per Klick beginnen
            if (IsSameClickPosition(endPos, _wireMouseDownPos))
            {
                _isClickRouting = true;
                _lastWireClickPos = _wireMouseDownPos;
                if (_surface.IsMouseCaptured)
                    _surface.ReleaseMouseCapture();
                StatusChanged?.Invoke(
                    "Leitung zeichnen: Klick auf Pin/Knoten/Leitung verbindet, Klick ins Leere setzt Ecke, Rücktaste entfernt letzte Ecke, Doppelklick/Esc/Rechtsklick bricht ab.",
                    StatusSeverity.Info);
                return;
            }

            var endTarget = FindConnectTarget(endPos);
            var startTarget = _dragStartTarget;
            var route = endTarget != null ? BuildPendingRoute(endPos, endTarget) : null;

            _canvas.Children.Remove(_temporaryLine);
            _isDraggingWire = false;
            _dragStartTarget = null;
            _snapIndicator.Visibility = Visibility.Collapsed;
            _netManager.ClearSegmentHighlight();

            if (_surface.IsMouseCaptured)
                _surface.ReleaseMouseCapture();

            if (startTarget == null || endTarget == null || route == null)
            {
                StatusChanged?.Invoke("Verbindung verworfen (kein gültiges Ziel gefunden).", StatusSeverity.Info);
                return;
            }

            if (_netManager.TryConnect(startTarget, endTarget, route, out string msg, out StatusSeverity severity))
            {
                GraphChanged?.Invoke();
                ChangeCompleted?.Invoke(cConnected);
            }

            StatusChanged?.Invoke(msg, severity);
        }

        private void CanvasOnMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!EditState.IsActivated)
                return;

            if (CancelActiveOperation())
            {
                e.Handled = true;
            }
            else if (EditState.EditMode is EditMode.AddGate or EditMode.AddText or EditMode.AddFrame or EditMode.SplitWire)
            {
                ToolEndRequested?.Invoke();
                e.Handled = true;
            }
        }

        private void SurfaceOnDragOver(object sender, DragEventArgs e)
        {
            e.Handled = true;
            if (CanDrop(e))
            {
                e.Effects = DragDropEffects.Copy;
                if (EditState.EditMode == EditMode.AddGate)
                    UpdateGatePreview(e.GetPosition(_canvas));
            }
            else
            {
                e.Effects = DragDropEffects.None;
                RemoveGatePreview();
            }
        }

        /// <summary>
        /// Setzt das gezogene Gatter wie ein Klick, danach ist wieder der Auswahl-Modus aktiv. Bei einem Text wird nur die
        /// Stelle gemerkt, siehe <see cref="PlaceDroppedText"/>.
        /// </summary>
        private void SurfaceOnDrop(object sender, DragEventArgs e)
        {
            e.Handled = true;
            if (!CanDrop(e))
            {
                e.Effects = DragDropEffects.None;
                return;
            }

            // Zuerst den Modus wechseln, damit in der Statuszeile das Ergebnis des Platzierens stehen bleibt
            AcceptsDrop = false;
            bool isText = EditState.EditMode == EditMode.AddText;
            ToolEndRequested?.Invoke();
            if (isText)
                _droppedTextPos = e.GetPosition(_canvas);
            else
                HandlePlaceGate(e.GetPosition(_canvas));
        }

        /// <summary>Wie beim Klicken wird nichts auf Vorhandenes gesetzt.</summary>
        private bool CanDrop(DragEventArgs e) =>
            AcceptsDrop && EditState.IsActivated && !IsOccupied(e.OriginalSource, e.GetPosition(_canvas));

        /// <summary>An der Stelle liegt ein Gatter, ein Text oder der Rand oder Titel eines Rahmens.</summary>
        private bool IsOccupied(object? originalSource, Point pos) =>
            FindGateControl(originalSource) != null || FindAnnotation(pos) != null;

        private void CanvasOnMouseLeave(object sender, MouseEventArgs e)
        {
            RemoveGatePreview();

            if (!_isDraggingWire && _draggingJunction == null && _segmentDrag == null && !IsAnnotationOperationRunning)
            {
                _snapIndicator.Visibility = Visibility.Collapsed;
                _splitMarks.Clear();
                _netManager.ClearSegmentHighlight();
                _surface.Cursor = null;
            }
        }

        private void HandlePlaceGate(Point pos)
        {
            var control = GateRequested?.Invoke();
            if (control == null)
                return;

            AddGateControl(control);
            CenterGateAt(control, pos);
            RemoveGatePreview();
            _lastPlacedGatePos = pos;
            GraphChanged?.Invoke();
            ChangeCompleted?.Invoke("Gatter platziert");
            StatusChanged?.Invoke(
                control.ViewModel is SignalFlagViewModel flag
                    ? $"{GateTypeInfo.GetDisplayName(flag.Model.GateType)} platziert – per Doppelklick {(flag.IsSource ? "benennen" : "das Signal wählen")}."
                    : "Gatter platziert.",
                StatusSeverity.Info);
        }

        private void AddGateControl(LogicGateBaseControl control)
        {
            control.EditState = EditState;
            control.DeletionRequested += GateDeletionHandler;
            control.SettingsRequested += GateSettingsHandler;
            control.MoveCompleted += GateMovedHandler;
            control.Pressed += GatePressedHandler;
            control.Clicked += GateClickedHandler;
            control.Dragged += GateDraggedHandler;
            if (control is SignalFlagControl flag)
                flag.JumpRequested += SignalJumpHandler;

            _gates.Add(control);
            _canvas.Children.Add(control);
        }

        public void Rename(string title)
        {
            Title = title;
            ChangeCompleted?.Invoke("Zeichnung umbenannt");
        }

        /// <summary>Beschreibt die Seite für das Projektmodell.</summary>
        public PageDocument Export()
        {
            // Laufende Aktionen (z. B. Verschieben einer Leitung) sauber beenden
            ClearTransientVisuals();
            return Describe();
        }

        /// <summary>Wie <see cref="Export"/>, ohne laufende Aktionen oder Vorschauen anzutasten.</summary>
        public PageDocument Describe() => Describe(out _);

        /// <param name="gates">Gatter zu den Gatterverweisen (Index = <see cref="GateDocument.Key"/>) genau dieser Beschreibung.</param>
        public PageDocument Describe(out IReadOnlyList<LogicGateBaseViewModel> gates)
        {
            gates = GateViewModels.ToList();
            var page = new PageDocument { Title = Title, Description = Description };
            var gateKeys = DescribeGates(gates, page);
            page.Nets = _netManager.Export(gateKeys);
            page.Frames = _frames.Select(f => f.Describe()).ToList();
            page.Texts = _texts.Select(t => t.Describe()).ToList();
            return page;
        }

        /// <summary>Alter der Leitungen zum gleichzeitigen <see cref="Describe()"/>, nur für den Undo-Verlauf.</summary>
        public string DescribeWireOrder() => _netManager.DescribeDrawOrder();

        /// <summary>
        /// Beschreibt nur das Ausgewählte und die Leitungen dazwischen, ohne Angaben zur Seite. Der Inhalt eines Rahmens
        /// gehört nur dazu, wenn er selbst ausgewählt ist.
        /// </summary>
        public PageDocument DescribeSelectedPart()
        {
            var part = new PageDocument();
            var gateKeys = DescribeGates(Selection.Gates.Select(g => g.ViewModel), part);
            part.Nets = _netManager.Export(Selection.Wires, gateKeys);
            part.Frames = Selection.Elements.OfType<FrameAnnotation>().Select(f => f.Describe()).ToList();
            part.Texts = Selection.Elements.OfType<TextAnnotation>().Select(t => t.Describe()).ToList();
            return part;
        }

        private static Dictionary<LogicGateBaseViewModel, int> DescribeGates(IEnumerable<LogicGateBaseViewModel> gates, PageDocument page)
        {
            var gateKeys = new Dictionary<LogicGateBaseViewModel, int>();
            foreach (var gate in gates)
            {
                int key = gateKeys.Count;
                gateKeys.Add(gate, key);

                var document = new GateDocument
                {
                    Key = key,
                    Type = gate.Model.GateType,
                    Id = gate.Model.HasControllerId ? gate.Model.Id : null,
                    X = gate.CurrentPosition.X,
                    Y = gate.CurrentPosition.Y
                };
                gate.Model.WriteSettings(document);
                page.Gates.Add(document);
            }

            return gateKeys;
        }

        /// <summary>Baut den Inhalt einer neuen, leeren Seite aus dem Projektmodell auf.</summary>
        /// <param name="wireOrder">Aus <see cref="DescribeWireOrder"/>; leer, wenn unbekannt.</param>
        /// <exception cref="InvalidDataException">Die Beschreibung ist fehlerhaft; die Seite ist dann zu verwerfen.</exception>
        public void Import(PageDocument page, Func<GateDocument, LogicGateBaseControl> restoreGate, string wireOrder = "")
        {
            Title = page.Title;
            Description = page.Description;
            AddContent(page, restoreGate, wireOrder);
        }

        /// <summary>Fügt bereits geprüften Inhalt als eine Änderung hinzu und wählt ihn aus.</summary>
        public void Insert(PageDocument content, Func<GateDocument, LogicGateBaseControl> restoreGate)
        {
            var existing = Elements.ToHashSet();
            AddContent(content, restoreGate);

            Selection.Set(Elements.Where(e => !existing.Contains(e)));
            GraphChanged?.Invoke();
            ChangeCompleted?.Invoke(GetActionText(Selection.Elements, "eingefügt"));
        }

        /// <summary>Beschreibung für den Verlauf: "Rahmen gelöscht", bei mehreren Elementen "Auswahl gelöscht".</summary>
        private static string GetActionText(IReadOnlyList<IPageElement> elements, string action) =>
            $"{(elements.Count > 1 ? "Auswahl" : PageElementText.GetName(elements[0]))} {action}";

        /// <summary>Umfang aller Gatter, Texte und Rahmen ohne Leitungen; <see cref="Rect.Empty"/>, wenn es keine gibt.</summary>
        public Rect GetElementBounds() => Elements.Aggregate(Rect.Empty, (bounds, element) => Rect.Union(bounds, element.Bounds));

        private void AddContent(PageDocument page, Func<GateDocument, LogicGateBaseControl> restoreGate, string wireOrder = "")
        {
            var gates = new Dictionary<int, LogicGateBaseViewModel>();
            foreach (var document in page.Gates)
            {
                var control = restoreGate(document);
                if (!gates.TryAdd(document.Key, control.ViewModel))
                    throw new InvalidDataException($"Gatterverweis {document.Key} ist doppelt vorhanden.");

                AddGateControl(control);
                control.SetPosition(document.X, document.Y);
            }

            _netManager.Import(page.Nets, gates, wireOrder);

            foreach (var frame in page.Frames)
                AddAnnotation(new FrameAnnotation(AnnotationRules.Check(frame)));
            foreach (var text in page.Texts)
                AddAnnotation(new TextAnnotation(AnnotationRules.Check(text)));
        }

        public void AddConnectionsTo(GateGraph graph) => _netManager.AddConnectionsTo(graph);

        public void UpdateFeedback(GateGraph projectGraph) => _netManager.UpdateFeedback(projectGraph);

        public bool Contains(LogicGateBaseViewModel gate) => GateViewModels.Contains(gate);

        /// <summary>Rückt ein Gatter in die Bildmitte und lässt es kurz blinken.</summary>
        public void ShowGate(LogicGateBaseViewModel gate)
        {
            var control = _gates.Find(c => ReferenceEquals(c.ViewModel, gate));
            if (control == null)
                return;

            EditState.ClickedGate = null;
            _viewport.CenterOnWhenShown(gate.CurrentPosition + new Vector(control.Width / 2, control.Height / 2));
            control.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1.0, 0.25, TimeSpan.FromMilliseconds(200))
            {
                AutoReverse = true,
                RepeatBehavior = new RepeatBehavior(3),
                FillBehavior = FillBehavior.Stop
            });
        }

        private void CenterGateAt(LogicGateBaseControl control, Point pos)
        {
            Point origin = Grid.Snap(new Point(pos.X - (control.Width / 2), pos.Y - (control.Height / 2)));
            control.SetPosition(origin.X, origin.Y);
        }

        /// <summary>
        /// Zeigt das zu platzierende Gatter halbtransparent an der Stelle, an der es ein Klick absetzen würde.
        /// </summary>
        private void UpdateGatePreview(Point pos)
        {
            // Direkt nach dem Platzieren würde die Vorschau das neue Gatter verdecken
            if (_lastPlacedGatePos is Point placed && IsSameClickPosition(pos, placed))
                return;

            _lastPlacedGatePos = null;

            if (_gatePreview == null)
            {
                _gatePreview = GatePreviewRequested?.Invoke();
                if (_gatePreview == null)
                    return;

                _gatePreview.IsHitTestVisible = false;
                _gatePreview.Opacity = cGatePreviewOpacity;
                Panel.SetZIndex(_gatePreview, 8);
                _canvas.Children.Add(_gatePreview);
            }

            CenterGateAt(_gatePreview, pos);
        }

        private void RemoveGatePreview()
        {
            if (_gatePreview == null)
                return;

            _canvas.Children.Remove(_gatePreview);
            _gatePreview = null;
        }

        private void OnViewChanged()
        {
            UpdateFrameHandles();

            // Beim Zoomen/Scrollen bleibt die Maus stehen, die Zeichenfläche darunter nicht
            if (_gatePreview != null)
                UpdateGatePreview(Mouse.GetPosition(_canvas));
            else if (_splitMarks.IsActive && EditState.EditMode == EditMode.SplitWire)
                UpdateSplitHover(Mouse.GetPosition(_canvas));
            else if (_isBandActive && _hasDragMoved)
                UpdateSelectionBand(Mouse.GetPosition(_canvas));
            else if (_framePreview != null)
                UpdateFramePreview(Mouse.GetPosition(_canvas));
        }

        private bool IsSameClickPosition(Point a, Point b)
        {
            return (a - b).Length * _viewport.Zoom < cClickTolerance;
        }

        internal void HandleStartWireDrag(Point pos)
        {
            var startTarget = FindConnectTarget(pos);
            if (startTarget == null)
            {
                StatusChanged?.Invoke("Zum Verbinden auf einen Pin, Knotenpunkt oder eine Leitung klicken und ziehen.", StatusSeverity.Info);
                return;
            }

            _dragStartTarget = startTarget;
            _isDraggingWire = true;
            _wireMouseDownPos = pos;
            _wirePoints.Clear();
            _wirePoints.Add(startTarget.SnapPoint);
            _wireCornerHistory.Clear();

            _temporaryLine.Points = [startTarget.SnapPoint, startTarget.SnapPoint];
            _temporaryLine.SetResourceReference(Shape.StrokeProperty, SchemeColors.ActionPreview);

            if (!_canvas.Children.Contains(_temporaryLine))
                _canvas.Children.Add(_temporaryLine);

            _surface.CaptureMouse();
        }

        private void HandleRemoveAtPoint(Point pos)
        {
            var hit = _netManager.FindNearestSegment(pos, WireHitRadius);
            if (hit == null)
            {
                if (FindAnnotation(pos) is { } annotation)
                    DeleteElements([annotation]);
                return;
            }

            _netManager.RemoveSegment(hit.Value.Net, hit.Value.Segment);
            GraphChanged?.Invoke();
            ChangeCompleted?.Invoke("Leitung getrennt");
            StatusChanged?.Invoke("Leitung getrennt.", StatusSeverity.Info);
        }

        /// <summary>
        /// Zeigt alle Teilungsstellen der Seite und dazu die, die ein Klick anlegen würde (rot, wenn es dort nicht geht).
        /// </summary>
        /// <param name="pos">Mausposition; null, wenn ein Klick dort keine Leitung träfe.</param>
        internal void UpdateSplitHover(Point? pos)
        {
            var split = pos is Point p ? _netManager.FindSplit(p, WireHitRadius) : null;
            _splitMarks.Show(
                _netManager.Nets.SelectMany(n => n.Segments),
                HitScale,
                split == null ? null : new SplitPreview(split.Point, split.IsHorizontal, split.Refusal == null));

            bool isPossible = split is { Refusal: null };
            _netManager.SetSegmentHighlight(split?.Net, split?.Segment, isPossible ? SchemeColors.ActionPreview : null);
            _surface.Cursor = split == null ? null : isPossible ? Cursors.Cross : Cursors.No;
        }

        internal void HandleSplitAtPoint(Point pos)
        {
            if (_netManager.FindSplit(pos, WireHitRadius) is not { } split)
            {
                StatusChanged?.Invoke("Zum Teilen auf ein gerades Leitungsstück klicken.", StatusSeverity.Info);
                return;
            }

            if (split.Refusal != null)
            {
                StatusChanged?.Invoke(split.Refusal, StatusSeverity.Warning);
                return;
            }

            split.Segment.SplitLeg(split.LegIndex, split.Point);
            UpdateSplitHover(pos);
            ChangeCompleted?.Invoke("Leitung geteilt");
            StatusChanged?.Invoke("Leitung geteilt. Beide Stücke lassen sich im Auswahl-Modus getrennt verschieben.", StatusSeverity.Info);
        }

        internal void HandleSelectMouseDown(Point pos, int clickCount = 1)
        {
            _selectMouseDownPos = pos;
            _hasDragMoved = false;
            _splitMarks.Clear();

            if (clickCount >= 2 && !EditState.IsExtendingSelection && TryOpenAnnotationSettings(pos))
                return;

            EditState.ClickedGate = null;
            if (TryStartResize(pos))
                return;

            var junctionHit = _netManager.FindNearestJunction(pos, AnchorHitRadius);
            if (junctionHit != null)
            {
                _draggingJunction = junctionHit.Value.Junction;

                // Achsen der Nachbarknoten, damit Leitungen zu Pins neben dem Raster gerade bleiben können
                _junctionGuides.Clear();
                _junctionGuides.AddRange(junctionHit.Value.Net
                    .GetIncidentSegments(_draggingJunction)
                    .Select(s => s.GetOther(_draggingJunction).Position));

                _netManager.ClearSegmentHighlight();
                ShowSnapIndicator(_draggingJunction.Position, SchemeColors.ActionPreview);
                _surface.Cursor = Cursors.SizeAll;
                _surface.CaptureMouse();
                return;
            }

            var segHit = _netManager.FindNearestSegment(pos, WireHitRadius);
            if (segHit != null)
            {
                _segmentDrag = SegmentDragSession.Begin(segHit.Value.Net, segHit.Value.Segment, segHit.Value.SubSegmentIndex, Grid);
                _netManager.SetSegmentHighlight(_segmentDrag.Net, _segmentDrag.Segment, SchemeColors.ActionPreview);
                _surface.Cursor = _segmentDrag.IsHorizontal ? Cursors.SizeNS : Cursors.SizeWE;
                _surface.CaptureMouse();
                return;
            }

            if (TryPressAnnotation(pos))
                return;

            _isBandActive = true;
            _bandExtendsSelection = EditState.IsExtendingSelection;
            _surface.CaptureMouse();
        }

        private void UpdateSelectionBand(Point pos)
        {
            _bandEnd = pos;
            var area = new Rect(_selectMouseDownPos, pos);
            _selectionBand.Width = area.Width;
            _selectionBand.Height = area.Height;
            _selectionBand.StrokeThickness = 1.0 / _viewport.Zoom;
            Canvas.SetLeft(_selectionBand, area.X);
            Canvas.SetTop(_selectionBand, area.Y);

            if (!_canvas.Children.Contains(_selectionBand))
                _canvas.Children.Add(_selectionBand);
        }

        /// <summary>Wählt aus, was vollständig im Rahmen liegt; ein bloßer Klick ins Leere hebt die Auswahl auf.</summary>
        private void CompleteSelectionBand()
        {
            bool wasDragged = _hasDragMoved;
            bool extend = _bandExtendsSelection;
            var area = new Rect(_selectMouseDownPos, _bandEnd);
            EndSelectionBand();

            if (wasDragged)
            {
                var enclosed = Elements.Where(e => area.Contains(e.Bounds));
                Select(extend ? Selection.Elements.Concat(enclosed) : enclosed);
            }
            else if (!extend)
            {
                Select([]);
            }
        }

        private void EndSelectionBand()
        {
            if (!_isBandActive)
                return;

            _isBandActive = false;
            _canvas.Children.Remove(_selectionBand);
            if (_surface.IsMouseCaptured)
                _surface.ReleaseMouseCapture();
        }

        /// <summary>Ändert die Auswahl auf Wunsch des Benutzers und meldet das Ergebnis in der Statuszeile.</summary>
        private void Select(IEnumerable<IPageElement> elements)
        {
            bool wasEmpty = Selection.IsEmpty;
            Selection.Set(elements);
            if (Selection.IsEmpty && wasEmpty)
                return;

            StatusChanged?.Invoke(
                Selection.IsEmpty
                    ? "Auswahl aufgehoben."
                    : $"{PageElementText.GetCount(Selection.Elements)} ausgewählt: Ziehen verschiebt, Entf löscht, Esc hebt die Auswahl auf.",
                StatusSeverity.Info);
        }

        /// <summary>Wählt im Auswahl-Modus alle Gatter, Texte und Rahmen der Seite aus; während einer laufenden Aktion ohne Wirkung.</summary>
        public void SelectAll()
        {
            if (EditState.EditMode == EditMode.Select && !IsOperationRunning)
                Select(Elements);
        }

        /// <summary>Hebt die Auswahl auf (Esc). False, wenn nichts ausgewählt war.</summary>
        public bool ClearSelection()
        {
            if (Selection.IsEmpty)
                return false;

            Select([]);
            return true;
        }

        /// <summary>Löscht das Ausgewählte als einen Schritt. False, wenn nichts ausgewählt ist oder eine Aktion läuft.</summary>
        public bool DeleteSelection()
        {
            if (Selection.IsEmpty || IsOperationRunning)
                return false;

            DeleteElements(Selection.Elements);
            return true;
        }

        /// <summary>Wie <see cref="DeleteSelection"/>, nachdem die Auswahl in die Zwischenablage kopiert wurde.</summary>
        public void RemoveCutSelection() => DeleteElements(Selection.Elements, "ausgeschnitten");

        /// <summary>
        /// Auswahl als Positionen in der Liste aller Elemente, um sie nach dem Neuaufbau desselben Standes mit
        /// <see cref="RestoreSelection"/> wiederherzustellen.
        /// </summary>
        internal IReadOnlyList<int> DescribeSelection() =>
            Elements.Select((e, i) => (e.IsSelected, Index: i)).Where(e => e.IsSelected).Select(e => e.Index).ToList();

        internal void RestoreSelection(IEnumerable<int> indexes)
        {
            var elements = Elements.ToList();
            Selection.Set(indexes.Select(i => elements[i]));
        }

        private void GatePressedHandler(LogicGateBaseControl sender, bool extend) => PressElement(sender, extend);

        private void GateClickedHandler(LogicGateBaseControl sender) => CompleteElementClick();

        private void GateDraggedHandler(LogicGateBaseControl sender, Vector distance) => MoveElement(sender, distance);

        /// <summary>Wählt ein angeklicktes Element aus; was erst beim Loslassen gilt, übernimmt <see cref="CompleteElementClick"/>.</summary>
        private void PressElement(IPageElement element, bool extend)
        {
            _selectionOnClick = null;
            if (!element.IsSelected)
                Select(extend ? Selection.Elements.Append(element) : [element]);
            else if (extend)
                _selectionOnClick = () => Select(Selection.Elements.Where(e => e != element));
            else if (Selection.Elements.Count > 1)
                _selectionOnClick = () => Select([element]);
        }

        private void CompleteElementClick()
        {
            _selectionOnClick?.Invoke();
            _selectionOnClick = null;
        }

        /// <param name="distance">Bereits eingerasteter Weg des gezogenen Elements seit dem Beginn.</param>
        private void MoveElement(IPageElement element, Vector distance)
        {
            if (_elementMove == null)
            {
                if (distance == default)
                    return;

                IReadOnlyList<IPageElement> grabbed = element.IsSelected ? Selection.Elements : [element];
                _elementMove = new ElementMoveSession(GetMovedElements(grabbed), _netManager);
                _elementMoveDescription = GetActionText(grabbed, "verschoben");
            }

            _elementMove.MoveTo(distance);
            UpdateFrameHandles();
        }

        private void UpdateSelectHover(Point pos, object? originalSource)
        {
            _splitMarks.Clear();
            if (FindGateControl(originalSource) != null)
            {
                _snapIndicator.Visibility = Visibility.Collapsed;
                _netManager.ClearSegmentHighlight();
                _surface.Cursor = null;
                return;
            }

            if (GetResizeCursor(_frameHandles.Find(pos)) is { } resizeCursor)
            {
                _snapIndicator.Visibility = Visibility.Collapsed;
                _netManager.ClearSegmentHighlight();
                _surface.Cursor = resizeCursor;
                return;
            }

            var junctionHit = _netManager.FindNearestJunction(pos, AnchorHitRadius);
            if (junctionHit != null)
            {
                _netManager.ClearSegmentHighlight();
                ShowSnapIndicator(junctionHit.Value.Junction.Position, SchemeColors.ActionPreview);
                _surface.Cursor = Cursors.SizeAll;
                return;
            }

            _snapIndicator.Visibility = Visibility.Collapsed;

            var segHit = _netManager.FindNearestSegment(pos, WireHitRadius);
            if (segHit != null)
            {
                _netManager.SetSegmentHighlight(segHit.Value.Net, segHit.Value.Segment, SchemeColors.ActionPreview);
                _splitMarks.Show([segHit.Value.Segment], HitScale);
                _surface.Cursor = segHit.Value.IsHorizontal ? Cursors.SizeNS : Cursors.SizeWE;
                return;
            }

            _netManager.ClearSegmentHighlight();
            _surface.Cursor = GetAnnotationCursor(pos);
        }

        private static LogicGateBaseControl? FindGateControl(object? source)
        {
            var current = source as DependencyObject;
            while (current != null)
            {
                if (current is LogicGateBaseControl gate)
                    return gate;

                current = VisualTreeHelper.GetParent(current);
            }

            return null;
        }

        internal void UpdateConnectHoverAndDrag(Point pos)
        {
            var target = FindConnectTarget(pos);

            if (_isDraggingWire)
            {
                if (target != null)
                {
                    _temporaryLine.Points = new PointCollection(BuildPendingRoute(pos, target));

                    bool valid = _netManager.CanConnect(_dragStartTarget, target, out bool hasFeedback, out string msg);
                    var previewColor = !valid
                        ? SchemeColors.ActionRefused
                        : (hasFeedback ? SchemeColors.WireFeedback : SchemeColors.ActionPreview);

                    _temporaryLine.SetResourceReference(Shape.StrokeProperty, previewColor);
                    ShowSnapIndicator(target.SnapPoint, previewColor);
                    HighlightTargetSegment(target, previewColor);
                    StatusChanged?.Invoke(msg, !valid ? StatusSeverity.Error : (hasFeedback ? StatusSeverity.Warning : StatusSeverity.Info));
                }
                else
                {
                    _temporaryLine.Points = new PointCollection(BuildPendingRoute(pos, null));
                    _temporaryLine.SetResourceReference(Shape.StrokeProperty, SchemeColors.ActionPreview);
                    _snapIndicator.Visibility = Visibility.Collapsed;
                    _netManager.ClearSegmentHighlight();
                }
            }
            else
            {
                if (target != null)
                {
                    ShowSnapIndicator(target.SnapPoint, SchemeColors.ActionPreview);
                    HighlightTargetSegment(target, SchemeColors.ActionPreview);
                }
                else
                {
                    _snapIndicator.Visibility = Visibility.Collapsed;
                    _netManager.ClearSegmentHighlight();
                }
            }
        }

        /// <summary>
        /// Vorschau-/Endroute. Automatisch geroutet beim Ziehen sowie im Klick-Modus ohne eigene Ecken von Pin zu Pin;
        /// sonst im Klick-Modus die gesetzten Ecken plus ein rechtwinkliges Teilstück zur Mausposition bzw. zum Ziel.
        /// </summary>
        private List<Point> BuildPendingRoute(Point pos, PreConnectedEndpoint? target)
        {
            if (target == null && _wirePoints.Count > 0)
                pos = SnapToGridOrGuides(pos, [_wirePoints[^1]]);

            if (!_isClickRouting || _dragStartTarget == null || _wirePoints.Count == 0)
                return _netManager.PreviewRoute(_dragStartTarget!, pos, target, GateViewModels);

            bool hasOwnCorners = _wirePoints.Count > 1;
            if (!hasOwnCorners && target?.Kind == EndpointKind.Pin && _dragStartTarget.Kind == EndpointKind.Pin)
                return _netManager.PreviewRoute(_dragStartTarget, pos, target, GateViewModels);

            LegOrientation? preferredFirst;
            if (!hasOwnCorners)
            {
                // Pins werden waagerecht verlassen; an Leitungen/Knoten entscheidet der Router
                preferredFirst = _dragStartTarget.Kind == EndpointKind.Pin ? LegOrientation.Horizontal : null;
            }
            else
            {
                // Nach einer Ecke rechtwinklig weiterzeichnen
                var lastLeg = OrthogonalRouter.GetEndOrientation(_wirePoints, fromEnd: true);
                preferredFirst = lastLeg switch
                {
                    LegOrientation.Horizontal => LegOrientation.Vertical,
                    LegOrientation.Vertical => LegOrientation.Horizontal,
                    _ => null
                };
            }

            var elbow = _netManager.PreviewElbow(_wirePoints[^1], preferredFirst, pos, target);
            var route = new List<Point>(_wirePoints);
            route.AddRange(elbow.Skip(1));

            // Ohne Ziel setzt ein Klick genau die angezeigte Ecke, dort weicht die Leitung daher nicht aus
            if (!hasOwnCorners && target != null && _netManager.IsNearForeignPin(route, _dragStartTarget, target, GateViewModels))
                return _netManager.PreviewRoute(_dragStartTarget, pos, target, GateViewModels);

            return route;
        }

        /// <summary>
        /// Klick beim Zeichnen: gültiges Ziel verbindet sofort, freie Fläche setzt eine Ecke. Kommt auch beim
        /// zweiten Klick auf dieselbe Stelle keine Verbindung zustande, wird der Vorgang abgebrochen.
        /// </summary>
        internal void HandleRoutingClick(Point pos, int clickCount)
        {
            var target = FindConnectTarget(pos);
            string? rejectReason = null;

            if (target != null && TryFinishClickRouting(pos, target, out rejectReason))
                return;

            bool isRepeatedClick = clickCount >= 2
                || (_lastWireClickPos is Point last && IsSameClickPosition(pos, last));
            if (isRepeatedClick)
            {
                ClearTransientVisuals();
                StatusChanged?.Invoke(
                    rejectReason != null ? $"Leitung verworfen: {rejectReason}" : "Leitung verworfen (kein gültiges Ziel gefunden).",
                    StatusSeverity.Info);
                return;
            }

            _lastWireClickPos = pos;

            // Auf einem ungültigen Ziel keine Ecke setzen, sie sähe wie eine Verbindung aus
            if (rejectReason != null)
                StatusChanged?.Invoke($"{rejectReason} Erneuter Klick bricht ab.", StatusSeverity.Error);
            else
                AddClickCorner(pos);
        }

        private void AddClickCorner(Point pos)
        {
            var route = BuildPendingRoute(pos, null);

            // Klick rastet auf dem letzten Punkt ein -> keine neue Ecke
            if ((route[^1] - _wirePoints[^1]).Length <= OrthogonalRouter.Epsilon)
                return;

            _wireCornerHistory.Push(_wirePoints.Count);
            _wirePoints.Clear();
            _wirePoints.AddRange(route);
            OrthogonalRouter.Simplify(_wirePoints);

            _temporaryLine.Points = new PointCollection(_wirePoints);
        }

        /// <summary>
        /// Entfernt die zuletzt per Klick gesetzte Ecke (Rücktaste).
        /// </summary>
        public bool RemoveLastCorner()
        {
            if (!_isClickRouting || _wireCornerHistory.Count == 0)
                return false;

            _lastWireClickPos = null;
            int count = Math.Max(1, _wireCornerHistory.Pop());
            if (count < _wirePoints.Count)
                _wirePoints.RemoveRange(count, _wirePoints.Count - count);

            _temporaryLine.Points = new PointCollection(_wirePoints);
            StatusChanged?.Invoke("Letzte Ecke entfernt.", StatusSeverity.Info);
            return true;
        }

        private bool TryFinishClickRouting(Point pos, PreConnectedEndpoint endTarget, out string? rejectReason)
        {
            var route = BuildPendingRoute(pos, endTarget);
            route[^1] = endTarget.SnapPoint;

            if (!_netManager.TryConnect(_dragStartTarget!, endTarget, route, out string msg, out StatusSeverity severity))
            {
                rejectReason = msg;
                return false;
            }

            rejectReason = null;
            ClearTransientVisuals();
            GraphChanged?.Invoke();
            ChangeCompleted?.Invoke(cConnected);
            StatusChanged?.Invoke(msg, severity);
            return true;
        }

        private void ShowSnapIndicator(Point center, ResourceKey color)
        {
            _snapIndicator.SetResourceReference(Shape.StrokeProperty, color);
            _snapIndicator.Width = cSnapIndicatorSize * HitScale;
            _snapIndicator.Height = cSnapIndicatorSize * HitScale;
            _snapIndicator.StrokeThickness = 2 * HitScale;
            Canvas.SetLeft(_snapIndicator, center.X - _snapIndicator.Width / 2.0);
            Canvas.SetTop(_snapIndicator, center.Y - _snapIndicator.Height / 2.0);
            _snapIndicator.Visibility = Visibility.Visible;
        }

        private void HighlightTargetSegment(PreConnectedEndpoint target, ResourceKey color)
        {
            if (target.Kind == EndpointKind.Segment && target.Net != null && target.Segment != null)
                _netManager.SetSegmentHighlight(target.Net, target.Segment, color);
            else
                _netManager.ClearSegmentHighlight();
        }

        private void GateSettingsHandler(LogicGateBaseControl sender, LogicGateBaseViewModel viewModel)
        {
            var settings = viewModel.CreateSettingsViewModel();
            if (settings != null && ShowSettingsDialog(settings, Window.GetWindow(_canvas)))
                ApplyGateSettings(viewModel, settings);
        }

        /// <summary>Übernimmt geprüfte Einstellungen; ein umbenanntes Signal oder ein Porttausch ändert dabei auch andere Seiten.</summary>
        internal void ApplyGateSettings(LogicGateBaseViewModel viewModel, GateSettingsViewModelBase settings)
        {
            int feedbackNets = FeedbackNetCount;
            settings.Apply();
            viewModel.NotifySettingsApplied();
            GraphChanged?.Invoke();
            ChangeCompleted?.Invoke("Gattereinstellungen geändert");

            // Ein Signalname kann eine Schleife schließen, ohne dass eine Leitung gezeichnet wird
            if (FeedbackNetCount > feedbackNets)
                StatusChanged?.Invoke(
                    "Übernommen (Warnung: Rückkopplung ohne Speicherglied über dieses Signal – kann die Logik des Controllers blockieren).",
                    StatusSeverity.Warning);
            else
                StatusChanged?.Invoke("Gattereinstellungen übernommen.", StatusSeverity.Info);
        }

        private void SignalJumpHandler(SignalLocation location) => JumpRequested?.Invoke(location);

        private void GateMovedHandler()
        {
            if (EndElementMove() is string description)
                ChangeCompleted?.Invoke(description);
        }

        private void GateDeletionHandler(LogicGateBaseControl sender, LogicGateBaseViewModel viewModel) => DeleteElements([sender]);

        /// <summary>
        /// Löscht Gatter samt ihren Leitungen, Texte und Rahmen als eine gemeinsame Änderung. Der Inhalt eines Rahmens bleibt.
        /// </summary>
        /// <param name="action">Bezeichnung für Verlauf und Statuszeile.</param>
        private void DeleteElements(IReadOnlyList<IPageElement> elements, string action = "gelöscht")
        {
            Selection.Clear();

            foreach (var annotation in elements.OfType<AnnotationControl>())
                _canvas.Children.Remove(annotation);
            _frames.RemoveAll(f => elements.Contains(f));
            _texts.RemoveAll(t => elements.Contains(t));

            var controls = elements.OfType<LogicGateBaseControl>().ToList();

            var viewModels = controls.Select(c => c.ViewModel).ToHashSet();

            // Ziele, die mitgelöscht werden, verlieren nichts
            var orphanedTargets = viewModels.OfType<SignalFlagViewModel>()
                .Where(f => f.IsSource)
                .SelectMany(f => f.Counterparts)
                .Where(l => !viewModels.Contains(l.Flag))
                .ToList();

            foreach (var control in controls)
            {
                control.DeletionRequested -= GateDeletionHandler;
                control.SettingsRequested -= GateSettingsHandler;
                control.MoveCompleted -= GateMovedHandler;
                control.Pressed -= GatePressedHandler;
                control.Clicked -= GateClickedHandler;
                control.Dragged -= GateDraggedHandler;
                if (control is SignalFlagControl flagControl)
                    flagControl.JumpRequested -= SignalJumpHandler;

                _canvas.Children.Remove(control);
            }

            _gates.RemoveAll(g => viewModels.Contains(g.ViewModel));
            _netManager.RemoveGates(viewModels);
            foreach (var viewModel in viewModels)
            {
                GateViewModelDeleted?.Invoke(viewModel, viewModel.Model);
                viewModel.Dispose();
            }

            GraphChanged?.Invoke();
            ChangeCompleted?.Invoke(GetActionText(elements, action));

            string message = $"{(elements.Count > 1 ? PageElementText.GetCount(elements) : PageElementText.GetName(elements[0]))} {action}.";
            if (orphanedTargets.Count > 0)
            {
                var signals = orphanedTargets.Select(l => $"\"{l.Flag.SignalName}\"").Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
                string pages = string.Join(", ", orphanedTargets.Select(l => l.PageLabel).Distinct());
                message += signals.Count > 1
                    ? $" Die Signale {string.Join(", ", signals)} haben keine Quelle mehr, betroffen: Zeichnung {pages}."
                    : $" Das Signal {signals[0]} hat keine Quelle mehr, betroffen: Zeichnung {pages}.";
            }

            StatusChanged?.Invoke(message, orphanedTargets.Count > 0 ? StatusSeverity.Warning : StatusSeverity.Info);
        }
    }
}
