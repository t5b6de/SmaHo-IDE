using SmaHo_C_IDE.EventHandler;
using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.ViewModels;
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
    public class LogicGateBaseControl : UserControl
    {
        public bool IsDragging { get; private set; }

        // Weg in Bildschirmpixeln, ab dem aus einem Klick ein Verschieben wird. Verhindert, dass ein Gatter
        // neben dem Raster schon beim Anklicken einrastet.
        private const double cDragThreshold = 4.0;

        private Point _DragOffset;
        private Point _DragStartScreenPos;
        private bool _HasMoved;

        public EditState? EditState { get; set; }

        public LogicGateBaseViewModel ViewModel { get; }

        public event GateDeletionRequestedEventHandler? DeletionRequested;

        /// <summary>
        /// Wird bei Doppelklick im Auswahl- oder Platzieren-Modus ausgelöst, sofern das Gatter Einstellungen besitzt.
        /// Im Verdrahten-Modus erkennt <c>EditorPage</c> den Doppelklick, weil dort Pins und Leitungen Vorrang haben.
        /// Das Öffnen des Dialogs übernimmt der Besitzer (<c>EditorPage</c>).
        /// </summary>
        public event GateSettingsRequestedEventHandler? SettingsRequested;

        /// <summary>Wird nach dem Verschieben mit der Maus ausgelöst, nicht bei einem bloßen Klick.</summary>
        public event Action? MoveCompleted;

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

        }

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (EditState == null || !EditState.IsActivated)
                return;

            if (EditState.EditMode == Services.EditMode.Select)
            {
                bool isDoubleClick = e.ClickCount >= 2 && ReferenceEquals(EditState.ClickedGate, this);
                EditState.ClickedGate = this;
                if (isDoubleClick && ViewModel.HasSettings)
                {
                    EndDrag();
                    SettingsRequested?.Invoke(this, ViewModel);
                    e.Handled = true;
                    return;
                }

                BeginDrag(e.GetPosition(this), e.GetPosition(null));
                this.CaptureMouse();
                e.Handled = true;
            }

            if (EditState.EditMode == Services.EditMode.AddGate)
            {
                // Klick hier behandeln, damit die Zeichenfläche kein weiteres Gatter auf dieses setzt.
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
        }

        internal void DragTo(Point canvasPos, Point screenPos)
        {
            if (!_HasMoved && (screenPos - _DragStartScreenPos).Length < cDragThreshold)
                return;

            _HasMoved = true;

            Point target = EditState!.Grid.Snap(canvasPos - (Vector)_DragOffset);
            if (target != ViewModel.CurrentPosition)
                SetPosition(target.X, target.Y);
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
                CompleteDrag();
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


    }
}
