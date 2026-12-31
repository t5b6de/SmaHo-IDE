using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels.Settings;
using SmaHo_C_IDE.Views.Controls;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;

namespace SmaHo_C_IDE.Application
{
    /// <summary>
    /// Texte und Rahmen: setzen, aufziehen, anfassen und ihre Größe ändern. Im Netzgraphen sind sie unbekannt.
    /// </summary>
    public partial class EditorPage
    {
        private const double cFrameHitTolerance = 5.0;
        private const double cFramePreviewOpacity = 0.6;

        private readonly List<FrameAnnotation> _frames = [];
        private readonly List<TextAnnotation> _texts = [];

        private readonly FrameHandles _frameHandles = new();
        private FrameResizeSession? _frameResize;

        /// <summary>Gedrückter oder gezogener Text bzw. Rahmen.</summary>
        private AnnotationControl? _pressedAnnotation;
        private Point _pressedAnnotationStart;

        // Rahmen, der gerade aufgezogen wird; die Vorschau gehört noch nicht zur Seite
        private Point? _frameStart;
        private Point _frameEnd;
        private FrameAnnotation? _framePreview;

        /// <summary>Element, das gerade die Eingaben eines Dialogs anzeigt.</summary>
        private AnnotationControl? _previewedAnnotation;

        /// <summary>Stelle, an der ein Text aus der Gatter-Leiste abgelegt wurde.</summary>
        private Point? _droppedTextPos;

        /// <summary>Alles, was sich auswählen lässt. Dieselbe Reihenfolge ergibt sich beim Neuaufbau aus dem Projektmodell.</summary>
        private IEnumerable<IPageElement> Elements => [.. _gates, .. _frames, .. _texts];

        /// <summary>Texte und Rahmen, das oberste Element zuerst.</summary>
        private IEnumerable<AnnotationControl> AnnotationsFromTop =>
            Enumerable.Reverse(_texts).Concat<AnnotationControl>(Enumerable.Reverse(_frames));

        /// <summary>True, wenn die Seite weder Gatter noch Texte oder Rahmen enthält.</summary>
        public bool IsEmpty => _gates.Count + _frames.Count + _texts.Count == 0;

        /// <summary>Umfang der Seite in Worten, etwa "3 Gatter, 1 Text und 2 Rahmen".</summary>
        public string ContentText => PageElementText.GetCountPerType(Elements);

        private bool IsAnnotationOperationRunning => _pressedAnnotation != null || _frameResize != null || _frameStart != null;

        private void AddAnnotation(AnnotationControl annotation)
        {
            if (annotation is FrameAnnotation frame)
                _frames.Add(frame);
            else
                _texts.Add((TextAnnotation)annotation);

            _canvas.Children.Add(annotation);
        }

        private AnnotationControl? FindAnnotation(Point pos) =>
            AnnotationsFromTop.FirstOrDefault(a => a.IsHit(pos, cFrameHitTolerance * HitScale));

        /// <summary>
        /// Klick mit einem Werkzeug, das Vorhandenes in Ruhe lässt: Der erste merkt sich Text oder Rahmen, der zweite
        /// öffnet den Dialog. False, wenn der Klick keinen trifft und dem Werkzeug gehört.
        /// </summary>
        private bool HandleToolClickOnAnnotation(Point pos, int clickCount)
        {
            if (clickCount >= 2)
            {
                if (TryOpenAnnotationSettings(pos))
                    return true;

                EditState.ClickedGate = null;
                return false;
            }

            var annotation = FindAnnotation(pos);
            EditState.ClickedGate = annotation;
            return annotation != null;
        }

        /// <summary>Doppelklick: öffnet den Dialog nur, wenn schon der erste Klick denselben Text oder Rahmen getroffen hat.</summary>
        private bool TryOpenAnnotationSettings(Point pos)
        {
            if (FindAnnotation(pos) is not { } annotation || !ReferenceEquals(EditState.ClickedGate, annotation))
                return false;

            var settings = annotation.CreateSettingsViewModel();
            if (ShowDialogWithPreview(annotation, settings))
                ApplyAnnotationSettings(annotation, settings);
            return true;
        }

        /// <summary>Zeigt den Dialog an, true = OK. Jede Eingabe erscheint sofort am Element, danach gilt wieder seine Beschreibung.</summary>
        private bool ShowDialogWithPreview(AnnotationControl annotation, GateSettingsViewModelBase settings)
        {
            void Update(object? sender, PropertyChangedEventArgs e) => annotation.ShowPreview(settings);

            _previewedAnnotation = annotation;
            settings.PropertyChanged += Update;
            try
            {
                annotation.ShowPreview(settings);
                return ShowSettingsDialog(settings, Window.GetWindow(_canvas));
            }
            finally
            {
                settings.PropertyChanged -= Update;
                _previewedAnnotation = null;
                annotation.EndPreview();
            }
        }

        internal void ApplyAnnotationSettings(AnnotationControl annotation, GateSettingsViewModelBase settings)
        {
            settings.Apply();
            annotation.Refresh();
            _viewport.InvalidateExtent();

            string name = PageElementText.GetName(annotation);
            ChangeCompleted?.Invoke($"{name} geändert");
            StatusChanged?.Invoke($"{name} geändert.", StatusSeverity.Info);
        }

        /// <summary>Fragt den Text sofort ab und setzt ihn mit der linken oberen Ecke an die Stelle; ohne Eingabe entsteht nichts.</summary>
        internal void PlaceText(Point pos)
        {
            Point origin = Grid.Snap(pos);
            var document = new TextDocument { X = origin.X, Y = origin.Y };
            var settings = new TextSettingsViewModel(document);
            var annotation = new TextAnnotation(document);

            // Die Vorschau gehört noch nicht zur Seite
            _canvas.Children.Add(annotation);
            bool isConfirmed;
            try
            {
                isConfirmed = ShowDialogWithPreview(annotation, settings);
            }
            finally
            {
                _canvas.Children.Remove(annotation);
            }

            if (!isConfirmed || settings.Validate() != null)
            {
                StatusChanged?.Invoke("Kein Text eingefügt.", StatusSeverity.Info);
                return;
            }

            settings.Apply();
            annotation.Refresh();
            CompletePlacing(annotation);
        }

        /// <summary>
        /// Setzt einen aus der Gatter-Leiste abgelegten Text. Erst nach dem Ende des Ziehens aufrufen, sonst liefe der
        /// Dialog innerhalb des Ziehvorgangs von Windows.
        /// </summary>
        internal void PlaceDroppedText()
        {
            if (_droppedTextPos is not Point pos)
                return;

            _droppedTextPos = null;
            PlaceText(pos);
        }

        private void CompletePlacing(AnnotationControl annotation)
        {
            AddAnnotation(annotation);
            _viewport.InvalidateExtent();

            string name = PageElementText.GetName(annotation);
            ChangeCompleted?.Invoke($"{name} platziert");
            StatusChanged?.Invoke($"{name} platziert – Doppelklick öffnet die Eigenschaften.", StatusSeverity.Info);
        }

        internal void StartFrame(Point pos)
        {
            _selectMouseDownPos = pos;
            _hasDragMoved = false;
            _frameStart = Grid.Snap(pos);
            _frameEnd = _frameStart.Value;
            _surface.CaptureMouse();
        }

        internal void UpdateFramePreview(Point pos)
        {
            if (_frameStart is not Point start || (!_hasDragMoved && IsSameClickPosition(pos, _selectMouseDownPos)))
                return;

            _hasDragMoved = true;
            _frameEnd = Grid.Snap(pos);
            if (_framePreview == null)
            {
                _framePreview = new FrameAnnotation(new FrameDocument()) { Opacity = cFramePreviewOpacity };
                _canvas.Children.Add(_framePreview);
            }

            _framePreview.SetBounds(GetArea(start, _frameEnd));
        }

        internal void CompleteFrame()
        {
            if (_frameStart is not Point start)
                return;

            var area = GetArea(start, _frameEnd);
            EndFrameDrawing();

            if (area.Width < AnnotationRules.MinFrameSize || area.Height < AnnotationRules.MinFrameSize)
            {
                // Ein bloßer Klick auf einen vorhandenen Rahmen ist der Beginn eines Doppelklicks
                if (EditState.ClickedGate == null)
                    StatusChanged?.Invoke(
                        $"Kein Rahmen eingefügt: mit gedrückter Maustaste aufziehen, mindestens {AnnotationRules.MinFrameSize / DrawingGrid.UnitsPerMillimeter:0} mm breit und hoch.",
                        StatusSeverity.Info);
                return;
            }

            // Der nächste Klick gehört nicht mehr zu diesem Ziehen
            EditState.ClickedGate = null;
            CompletePlacing(new FrameAnnotation(new FrameDocument { X = area.X, Y = area.Y, Width = area.Width, Height = area.Height, WrapTitle = true }));
        }

        private static Rect GetArea(Point a, Point b)
        {
            Point size = DrawingGrid.Clean(new Point(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y)));
            return new Rect(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), size.X, size.Y);
        }

        /// <summary>Verwirft einen begonnenen Rahmen.</summary>
        private void EndFrameDrawing()
        {
            if (_frameStart == null)
                return;

            _frameStart = null;
            _canvas.Children.Remove(_framePreview);
            _framePreview = null;
            ReleaseSurface();
        }

        /// <summary>Griff des ausgewählten Rahmens; er liegt sichtbar obenauf und hat deshalb Vorrang vor Leitungen.</summary>
        private bool TryStartResize(Point pos)
        {
            var edges = EditState.IsExtendingSelection ? FrameEdges.None : _frameHandles.Find(pos);
            if (edges == FrameEdges.None || _frameHandles.Frame is not { } frame)
                return false;

            EditState.ClickedGate = frame;
            _frameResize = new FrameResizeSession(frame, edges, Grid);
            _netManager.ClearSegmentHighlight();
            _snapIndicator.Visibility = Visibility.Collapsed;
            _surface.Cursor = GetResizeCursor(edges);
            _surface.CaptureMouse();
            return true;
        }

        private bool TryPressAnnotation(Point pos)
        {
            if (FindAnnotation(pos) is not { } annotation)
                return false;

            bool extend = EditState.IsExtendingSelection;
            EditState.ClickedGate = extend ? null : annotation;
            PressElement(annotation, extend);
            _pressedAnnotation = annotation;
            _pressedAnnotationStart = annotation.Position;
            _surface.CaptureMouse();
            return true;
        }

        private void MoveAnnotationOrHandle(Point pos)
        {
            Vector distance = pos - _selectMouseDownPos;
            if (_frameResize != null)
            {
                _frameResize.Move(distance);
                UpdateFrameHandles();
            }
            else if (_pressedAnnotation is { } annotation)
            {
                MoveElement(annotation, Grid.Snap(_pressedAnnotationStart + distance) - _pressedAnnotationStart);
            }
        }

        /// <summary>
        /// Beendet das Verschieben oder Ändern der Größe. Gibt die Beschreibung der Änderung zurück; null, wenn sich nichts geändert hat.
        /// </summary>
        private string? EndAnnotationDrag()
        {
            string? description = null;
            if (_pressedAnnotation != null)
            {
                _pressedAnnotation = null;
                description = EndElementMove();
            }
            else if (_frameResize is { } resize)
            {
                _frameResize = null;
                description = resize.HasChanged ? "Rahmengröße geändert" : null;
            }
            else
            {
                return null;
            }

            ReleaseSurface();
            return description;
        }

        private void CompleteAnnotationDrag()
        {
            if (EndAnnotationDrag() is string description)
                ChangeCompleted?.Invoke(description);
        }

        /// <summary>Erst aufrufen, wenn die Aktion beendet ist: Das Freigeben löst <c>LostMouseCapture</c> aus.</summary>
        private void ReleaseSurface()
        {
            if (_surface.IsMouseCaptured)
                _surface.ReleaseMouseCapture();
        }

        private void UpdateFrameHandles() =>
            _frameHandles.Show(Selection.Elements.Count == 1 ? Selection.Elements[0] as FrameAnnotation : null, 1.0 / _viewport.Zoom);

        /// <summary>Mauszeiger über Text oder Rahmen; null, wenn dort keiner ist.</summary>
        private Cursor? GetAnnotationCursor(Point pos) => FindAnnotation(pos) != null ? Cursors.SizeAll : null;

        private static Cursor? GetResizeCursor(FrameEdges edges) => edges switch
        {
            FrameEdges.None => null,
            FrameEdges.Left or FrameEdges.Right => Cursors.SizeWE,
            FrameEdges.Top or FrameEdges.Bottom => Cursors.SizeNS,
            FrameEdges.Left | FrameEdges.Top or FrameEdges.Right | FrameEdges.Bottom => Cursors.SizeNWSE,
            _ => Cursors.SizeNESW
        };

        /// <summary>
        /// Alles, was sich mit dem gezogenen Element bewegt: die Auswahl, zu der es gehört, und der Inhalt aller Rahmen
        /// darunter. Mit Alt bleibt der Inhalt stehen.
        /// </summary>
        private List<IPageElement> GetMovedElements(IReadOnlyCollection<IPageElement> grabbed)
        {
            var frames = EditState.GetModifiers().HasFlag(ModifierKeys.Alt)
                ? []
                : grabbed.OfType<FrameAnnotation>().Select(f => f.Bounds).ToList();
            var moved = grabbed.ToHashSet();
            return Elements.Where(e => moved.Contains(e) || frames.Any(f => f.Contains(e.Bounds))).ToList();
        }
    }
}
