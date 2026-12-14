using SmaHo_C_IDE.EventHandler;
using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models.Routing;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.ViewModels.Routing;
using SmaHo_C_IDE.Views.Controls;
using SmaHo_C_IDE.Views.Controls.Routing;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SmaHo_C_IDE.Application
{
    /// <summary>
    /// Controller einer einzelnen Zeichenfläche (<see cref="Canvas"/>).
    /// Verwaltet platzierte Gatter, Benutzerinteraktionen und delegiert Netz-/Graph-Operationen an <see cref="NetGraphManager"/>.
    /// </summary>
    public class EditorPage
    {
        private const double cAnchorHitRadius = 10.0;
        private const double cWireHitRadius = 8.0;

        public int Id { get; }
        public string Title { get; set; }
        public string Description { get; set; }
        public EditState EditState { get; }

        public Func<LogicGateBaseControl?>? GateRequested;
        public event GateViewModelDeletedEventHandler? GateViewModelDeleted;
        public event Action? GraphChanged;
        public event Action<string, StatusSeverity>? StatusChanged;

        private readonly ObservableCollection<LogicGateBaseViewModel> _gateViewModels = [];
        private readonly NetGraphManager _netManager;
        private readonly Canvas _canvas;

        private bool _isDraggingWire;
        private PreConnectedEndpoint? _dragStartTarget;
        private JunctionNetNode? _draggingJunction;

        private NetSegment? _draggingSegment;
        private MultiPolylineConnector? _draggingSegmentNet;
        private int _draggingSubIndex;
        private bool _draggingSubIsHorizontal;

        private readonly Line _temporaryLine;
        private readonly Ellipse _snapIndicator;

        public IReadOnlyList<GateConnectionModel> LogicalConnections => _netManager.LogicalConnections;
        public int GateCount => _gateViewModels.Count;
        public int NetCount => _netManager.Nets.Count;
        public int UndrivenNetCount => _netManager.Nets.Count(n => !n.IsDriven);
        public int FeedbackNetCount => _netManager.FeedbackCycleNetCount;

        public EditorPage(int id, Canvas canvas)
        {
            _canvas = canvas;
            Id = id;
            EditState = new EditState();
            _netManager = new NetGraphManager(_canvas);

            _canvas.MouseLeftButtonDown += CanvasOnMouseDown;
            _canvas.MouseMove += CanvasOnMouseMove;
            _canvas.MouseLeftButtonUp += CanvasOnMouseUp;
            _canvas.MouseRightButtonDown += CanvasOnMouseRightButtonDown;
            _canvas.MouseLeave += CanvasOnMouseLeave;

            Title = string.Empty;
            Description = string.Empty;

            _gateViewModels.CollectionChanged += GateViewModels_CollectionChanged;

            _temporaryLine = new Line
            {
                StrokeThickness = 2,
                Stroke = Brushes.DodgerBlue,
                StrokeDashArray = [4, 2],
                IsHitTestVisible = false
            };
            Panel.SetZIndex(_temporaryLine, 9);

            _snapIndicator = new Ellipse
            {
                Width = 12,
                Height = 12,
                StrokeThickness = 2,
                Stroke = Brushes.DodgerBlue,
                Fill = Brushes.Transparent,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            Panel.SetZIndex(_snapIndicator, 10);
            _canvas.Children.Add(_snapIndicator);
        }

        public void ClearTransientVisuals()
        {
            if (_isDraggingWire)
            {
                _canvas.Children.Remove(_temporaryLine);
                _isDraggingWire = false;
                _dragStartTarget = null;
            }

            if (_draggingJunction != null)
            {
                _draggingJunction = null;
                if (_canvas.IsMouseCaptured)
                    _canvas.ReleaseMouseCapture();
            }

            if (_draggingSegment != null)
            {
                _draggingSegment.EndSubSegmentDrag();
                _draggingSegment = null;
                _draggingSegmentNet = null;
                if (_canvas.IsMouseCaptured)
                    _canvas.ReleaseMouseCapture();
            }

            _canvas.Cursor = null;
            _snapIndicator.Visibility = Visibility.Collapsed;
            _netManager.ClearSegmentHighlight();
        }

        public bool CancelActiveOperation()
        {
            bool hadOperation = _isDraggingWire || _draggingJunction != null || _draggingSegment != null;
            ClearTransientVisuals();
            if (hadOperation)
                StatusChanged?.Invoke("Aktion abgebrochen.", StatusSeverity.Info);

            return hadOperation;
        }

        private void GateViewModels_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action != NotifyCollectionChangedAction.Remove || e.OldItems == null)
                return;

            foreach (var item in e.OldItems)
            {
                if (item is LogicGateBaseViewModel lgbvm)
                {
                    _netManager.RemoveGate(lgbvm);
                    GateViewModelDeleted?.Invoke(lgbvm, lgbvm.Model);
                    lgbvm.Dispose();
                }
            }

            GraphChanged?.Invoke();
        }

        private void CanvasOnMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (!EditState.IsActivated)
                return;

            var pos = e.GetPosition(_canvas);

            switch (EditState.EditMode)
            {
                case EditMode.AddGate:
                    HandlePlaceGate(pos);
                    break;

                case EditMode.Connect:
                    HandleStartWireDrag(pos);
                    break;

                case EditMode.Remove:
                    HandleRemoveAtPoint(pos);
                    break;

                case EditMode.Select:
                    HandleSelectMouseDown(pos);
                    break;
            }
        }

        private void CanvasOnMouseMove(object sender, MouseEventArgs e)
        {
            if (!EditState.IsActivated)
                return;

            var pos = e.GetPosition(_canvas);

            if (EditState.EditMode == EditMode.Select)
            {
                if (_draggingJunction != null)
                {
                    _draggingJunction.SetPosition(pos);
                    ShowSnapIndicator(_draggingJunction.Position, Brushes.DodgerBlue);
                    return;
                }

                if (_draggingSegment != null)
                {
                    _draggingSegment.MoveSubSegment(_draggingSubIndex, _draggingSubIsHorizontal, pos);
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

            if (EditState.EditMode == EditMode.Remove)
            {
                var hit = _netManager.FindNearestSegment(pos, cWireHitRadius);
                _netManager.SetSegmentHighlight(hit?.Net, hit?.Segment, hit != null ? Brushes.Crimson : null);
            }
        }

        private void CanvasOnMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!EditState.IsActivated)
                return;

            if (_draggingJunction != null)
            {
                _draggingJunction = null;
                _snapIndicator.Visibility = Visibility.Collapsed;
                _canvas.Cursor = null;
                if (_canvas.IsMouseCaptured)
                    _canvas.ReleaseMouseCapture();
                StatusChanged?.Invoke("Verzweigungspunkt verschoben.", StatusSeverity.Info);
                return;
            }

            if (_draggingSegment != null)
            {
                _draggingSegment.EndSubSegmentDrag();
                _draggingSegment = null;
                _draggingSegmentNet = null;
                _netManager.ClearSegmentHighlight();
                _canvas.Cursor = null;
                if (_canvas.IsMouseCaptured)
                    _canvas.ReleaseMouseCapture();
                StatusChanged?.Invoke("Leitungsführung angepasst.", StatusSeverity.Info);
                return;
            }

            if (!_isDraggingWire)
                return;

            var endPos = e.GetPosition(_canvas);
            var endTarget = _netManager.FindConnectTarget(endPos, _gateViewModels, cAnchorHitRadius, cWireHitRadius);
            var startTarget = _dragStartTarget;

            _canvas.Children.Remove(_temporaryLine);
            _isDraggingWire = false;
            _dragStartTarget = null;
            _snapIndicator.Visibility = Visibility.Collapsed;
            _netManager.ClearSegmentHighlight();

            if (_canvas.IsMouseCaptured)
                _canvas.ReleaseMouseCapture();

            if (startTarget == null || endTarget == null)
            {
                StatusChanged?.Invoke("Verbindung verworfen (kein gültiges Ziel gefunden).", StatusSeverity.Info);
                return;
            }

            if (_netManager.TryConnect(startTarget, endTarget, out string msg, out StatusSeverity severity))
            {
                GraphChanged?.Invoke();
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
        }

        private void CanvasOnMouseLeave(object sender, MouseEventArgs e)
        {
            if (!_isDraggingWire && _draggingJunction == null && _draggingSegment == null)
            {
                _snapIndicator.Visibility = Visibility.Collapsed;
                _netManager.ClearSegmentHighlight();
                _canvas.Cursor = null;
            }
        }

        private void HandlePlaceGate(Point pos)
        {
            var control = GateRequested?.Invoke();
            if (control == null)
                return;

            control.EditState = EditState;
            control.DeletionRequested += GateDeletionHandler;

            _gateViewModels.Add(control.ViewModel);
            _canvas.Children.Add(control);

            control.SetPosition(pos.X - (control.Width / 2), pos.Y - (control.Height / 2));
            GraphChanged?.Invoke();
            StatusChanged?.Invoke("Gatter platziert.", StatusSeverity.Info);
        }

        private void HandleStartWireDrag(Point pos)
        {
            var startTarget = _netManager.FindConnectTarget(pos, _gateViewModels, cAnchorHitRadius, cWireHitRadius);
            if (startTarget == null)
            {
                StatusChanged?.Invoke("Zum Verbinden auf einen Pin, Knotenpunkt oder eine Leitung klicken und ziehen.", StatusSeverity.Info);
                return;
            }

            _dragStartTarget = startTarget;
            _isDraggingWire = true;

            _temporaryLine.X1 = startTarget.SnapPoint.X;
            _temporaryLine.Y1 = startTarget.SnapPoint.Y;
            _temporaryLine.X2 = startTarget.SnapPoint.X;
            _temporaryLine.Y2 = startTarget.SnapPoint.Y;
            _temporaryLine.Stroke = Brushes.DodgerBlue;

            if (!_canvas.Children.Contains(_temporaryLine))
                _canvas.Children.Add(_temporaryLine);

            _canvas.CaptureMouse();
        }

        private void HandleRemoveAtPoint(Point pos)
        {
            var hit = _netManager.FindNearestSegment(pos, cWireHitRadius);
            if (hit == null)
                return;

            _netManager.RemoveSegment(hit.Value.Net, hit.Value.Segment);
            GraphChanged?.Invoke();
            StatusChanged?.Invoke("Leitung getrennt.", StatusSeverity.Info);
        }

        private void HandleSelectMouseDown(Point pos)
        {
            var junctionHit = _netManager.FindNearestJunction(pos, cAnchorHitRadius);
            if (junctionHit != null)
            {
                _draggingJunction = junctionHit.Value.Junction;
                _netManager.ClearSegmentHighlight();
                ShowSnapIndicator(_draggingJunction.Position, Brushes.DodgerBlue);
                _canvas.Cursor = Cursors.SizeAll;
                _canvas.CaptureMouse();
                return;
            }

            var segHit = _netManager.FindNearestSegment(pos, cWireHitRadius);
            if (segHit != null)
            {
                _draggingSegment = segHit.Value.Segment;
                _draggingSegmentNet = segHit.Value.Net;
                (_draggingSubIndex, _draggingSubIsHorizontal) = _draggingSegment.BeginSubSegmentDrag(segHit.Value.SubSegmentIndex);
                _netManager.SetSegmentHighlight(_draggingSegmentNet, _draggingSegment, Brushes.DodgerBlue);
                _canvas.Cursor = _draggingSubIsHorizontal ? Cursors.SizeNS : Cursors.SizeWE;
                _canvas.CaptureMouse();
            }
        }

        private void UpdateSelectHover(Point pos, object? originalSource)
        {
            if (IsInsideGateControl(originalSource))
            {
                _snapIndicator.Visibility = Visibility.Collapsed;
                _netManager.ClearSegmentHighlight();
                _canvas.Cursor = null;
                return;
            }

            var junctionHit = _netManager.FindNearestJunction(pos, cAnchorHitRadius);
            if (junctionHit != null)
            {
                _netManager.ClearSegmentHighlight();
                ShowSnapIndicator(junctionHit.Value.Junction.Position, Brushes.DodgerBlue);
                _canvas.Cursor = Cursors.SizeAll;
                return;
            }

            _snapIndicator.Visibility = Visibility.Collapsed;

            var segHit = _netManager.FindNearestSegment(pos, cWireHitRadius);
            if (segHit != null)
            {
                _netManager.SetSegmentHighlight(segHit.Value.Net, segHit.Value.Segment, Brushes.DodgerBlue);
                _canvas.Cursor = segHit.Value.IsHorizontal ? Cursors.SizeNS : Cursors.SizeWE;
                return;
            }

            _netManager.ClearSegmentHighlight();
            _canvas.Cursor = null;
        }

        private static bool IsInsideGateControl(object? source)
        {
            var current = source as DependencyObject;
            while (current != null)
            {
                if (current is LogicGateBaseControl)
                    return true;

                current = VisualTreeHelper.GetParent(current);
            }

            return false;
        }

        private void UpdateConnectHoverAndDrag(Point pos)
        {
            var target = _netManager.FindConnectTarget(pos, _gateViewModels, cAnchorHitRadius, cWireHitRadius);

            if (_isDraggingWire)
            {
                if (target != null)
                {
                    _temporaryLine.X2 = target.SnapPoint.X;
                    _temporaryLine.Y2 = target.SnapPoint.Y;

                    bool valid = _netManager.CanConnect(_dragStartTarget, target, out bool hasFeedback, out string msg);
                    Brush previewBrush = !valid
                        ? Brushes.Crimson
                        : (hasFeedback ? Brushes.DarkGoldenrod : Brushes.DodgerBlue);

                    _temporaryLine.Stroke = previewBrush;
                    ShowSnapIndicator(target.SnapPoint, previewBrush);
                    HighlightTargetSegment(target, previewBrush);
                    StatusChanged?.Invoke(msg, !valid ? StatusSeverity.Error : (hasFeedback ? StatusSeverity.Warning : StatusSeverity.Info));
                }
                else
                {
                    _temporaryLine.X2 = pos.X;
                    _temporaryLine.Y2 = pos.Y;
                    _temporaryLine.Stroke = Brushes.DodgerBlue;
                    _snapIndicator.Visibility = Visibility.Collapsed;
                    _netManager.ClearSegmentHighlight();
                }
            }
            else
            {
                if (target != null)
                {
                    ShowSnapIndicator(target.SnapPoint, Brushes.DodgerBlue);
                    HighlightTargetSegment(target, Brushes.DodgerBlue);
                }
                else
                {
                    _snapIndicator.Visibility = Visibility.Collapsed;
                    _netManager.ClearSegmentHighlight();
                }
            }
        }

        private void ShowSnapIndicator(Point center, Brush stroke)
        {
            _snapIndicator.Stroke = stroke;
            Canvas.SetLeft(_snapIndicator, center.X - _snapIndicator.Width / 2.0);
            Canvas.SetTop(_snapIndicator, center.Y - _snapIndicator.Height / 2.0);
            _snapIndicator.Visibility = Visibility.Visible;
        }

        private void HighlightTargetSegment(PreConnectedEndpoint target, Brush brush)
        {
            if (target.Kind == EndpointKind.Segment && target.Net != null && target.Segment != null)
                _netManager.SetSegmentHighlight(target.Net, target.Segment, brush);
            else
                _netManager.ClearSegmentHighlight();
        }

        private void GateDeletionHandler(LogicGateBaseControl sender, LogicGateBaseViewModel viewModel)
        {
            _canvas.Children.Remove(sender);
            _gateViewModels.Remove(viewModel);
            StatusChanged?.Invoke("Gatter gelöscht.", StatusSeverity.Info);
        }
    }
}
