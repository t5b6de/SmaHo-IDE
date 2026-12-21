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
        /// Wird bei Doppelklick im Auswahlmodus ausgelöst, sofern das Gatter Einstellungen besitzt.
        /// Das Öffnen des Dialogs übernimmt der Besitzer (<c>EditorPage</c>).
        /// </summary>
        public event GateSettingsRequestedEventHandler? SettingsRequested;

        public LogicGateBaseControl(LogicGateBaseViewModel model, int inCount, int outCount)
        {

            // TODO Maushändigkeit anpassen!
            this.MouseLeftButtonDown += OnMouseDown;
            this.MouseMove += OnMouseMove;
            this.MouseLeftButtonUp += OnMouseUp;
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
                if (e.ClickCount >= 2 && ViewModel.HasSettings)
                {
                    EndDrag();
                    SettingsRequested?.Invoke(this, ViewModel);
                    e.Handled = true;
                    return;
                }

                IsDragging = true;
                _HasMoved = false;
                _DragOffset = e.GetPosition(this);
                _DragStartScreenPos = e.GetPosition(null);

                this.CaptureMouse();
                e.Handled = true;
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

                if (!_HasMoved && (e.GetPosition(null) - _DragStartScreenPos).Length < cDragThreshold)
                    return;

                _HasMoved = true;

                var position = e.GetPosition(parent);

                Point target = EditState.Grid.Snap(position - (Vector)_DragOffset);
                if (target != ViewModel.CurrentPosition)
                    SetPosition(target.X, target.Y);
            }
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
                EndDrag();
            }
        }

        private void EndDrag()
        {
            if (IsDragging)
            {
                IsDragging = false;
                this.ReleaseMouseCapture();
            }
        }


    }
}
