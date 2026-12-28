using SmaHo_C_IDE.ViewModels.Routing;
using SmaHo_C_IDE.Views.Coloring;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views.Controls.Routing
{
    /// <summary>
    /// Hinterlegt die ausgewählten Leitungen einer Seite; die Leitungen selbst behalten Farbe und Strichelung.
    /// Ein einziges Element für alle, weil je eine zusätzliche Linie große Auswahlen beim Ziehen spürbar bremst.
    /// </summary>
    public sealed class WireSelectionHighlight : FrameworkElement
    {
        private const double cThickness = 9.0;

        public IReadOnlyCollection<NetSegment> Segments { get; private set; } = [];

        public WireSelectionHighlight()
        {
            IsHitTestVisible = false;
            Panel.SetZIndex(this, -1);
            this.RedrawOnSchemeChange();
        }

        public void Show(IReadOnlyCollection<NetSegment> segments)
        {
            foreach (var segment in Segments)
                segment.PropertyChanged -= OnSegmentChanged;

            Segments = segments;
            foreach (var segment in Segments)
                segment.PropertyChanged += OnSegmentChanged;

            InvalidateVisual();
        }

        private void OnSegmentChanged(object? sender, PropertyChangedEventArgs e) => InvalidateVisual();

        protected override void OnRender(DrawingContext drawingContext)
        {
            if (Segments.Count == 0)
                return;

            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
            {
                foreach (var segment in Segments)
                {
                    context.BeginFigure(segment.Points[0], isFilled: false, isClosed: false);
                    context.PolyLineTo(segment.Points.Skip(1).ToList(), isStroked: true, isSmoothJoin: true);
                }
            }

            geometry.Freeze();
            var pen = new Pen(this.GetBrush(SchemeColors.SelectionHalo), cThickness) { LineJoin = PenLineJoin.Round };
            pen.Freeze();
            drawingContext.DrawGeometry(null, pen, geometry);
        }
    }
}
