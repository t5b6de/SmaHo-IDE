using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.Views.Coloring;
using System.Windows;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views.Controls
{
    /// <summary>
    /// Hintergrund der Zeichenfläche mit dem sichtbaren Raster. Zeichnet nur den Ausschnitt in Bildschirmkoordinaten;
    /// der Aufwand hängt daher nicht von der Größe des Schaltplans ab. Reine Anzeige, nimmt keine Mausereignisse an.
    /// </summary>
    internal sealed class GridLayer : FrameworkElement
    {
        private const double cDotSize = 2.0;

        private double _step;
        private GridDisplaySettings _display = new() { IsVisible = false };
        private Point _origin;
        private double _zoom = 1.0;

        /// <summary>Abstand der gezeichneten Linien in Zeicheneinheiten; null, solange kein Raster gezeigt wird.</summary>
        public double? LineDistance => _display.IsVisible ? _step * GridSpacing.GetInterval(_step, _zoom) : null;

        public GridDisplayStyle DisplayStyle => _display.Style;

        public GridLayer()
        {
            IsHitTestVisible = false;
            ClipToBounds = true;

            // Linien und Punkte scharf auf ganzen Gerätepixeln statt je nach Lage verwaschen
            RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
            this.RedrawOnSchemeChange();
        }

        /// <param name="step">Arbeitsraster in Zeicheneinheiten.</param>
        public void SetGrid(double step, GridDisplaySettings display)
        {
            _step = step;
            _display = display;
            InvalidateVisual();
        }

        public void SetView(double zoom, Point origin)
        {
            _zoom = zoom;
            _origin = origin;
            if (_display.IsVisible)
                InvalidateVisual();
        }

        protected override void OnRender(DrawingContext context)
        {
            var area = new Rect(RenderSize);
            context.DrawRectangle(this.GetBrush(SchemeColors.DrawingArea), null, area);
            if (LineDistance is not double distance || area.Width <= 0 || area.Height <= 0)
                return;

            double spacing = distance * _zoom;
            var first = new Point(
                GridSpacing.GetFirstLine(_origin.X, distance, _zoom),
                GridSpacing.GetFirstLine(_origin.Y, distance, _zoom));

            if (_display.Style == GridDisplayStyle.Lines)
                DrawLines(context, area, first, spacing);
            else
                DrawDots(context, area, first, spacing);
        }

        private void DrawLines(DrawingContext context, Rect area, Point first, double spacing)
        {
            var pen = this.GetPen(SchemeColors.GridLine, 1.0 / DpiScale);

            for (double x = first.X; x < area.Width; x += spacing)
                context.DrawLine(pen, new Point(x, 0), new Point(x, area.Height));
            for (double y = first.Y; y < area.Height; y += spacing)
                context.DrawLine(pen, new Point(0, y), new Point(area.Width, y));
        }

        /// <summary>
        /// Jede Punktreihe ist eine gestrichelte Linie, weil ein großes Fenster mehrere zehntausend Punkte zeigt.
        /// Ein gekacheltes Muster (<see cref="DrawingBrush"/>) wäre unscharf und ohne Grafikkarte deutlich langsamer.
        /// </summary>
        private void DrawDots(DrawingContext context, Rect area, Point first, double spacing)
        {
            // Ganze Gerätepixel, damit alle Punkte gleich groß sind
            double size = Math.Round(cDotSize * DpiScale) / DpiScale;
            var pen = new Pen(this.GetBrush(SchemeColors.GridDot), size)
            {
                DashStyle = new DashStyle([1.0, spacing / size - 1.0], 0), // in Vielfachen der Linienstärke
                DashCap = PenLineCap.Flat
            };
            pen.Freeze();

            for (double y = first.Y; y < area.Height; y += spacing)
                context.DrawLine(pen, new Point(first.X - size / 2, y), new Point(area.Width, y));
        }

        private double DpiScale => VisualTreeHelper.GetDpi(this).DpiScaleX;
    }
}
