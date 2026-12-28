using SmaHo_C_IDE.ViewModels.Routing;
using SmaHo_C_IDE.Views.Coloring;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views.Controls.Routing
{
    /// <summary>Stelle, an der ein Klick eine Leitung teilen würde.</summary>
    /// <param name="IsPossible">False, wenn dort nicht geteilt werden kann.</param>
    public sealed record SplitPreview(Point Point, bool IsHorizontal, bool IsPossible);

    /// <summary>
    /// Querstriche an den Teilungsstellen von Leitungen, dazu die Vorschau für eine neue. Reine Bedienhilfe und nur
    /// sichtbar, solange die Maus sie braucht: Im Schaltplan selbst sieht eine geteilte Leitung aus wie jede andere.
    /// </summary>
    public sealed class SplitMarks : FrameworkElement
    {
        private const double cLength = 10.0;
        private const double cPreviewLength = 18.0;
        private const double cThickness = 2.0;

        private double _scale = 1.0;

        /// <summary>Vorhandene Teilungsstellen und die Ausrichtung der geteilten Leitung.</summary>
        public IReadOnlyList<(Point Point, bool IsHorizontal)> Marks { get; private set; } = [];

        public SplitPreview? Preview { get; private set; }

        public bool IsActive { get; private set; }

        public SplitMarks()
        {
            IsHitTestVisible = false;
            Panel.SetZIndex(this, 9);
            this.RedrawOnSchemeChange();
        }

        /// <param name="scale">Zeicheneinheiten je Bildschirmeinheit.</param>
        public void Show(IEnumerable<NetSegment> segments, double scale, SplitPreview? preview = null)
        {
            Marks = segments
                .Where(s => s.Splits.Count > 0)
                .SelectMany(s => Enumerable.Range(0, s.Points.Count)
                    .Where(s.IsSplit)
                    .Select(i => (s.Points[i], Math.Abs(s.Points[i].Y - s.Points[i + 1].Y) < OrthogonalRouter.Epsilon)))
                .ToList();
            Preview = preview;
            _scale = scale;
            IsActive = true;
            InvalidateVisual();
        }

        public void Clear()
        {
            if (!IsActive)
                return;

            Marks = [];
            Preview = null;
            IsActive = false;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            foreach (var (point, isHorizontal) in Marks)
                DrawMark(point, isHorizontal, cLength, SchemeColors.SelectionOutline);

            if (Preview is { } preview)
                DrawMark(preview.Point, preview.IsHorizontal, cPreviewLength, preview.IsPossible ? SchemeColors.ActionPreview : SchemeColors.ActionRefused);

            void DrawMark(Point point, bool isHorizontal, double length, ResourceKey color)
            {
                Vector half = (isHorizontal ? new Vector(0, length) : new Vector(length, 0)) * _scale / 2;
                drawingContext.DrawLine(this.GetPen(color, cThickness * _scale), point - half, point + half);
            }
        }
    }
}
