using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.ViewModels.Routing;
using SmaHo_C_IDE.Views.Controls.Routing;
using System.Windows;

namespace SmaHo_C_IDE.Application
{
    /// <summary>
    /// Verschieben einer Teillinie eines <see cref="NetSegment"/> im Auswahlmodus.
    /// Endet die Teillinie an einem Verbindungspunkt (<see cref="JunctionNetNode"/>), wandert dieser mit,
    /// solange er auf den angrenzenden Leitungen bleiben kann (z. B. Stiel eines T entlang des Querbalkens).
    /// Erst wenn das Ende des Querbalkens erreicht ist, entsteht ein zusätzliches Verbindungsstück.
    /// </summary>
    public sealed class SegmentDragSession
    {
        private const double NodeMargin = 2.0;

        private readonly DrawingGrid _grid;
        private readonly NetSegment _segment;
        private readonly int _activeIndex;
        private readonly JunctionSlider? _startSlider;
        private readonly JunctionSlider? _endSlider;

        public MultiPolylineConnector Net { get; }
        public NetSegment Segment => _segment;
        public bool IsHorizontal { get; }

        private SegmentDragSession(
            MultiPolylineConnector net,
            NetSegment segment,
            int activeIndex,
            bool isHorizontal,
            JunctionSlider? startSlider,
            JunctionSlider? endSlider,
            DrawingGrid grid)
        {
            _grid = grid;
            Net = net;
            _segment = segment;
            _activeIndex = activeIndex;
            IsHorizontal = isHorizontal;
            _startSlider = startSlider;
            _endSlider = endSlider;
        }

        public static SegmentDragSession Begin(MultiPolylineConnector net, NetSegment segment, int subSegmentIndex, DrawingGrid grid)
        {
            bool isStartLeg = subSegmentIndex == 0;
            bool isEndLeg = subSegmentIndex == segment.Points.Count - 2;

            // Eine waagerechte Teillinie wird senkrecht verschoben und umgekehrt
            Point a = segment.Points[subSegmentIndex];
            Point b = segment.Points[subSegmentIndex + 1];
            bool legIsHorizontal = Math.Abs(a.Y - b.Y) <= Math.Abs(a.X - b.X);
            bool moveAlongX = !legIsHorizontal;

            var startSlider = isStartLeg ? JunctionSlider.TryCreate(net, segment, segment.NodeA, moveAlongX, grid) : null;
            var endSlider = isEndLeg ? JunctionSlider.TryCreate(net, segment, segment.NodeB, moveAlongX, grid) : null;

            var (activeIndex, isHorizontal) = segment.BeginSubSegmentDrag(subSegmentIndex);
            return new SegmentDragSession(net, segment, activeIndex, isHorizontal, startSlider, endSlider, grid);
        }

        /// <param name="target">Mausposition in Zeichenkoordinaten.</param>
        /// <param name="snapTolerance">Fangbereich in Zeichenkoordinaten.</param>
        public void Move(Point target, double snapTolerance)
        {
            double coordinate = Snap(IsHorizontal ? target.Y : target.X, snapTolerance);

            // Erst die Verbindungspunkte nachführen (passt angrenzende Leitungen an), dann die Teillinie setzen.
            _startSlider?.MoveTo(coordinate);
            _endSlider?.MoveTo(coordinate);
            _segment.SetSubSegmentCoordinate(_activeIndex, IsHorizontal, coordinate);
        }

        private double Snap(double value, double tolerance)
        {
            var guides = _segment
                .GetSnapCoordinates(_activeIndex, IsHorizontal, _startSlider != null, _endSlider != null)
                .Concat(_startSlider?.SnapCoordinates ?? [])
                .Concat(_endSlider?.SnapCoordinates ?? []);

            return _grid.Snap(value, guides, tolerance);
        }

        public void End()
        {
            _segment.EndSubSegmentDrag();
            _startSlider?.Finish(_segment);
            _endSlider?.Finish(_segment);
        }

        private sealed class JunctionSlider
        {
            private readonly MultiPolylineConnector _net;
            private readonly JunctionNetNode _junction;
            private readonly bool _alongX;
            private readonly double _min;
            private readonly double _max;

            /// <summary>Knicke angrenzender Leitungen; dort fluchtet die Teillinie mit deren Fortsetzung.</summary>
            public IReadOnlyList<double> SnapCoordinates { get; }

            private JunctionSlider(MultiPolylineConnector net, JunctionNetNode junction, bool alongX, double min, double max, IReadOnlyList<double> snapCoordinates)
            {
                _net = net;
                _junction = junction;
                _alongX = alongX;
                _min = min;
                _max = max;
                SnapCoordinates = snapCoordinates;
            }

            public static JunctionSlider? TryCreate(MultiPolylineConnector net, NetSegment dragged, NetNode node, bool alongX, DrawingGrid grid)
            {
                if (node is not JunctionNetNode junction)
                    return null;

                var others = net.GetIncidentSegments(junction).Where(s => !ReferenceEquals(s, dragged)).ToList();
                if (others.Count == 0)
                    return null;

                Point jp = junction.Position;
                double c0 = alongX ? jp.X : jp.Y;
                double min = double.NegativeInfinity;
                double max = double.PositiveInfinity;
                var snapCoordinates = new List<double>();

                foreach (var other in others)
                {
                    // Eine Teilungsstelle begrenzt den Weg nicht, dahinter geht es gerade weiter
                    var pts = WireCrossings.MergeStraightLegs(other.GetPointsFrom(junction));
                    int farIndex = -1;
                    for (int i = 1; i < pts.Count; i++)
                    {
                        if ((pts[i] - jp).Length > OrthogonalRouter.Epsilon)
                        {
                            farIndex = i;
                            break;
                        }
                    }

                    if (farIndex < 0)
                        continue;

                    Point far = pts[farIndex];
                    bool legAlongAxis = alongX
                        ? Math.Abs(far.Y - jp.Y) < OrthogonalRouter.Epsilon
                        : Math.Abs(far.X - jp.X) < OrthogonalRouter.Epsilon;

                    // Quer zur Bewegungsrichtung liegende Leitungen wandern einfach mit.
                    if (!legAlongAxis)
                        continue;

                    // Entlang der Bewegungsrichtung liegende Leitungen (Querbalken) begrenzen den Weg.
                    double f = alongX ? far.X : far.Y;
                    bool endsAtNode = farIndex == pts.Count - 1;
                    double limit = endsAtNode ? LimitBeforeNode(f, c0, grid) : f;
                    if (!endsAtNode)
                        snapCoordinates.Add(f);

                    if (f > c0)
                        max = Math.Min(max, limit);
                    else
                        min = Math.Max(min, limit);
                }

                if (min > c0 || max < c0)
                    return null;

                // Angrenzende Leitungen nur noch lokal anpassen (keine komplette Neuberechnung während des Ziehens)
                foreach (var other in others)
                    other.FreezeRoute();

                return new JunctionSlider(net, junction, alongX, min, max, snapCoordinates);
            }

            /// <summary>Letzter Rasterpunkt mit Mindestabstand vor einem Nachbarknoten; gibt es keinen, bleibt der Punkt liegen.</summary>
            private static double LimitBeforeNode(double nodeCoordinate, double current, DrawingGrid grid)
            {
                if (nodeCoordinate > current)
                {
                    double limit = nodeCoordinate - NodeMargin;
                    return limit < current ? limit : Math.Max(current, grid.SnapDown(limit));
                }
                else
                {
                    double limit = nodeCoordinate + NodeMargin;
                    return limit > current ? limit : Math.Min(current, grid.SnapUp(limit));
                }
            }

            public void MoveTo(double coordinate)
            {
                double c = Math.Clamp(coordinate, _min, _max);
                Point p = _junction.Position;
                _junction.SetPosition(_alongX ? new Point(c, p.Y) : new Point(p.X, c));
            }

            public void Finish(NetSegment dragged)
            {
                foreach (var seg in _net.GetIncidentSegments(_junction))
                {
                    if (!ReferenceEquals(seg, dragged))
                        seg.NormalizeRoute();
                }
            }
        }
    }
}
