using System.ComponentModel;
using System.Windows;

namespace SmaHo_C_IDE.ViewModels.Routing
{
    /// <summary>
    /// Visuelles und topologisches Leitungssegment zwischen zwei <see cref="NetNode"/>-Knoten
    /// mit orthogonaler Linienführung und verschiebbaren Teillinien.
    /// </summary>
    public sealed class NetSegment : INotifyPropertyChanged, IDisposable
    {
        private const double SnapAlignmentTolerance = 5.0;

        public event PropertyChangedEventHandler? PropertyChanged;

        public NetNode NodeA { get; }
        public NetNode NodeB { get; }

        private List<Point> _points;
        private bool _hasCustomRoute;
        private LegOrientation _startOrientation = LegOrientation.Horizontal;
        private LegOrientation _endOrientation = LegOrientation.Horizontal;

        public IReadOnlyList<Point> Points => _points;

        /// <summary>Ausrichtung der Teillinie an <see cref="NodeA"/>.</summary>
        public LegOrientation StartOrientation => _startOrientation;

        /// <summary>Ausrichtung der Teillinie an <see cref="NodeB"/>.</summary>
        public LegOrientation EndOrientation => _endOrientation;

        public NetSegment(NetNode nodeA, NetNode nodeB)
        {
            NodeA = nodeA;
            NodeB = nodeB;
            _points = BuildOrthogonalPoints(NodeA.Position, NodeB.Position);

            NodeA.PropertyChanged += OnEndpointChanged;
            NodeB.PropertyChanged += OnEndpointChanged;
        }

        /// <summary>
        /// Erstellt ein Segment mit vorgegebener Linienführung (z. B. vom Router oder beim Teilen/Zusammenfügen
        /// bestehender Leitungen, damit die sichtbare Geometrie erhalten bleibt).
        /// Die Ausrichtungen an den Enden werden aus der Linienführung abgeleitet und bei späteren
        /// Knotenbewegungen beibehalten.
        /// </summary>
        public NetSegment(NetNode nodeA, NetNode nodeB, IReadOnlyList<Point> points)
        {
            NodeA = nodeA;
            NodeB = nodeB;

            _points = points.Count >= 2 ? [.. points] : [nodeA.Position, nodeB.Position];
            _points[0] = nodeA.Position;
            _points[^1] = nodeB.Position;
            OrthogonalRouter.Simplify(_points);
            UpdateOrientationsFromPoints();
            _hasCustomRoute = !OrthogonalRouter.AreEqual(_points, BuildOrthogonalPoints(nodeA.Position, nodeB.Position));

            NodeA.PropertyChanged += OnEndpointChanged;
            NodeB.PropertyChanged += OnEndpointChanged;
        }

        /// <summary>
        /// Liefert die Stützpunkte ausgehend vom angegebenen Endknoten.
        /// </summary>
        public List<Point> GetPointsFrom(NetNode node)
        {
            var pts = new List<Point>(_points);
            if (ReferenceEquals(node, NodeB))
                pts.Reverse();
            else if (!ReferenceEquals(node, NodeA))
                throw new ArgumentException("Knoten gehört nicht zu diesem Segment.", nameof(node));
            return pts;
        }

        /// <summary>
        /// Teilt die Linienführung an einem Punkt auf der Polyline in zwei Teile (NodeA -> Punkt, Punkt -> NodeB),
        /// ohne die sichtbare Geometrie zu verändern.
        /// </summary>
        public (List<Point> First, List<Point> Second) SplitPointsAt(Point splitPoint)
        {
            var (_, closest, subIndex, _) = HitTest(splitPoint);

            var first = new List<Point>();
            for (int i = 0; i <= subIndex; i++)
                first.Add(_points[i]);
            first.Add(closest);

            var second = new List<Point> { closest };
            for (int i = subIndex + 1; i < _points.Count; i++)
                second.Add(_points[i]);

            return (first, second);
        }

        public bool Connects(NetNode node) => ReferenceEquals(NodeA, node) || ReferenceEquals(NodeB, node);

        public NetNode GetOther(NetNode node)
        {
            if (ReferenceEquals(NodeA, node)) return NodeB;
            if (ReferenceEquals(NodeB, node)) return NodeA;
            throw new ArgumentException("Knoten gehört nicht zu diesem Segment.", nameof(node));
        }

        /// <summary>
        /// Berechnet den minimalen Abstand eines Punkts zur orthogonalen Polyline sowie den nächstgelegenen Punkt
        /// und den Index + Orientierung der getroffenen Teillinie.
        /// </summary>
        public (double Distance, Point ClosestPoint, int SubSegmentIndex, bool IsHorizontal) HitTest(Point target)
        {
            double minDistance = double.MaxValue;
            Point bestPoint = _points[0];
            int bestIndex = 0;
            bool bestIsHorizontal = true;

            for (int i = 0; i < _points.Count - 1; i++)
            {
                Point a = _points[i];
                Point b = _points[i + 1];
                Point projected = ProjectPointToLineSegment(target, a, b);
                double dist = (target - projected).Length;
                if (dist < minDistance)
                {
                    minDistance = dist;
                    bestPoint = projected;
                    bestIndex = i;
                    bestIsHorizontal = Math.Abs(a.Y - b.Y) <= Math.Abs(a.X - b.X);
                }
            }

            return (minDistance, bestPoint, bestIndex, bestIsHorizontal);
        }

        /// <summary>
        /// Bereitet das Verschieben einer orthogonalen Teillinie vor (fügt bei Randsegmenten ggf. Knickpunkte ein)
        /// und gibt den aktiven inneren Segment-Index sowie die Bewegungsrichtung zurück.
        /// </summary>
        public (int ActiveIndex, bool IsHorizontal) BeginSubSegmentDrag(int subSegmentIndex)
        {
            if (subSegmentIndex < 0 || subSegmentIndex >= _points.Count - 1)
                throw new ArgumentOutOfRangeException(nameof(subSegmentIndex));

            _hasCustomRoute = true;

            Point a = _points[subSegmentIndex];
            Point b = _points[subSegmentIndex + 1];
            bool isHorizontal = Math.Abs(a.Y - b.Y) <= Math.Abs(a.X - b.X);

            if (_points.Count == 2)
            {
                _points.Insert(1, _points[0]);
                _points.Insert(2, _points[2]);
                return (1, isHorizontal);
            }

            if (subSegmentIndex == 0)
            {
                _points.Insert(1, _points[0]);
                return (1, isHorizontal);
            }

            if (subSegmentIndex == _points.Count - 2)
            {
                _points.Insert(_points.Count - 1, _points[^1]);
                return (_points.Count - 3, isHorizontal);
            }

            return (subSegmentIndex, isHorizontal);
        }

        /// <summary>
        /// Verschiebt die aktive Teillinie orthogonal zur Mausposition (mit leichtem Einrasten auf Endpunkt-Achsen).
        /// </summary>
        public void MoveSubSegment(int activeIndex, bool isHorizontal, Point targetPoint)
        {
            double coordinate = ResolveDragCoordinate(isHorizontal, targetPoint, startSlides: false, endSlides: false);
            SetSubSegmentCoordinate(activeIndex, isHorizontal, coordinate);
        }

        /// <summary>
        /// Ermittelt die Zielkoordinate (Y bei waagerechter, X bei senkrechter Teillinie) inkl. Einrasten
        /// auf die Achse feststehender Endpunkte. Mitlaufende Endpunkte (verschobene Verbindungspunkte) werden
        /// beim Einrasten ignoriert.
        /// </summary>
        public double ResolveDragCoordinate(bool isHorizontal, Point targetPoint, bool startSlides, bool endSlides)
        {
            double value = isHorizontal ? targetPoint.Y : targetPoint.X;
            double refA = isHorizontal ? _points[0].Y : _points[0].X;
            double refB = isHorizontal ? _points[^1].Y : _points[^1].X;

            if (!startSlides && Math.Abs(value - refA) <= SnapAlignmentTolerance)
                return refA;
            if (!endSlides && Math.Abs(value - refB) <= SnapAlignmentTolerance)
                return refB;
            return value;
        }

        /// <summary>
        /// Setzt die aktive (innere) Teillinie auf die angegebene Koordinate.
        /// </summary>
        public void SetSubSegmentCoordinate(int activeIndex, bool isHorizontal, double coordinate)
        {
            if (activeIndex <= 0 || activeIndex >= _points.Count - 2)
                return;

            Point pA = _points[activeIndex];
            Point pB = _points[activeIndex + 1];

            if (isHorizontal)
            {
                _points[activeIndex] = new Point(pA.X, coordinate);
                _points[activeIndex + 1] = new Point(pB.X, coordinate);
            }
            else
            {
                _points[activeIndex] = new Point(coordinate, pA.Y);
                _points[activeIndex + 1] = new Point(coordinate, pB.Y);
            }

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Points)));
        }

        /// <summary>
        /// Fixiert die aktuelle Linienführung: bei Knotenbewegungen werden nur noch die angrenzenden
        /// Stützpunkte nachgeführt, statt die Leitung komplett neu zu routen.
        /// </summary>
        public void FreezeRoute()
        {
            if (_points.Count > 2)
                _hasCustomRoute = true;
        }

        /// <summary>
        /// Bereinigt die Linienführung (deckungsgleiche/kollineare Punkte) und aktualisiert die End-Ausrichtungen.
        /// </summary>
        public void NormalizeRoute()
        {
            OrthogonalRouter.Simplify(_points);
            UpdateOrientationsFromPoints();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Points)));
        }

        /// <summary>
        /// Bereinigt nach dem Verschieben überflüssige kollineare oder deckungsgleiche Stützpunkte.
        /// </summary>
        public void EndSubSegmentDrag()
        {
            NormalizeRoute();
        }

        private List<Point> BuildOrthogonalPoints(Point start, Point end)
        {
            return OrthogonalRouter.Build(start, end, _startOrientation, _endOrientation);
        }

        private void UpdateOrientationsFromPoints()
        {
            _startOrientation = OrthogonalRouter.GetEndOrientation(_points, fromEnd: false) ?? _startOrientation;
            _endOrientation = OrthogonalRouter.GetEndOrientation(_points, fromEnd: true) ?? _endOrientation;
        }

        private static Point ProjectPointToLineSegment(Point p, Point a, Point b)
        {
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double lenSq = dx * dx + dy * dy;

            if (lenSq == 0)
                return a;

            double t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lenSq;
            t = Math.Clamp(t, 0.0, 1.0);
            return new Point(a.X + t * dx, a.Y + t * dy);
        }

        private void OnEndpointChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(NetNode.Position))
                return;

            Point newStart = NodeA.Position;
            Point newEnd = NodeB.Position;

            if (!_hasCustomRoute)
            {
                _points = BuildOrthogonalPoints(newStart, newEnd);
            }
            else if (_points.Count == 2)
            {
                if (Math.Abs(newStart.X - newEnd.X) >= 0.5 && Math.Abs(newStart.Y - newEnd.Y) >= 0.5)
                {
                    _points = BuildOrthogonalPoints(newStart, newEnd);
                    _hasCustomRoute = false;
                }
                else
                {
                    _points[0] = newStart;
                    _points[1] = newEnd;
                }
            }
            else
            {
                bool firstIsHorizontal = _startOrientation == LegOrientation.Horizontal;
                bool lastIsHorizontal = _endOrientation == LegOrientation.Horizontal;

                _points[0] = newStart;
                _points[1] = firstIsHorizontal
                    ? new Point(_points[1].X, newStart.Y)
                    : new Point(newStart.X, _points[1].Y);

                _points[^1] = newEnd;
                _points[^2] = lastIsHorizontal
                    ? new Point(_points[^2].X, newEnd.Y)
                    : new Point(newEnd.X, _points[^2].Y);
            }

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Points)));
        }

        public void Dispose()
        {
            NodeA.PropertyChanged -= OnEndpointChanged;
            NodeB.PropertyChanged -= OnEndpointChanged;
        }
    }
}
