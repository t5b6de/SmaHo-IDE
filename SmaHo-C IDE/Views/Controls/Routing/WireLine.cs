using SmaHo_C_IDE.ViewModels.Routing;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SmaHo_C_IDE.Views.Controls.Routing
{
    /// <summary>
    /// Gezeichnete Leitung eines <see cref="NetSegment"/> samt Bögen über fremde Leitungen. Die Bögen gehören zur selben
    /// Linie und übernehmen so Farbe, Stärke und Strichelung; für die Maus zählt nur die gerade Linienführung.
    /// </summary>
    public sealed class WireLine : Shape
    {
        private readonly Action _routeChanged;
        private IReadOnlyList<Point>? _route;
        private Geometry? _geometry;
        private ResourceKey? _color;

        public NetSegment Segment { get; }

        /// <summary>Linienführung ohne überflüssige Zwischenpunkte; darauf beziehen sich die <see cref="Hops"/>.</summary>
        public IReadOnlyList<Point> Route => _route ??= WireCrossings.MergeStraightLegs(Segment.Points);

        public IReadOnlyList<WireHop> Hops { get; private set; } = [];

        /// <param name="routeChanged">Wird nach jeder Änderung der Linienführung aufgerufen; die Bögen sind dann neu zu bestimmen.</param>
        public WireLine(NetSegment segment, Action routeChanged)
        {
            Segment = segment;
            _routeChanged = routeChanged;
            segment.PropertyChanged += OnSegmentChanged;
        }

        /// <summary>Die Farbe folgt danach dem Farbschema. Wird sehr oft mit derselben Farbe aufgerufen.</summary>
        public void SetColor(ResourceKey color)
        {
            if (ReferenceEquals(color, _color))
                return;

            _color = color;
            SetResourceReference(StrokeProperty, color);
        }

        /// <summary>Löst die Linie vom Segment, das sie sonst überdauern kann.</summary>
        public void Detach() => Segment.PropertyChanged -= OnSegmentChanged;

        public void SetHops(IReadOnlyList<WireHop> hops)
        {
            if (hops.SequenceEqual(Hops))
                return;

            Hops = hops;
            Redraw();
        }

        private void OnSegmentChanged(object? sender, PropertyChangedEventArgs e)
        {
            _route = null;
            Hops = [];
            Redraw();
            _routeChanged();
        }

        private void Redraw()
        {
            _geometry = null;
            InvalidateMeasure();
            InvalidateVisual();
        }

        protected override Geometry DefiningGeometry => _geometry ??= CreateGeometry();

        protected override HitTestResult? HitTestCore(PointHitTestParameters hitTestParameters) =>
            Segment.HitTest(hitTestParameters.HitPoint).Distance <= StrokeThickness / 2
                ? new PointHitTestResult(this, hitTestParameters.HitPoint)
                : null;

        private Geometry CreateGeometry()
        {
            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
            {
                context.BeginFigure(Route[0], isFilled: false, isClosed: false);
                for (int i = 0; i < Route.Count - 1; i++)
                {
                    foreach (var hop in GetHopsAlong(i))
                        DrawHop(context, Route[i], Route[i + 1], hop);
                    context.LineTo(Route[i + 1], isStroked: true, isSmoothJoin: false);
                }
            }

            geometry.Freeze();
            return geometry;
        }

        /// <summary>Bögen einer Teillinie in Zeichenrichtung.</summary>
        private IEnumerable<WireHop> GetHopsAlong(int legIndex)
        {
            var hops = Hops.Where(h => h.LegIndex == legIndex);
            Vector leg = Route[legIndex + 1] - Route[legIndex];
            return leg.X + leg.Y > 0 ? hops : hops.Reverse();
        }

        /// <summary>Viertelkreis hinauf, gerade über alle Kreuzungen, Viertelkreis hinab.</summary>
        private static void DrawHop(StreamGeometryContext context, Point from, Point to, WireHop hop)
        {
            bool isHorizontal = Math.Abs(from.Y - to.Y) < OrthogonalRouter.Epsilon;
            bool isForward = isHorizontal ? to.X > from.X : to.Y > from.Y;
            double begin = isForward ? hop.First : hop.Last;
            double end = isForward ? hop.Last : hop.First;
            double towardsBegin = isForward ? -hop.Radius : hop.Radius;
            var size = new Size(hop.Radius, hop.Radius);
            var direction = isForward ? SweepDirection.Clockwise : SweepDirection.Counterclockwise;

            context.LineTo(PointAt(begin + towardsBegin, 0), isStroked: true, isSmoothJoin: false);
            ArcTo(PointAt(begin, hop.Radius));
            if (begin != end)
                context.LineTo(PointAt(end, hop.Radius), isStroked: true, isSmoothJoin: true);
            ArcTo(PointAt(end - towardsBegin, 0));

            Point PointAt(double along, double height) =>
                isHorizontal ? new Point(along, from.Y - height) : new Point(from.X + height, along);

            void ArcTo(Point point) =>
                context.ArcTo(point, size, rotationAngle: 0, isLargeArc: false, direction, isStroked: true, isSmoothJoin: true);
        }
    }
}
