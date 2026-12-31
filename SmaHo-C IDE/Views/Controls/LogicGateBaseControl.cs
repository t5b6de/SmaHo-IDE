using SmaHo_C_IDE.EventHandler;
using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.Views.Coloring;
using System;
using System.Collections.Generic;
using System.Diagnostics.Tracing;
using System.Linq;
using System.Reflection.Metadata.Ecma335;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SmaHo_C_IDE.Views.Controls
{
    public class LogicGateBaseControl : UserControl, IPageElement
    {
        public bool IsDragging { get; private set; }

        // Weg in Bildschirmpixeln, ab dem aus einem Klick ein Verschieben wird. Verhindert, dass ein Gatter
        // neben dem Raster schon beim Anklicken einrastet.
        private const double cDragThreshold = 4.0;

        private Point _DragOffset;
        private Point _DragStartScreenPos;
        private Point _DragStartPosition;
        private Vector _DragDistance;
        private bool _HasMoved;

        public EditState? EditState { get; set; }

        public LogicGateBaseViewModel ViewModel { get; }

        public event GateDeletionRequestedEventHandler? DeletionRequested;

        /// <summary>
        /// Wird bei Doppelklick beim Auswählen, Platzieren und Teilen ausgelöst, sofern das Gatter Einstellungen besitzt.
        /// Im Verdrahten-Modus erkennt <c>EditorPage</c> den Doppelklick, weil dort Pins und Leitungen Vorrang haben.
        /// Das Öffnen des Dialogs übernimmt der Besitzer (<c>EditorPage</c>).
        /// </summary>
        public event GateSettingsRequestedEventHandler? SettingsRequested;

        /// <summary>Im Auswahl-Modus angeklickt, noch vor einem möglichen Ziehen. True = Auswahl erweitern (Umschalt/Strg).</summary>
        internal event Action<LogicGateBaseControl, bool>? Pressed;

        /// <summary>Nach <see cref="Pressed"/> ohne Ziehen losgelassen.</summary>
        internal event Action<LogicGateBaseControl>? Clicked;

        /// <summary>
        /// Das Gatter soll gegenüber dem Beginn des Ziehens um diesen Weg versetzt werden, bereits eingerastet.
        /// Das Verschieben übernimmt der Besitzer, weil weitere Gatter und Leitungen mitwandern können.
        /// </summary>
        internal event Action<LogicGateBaseControl, Vector>? Dragged;

        /// <summary>Wird nach dem Verschieben mit der Maus ausgelöst, nicht bei einem bloßen Klick.</summary>
        public event Action? MoveCompleted;

        private bool _isSelected;

        /// <summary>Hebt das Gatter als ausgewählt hervor; gesetzt von <see cref="Application.PageSelection"/>.</summary>
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value)
                    return;

                _isSelected = value;
                InvalidateVisual();
            }
        }

        public Point Position => ViewModel.CurrentPosition;

        public Rect Bounds => new(Position, new Size(Width, Height));

        public LogicGateBaseControl(LogicGateBaseViewModel model, int inCount, int outCount)
        {

            // TODO Maushändigkeit anpassen!
            this.MouseLeftButtonDown += OnMouseDown;
            this.MouseMove += OnMouseMove;
            this.MouseLeftButtonUp += OnMouseUp;
            this.LostMouseCapture += (_, e) =>
            {
                // Maus entzogen (z. B. Fensterwechsel): Gatter bleibt an der erreichten Stelle
                if (e.OriginalSource == this)
                    CompleteDrag();
            };
            ViewModel = model;
            this.DataContext = model;
            model.InitializePoints(inCount, outCount);
            SetBinding(ToolTipProperty, nameof(LogicGateBaseViewModel.ToolTipText));

            // Vererbt sich auf alle Texte des Gatters ohne eigene Farbe
            SetResourceReference(ForegroundProperty, SchemeColors.GateLabel);
            this.RedrawOnSchemeChange();
        }

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (EditState == null || !EditState.IsActivated)
                return;

            if (EditState.EditMode == Services.EditMode.Select)
            {
                // Zweimaliges Umschalten der Auswahl ist kein Doppelklick
                bool extend = EditState.IsExtendingSelection;
                bool isDoubleClick = !extend && e.ClickCount >= 2 && ReferenceEquals(EditState.ClickedGate, this);
                EditState.ClickedGate = extend ? null : this;
                if (isDoubleClick && ViewModel.HasSettings)
                {
                    EndDrag();
                    SettingsRequested?.Invoke(this, ViewModel);
                    e.Handled = true;
                    return;
                }

                Pressed?.Invoke(this, extend);
                BeginDrag(e.GetPosition(this), e.GetPosition(null));
                this.CaptureMouse();
                e.Handled = true;
            }

            if (EditState.EditMode is Services.EditMode.AddGate or Services.EditMode.AddText or Services.EditMode.AddFrame or Services.EditMode.SplitWire)
            {
                // Klick hier behandeln, damit die Zeichenfläche kein weiteres Gatter auf dieses setzt und keine Leitung daneben teilt.
                // Nur der erste Klick einer Folge merkt das Gatter: Nach dem Platzieren per Doppelklick trifft
                // der zweite Klick das neue Gatter und darf dessen Dialog nicht öffnen.
                e.Handled = true;
                if (e.ClickCount == 1)
                    EditState.ClickedGate = this;
                else if (ReferenceEquals(EditState.ClickedGate, this) && ViewModel.HasSettings)
                    SettingsRequested?.Invoke(this, ViewModel);
                return;
            }

            if (EditState.EditMode == Services.EditMode.Remove)
            {
                DeletionRequested?.Invoke(this, ViewModel);
                e.Handled = true;
            }
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (EditState == null || !EditState.IsActivated)
                return;

            if (EditState.EditMode != Services.EditMode.Select)
                return;

            if (IsDragging)
            {
                var parent = VisualTreeHelper.GetParent(this) as Canvas;

                if (parent == null) return;

                DragTo(e.GetPosition(parent), e.GetPosition(null));
            }
        }

        internal void BeginDrag(Point offset, Point screenPos)
        {
            IsDragging = true;
            _HasMoved = false;
            _DragOffset = offset;
            _DragStartScreenPos = screenPos;
            _DragStartPosition = ViewModel.CurrentPosition;
            _DragDistance = new Vector();
        }

        internal void DragTo(Point canvasPos, Point screenPos)
        {
            if (!_HasMoved && (screenPos - _DragStartScreenPos).Length < cDragThreshold)
                return;

            _HasMoved = true;

            Vector distance = EditState!.Grid.Snap(canvasPos - (Vector)_DragOffset) - _DragStartPosition;
            if (distance == _DragDistance)
                return;

            _DragDistance = distance;
            Dragged?.Invoke(this, distance);
        }

        public void SetPosition(double x, double y)
        {
            Canvas.SetLeft(this, x);
            Canvas.SetTop(this, y);

            ViewModel.CurrentPosition = new Point(x, y);
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (EditState == null || !EditState.IsActivated)
                return;

            if (EditState.EditMode == Services.EditMode.Select)
            {
                bool isClick = IsDragging && !_HasMoved;
                CompleteDrag();
                if (isClick)
                    Clicked?.Invoke(this);
            }
        }

        internal void CompleteDrag()
        {
            if (EndDrag())
                MoveCompleted?.Invoke();
        }

        /// <summary>
        /// Beendet das Ziehen, ohne <see cref="MoveCompleted"/> auszulösen. Gibt true zurück, wenn das Gatter bewegt wurde.
        /// </summary>
        internal bool EndDrag()
        {
            if (!IsDragging)
                return false;

            IsDragging = false;
            this.ReleaseMouseCapture();
            return _HasMoved;
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            if (IsSelected)
            {
                drawingContext.DrawRoundedRectangle(
                    this.GetBrush(SchemeColors.SelectionHalo), this.GetPen(SchemeColors.SelectionOutline, 1.5),
                    new Rect(2, 0, ActualWidth - 4, ActualHeight), 5, 5);
            }
        }

        /// <summary>Nur der sichtbare Inhalt ist anklickbar, nicht die Hervorhebung; sonst verdeckte sie Leitungen.</summary>
        protected override HitTestResult? HitTestCore(PointHitTestParameters hitTestParameters) => null;

    }
}
