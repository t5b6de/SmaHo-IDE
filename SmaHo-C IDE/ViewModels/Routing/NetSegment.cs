using SmaHo_C_IDE.Helper;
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
        public event PropertyChangedEventHandler? PropertyChanged;

        public NetNode NodeA { get; }
        public NetNode NodeB { get; }

        /// <summary>
        /// Alter der Leitung: Je größer, desto später gezeichnet. Bestimmt nur, welche an einer Kreuzung den Bogen bekommt.
        /// </summary>
        public int DrawOrder { get; }

        private readonly DrawingGrid _grid;
        private List<Point> _points;
        private bool _hasCustomRoute;
        private LegOrientation _startOrientation = LegOrientation.Horizontal;
        private LegOrientation _endOrientation = LegOrientation.Horizontal;

        /// <summary>Linienführung zu Beginn eines starren Verschiebens; null, wenn keines läuft.</summary>
        private List<Point>? _rigidMoveStart;
        private List<Point> _rigidMoveStartSplits = [];

        /// <summary>
        /// Teilungsstellen. Als Stützpunkt vorhanden sind nur die, an denen die Leitung gerade weiterläuft; die übrigen
        /// gelten bis zum Ende eines Verschiebens (<see cref="CompleteMove"/>), falls es an den Ausgangspunkt zurückkehrt.
        /// </summary>
        private List<Point> _splits = [];

        private bool _isLegDragged;

        /// <summary>
        /// Teilungsstellen auf den Nachbarn der gezogenen Teillinie. Schiebt diese sich darüber hinweg, wandern sie mit,
        /// damit kein Stück der Leitung doppelt liegt.
        /// </summary>
        private readonly List<(int Index, Point Original, int FarIndex)> _passableSplits = [];

        public IReadOnlyList<Point> Points => _points;

        /// <summary>Stellen, an denen der Benutzer ein gerades Stück geteilt hat.</summary>
        public IReadOnlyList<Point> Splits => _splits;

        /// <summary>Ausrichtung der Teillinie an <see cref="NodeA"/>.</summary>
        public LegOrientation StartOrientation => _startOrientation;

        /// <summary>Ausrichtung der Teillinie an <see cref="NodeB"/>.</summary>
        public LegOrientation EndOrientation => _endOrientation;

        /// <summary>
        /// Erstellt ein Segment mit vorgegebener Linienführung (z. B. vom Router oder beim Teilen/Zusammenfügen
        /// bestehender Leitungen, damit die sichtbare Geometrie erhalten bleibt).
        /// Die Ausrichtungen an den Enden werden aus der Linienführung abgeleitet und bei späteren
        /// Knotenbewegungen beibehalten.
        /// </summary>
        /// <param name="splits">Teilungsstellen; es zählen nur die, die als Zwischenpunkte in <paramref name="points"/> stehen.</param>
        public NetSegment(NetNode nodeA, NetNode nodeB, IReadOnlyList<Point> points, DrawingGrid grid, int drawOrder, IEnumerable<Point>? splits = null)
        {
            _grid = grid;
            DrawOrder = drawOrder;
            NodeA = nodeA;
            NodeB = nodeB;

            _points = points.Count >= 2 ? [.. points] : [nodeA.Position, nodeB.Position];
            _points[0] = nodeA.Position;
            _points[^1] = nodeB.Position;
            _splits = splits?.ToList() ?? [];
            SimplifyRoute();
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
        /// Teilt eine Teillinie an einem Punkt darauf in zwei Stücke, die sich danach getrennt verschieben lassen.
        /// Der sichtbare Verlauf bleibt gleich.
        /// </summary>
        public void SplitLeg(int legIndex, Point point)
        {
            if (!OrthogonalRouter.IsStrictlyBetween(_points[legIndex], point, _points[legIndex + 1]))
                throw new ArgumentException("Der Punkt liegt nicht auf der Teillinie.", nameof(point));

            _points.Insert(legIndex + 1, point);
            _splits.Add(point);
            _hasCustomRoute = true;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Points)));
        }

        /// <summary>True, wenn der Stützpunkt eine Teilungsstelle ist, also zwei Stücke derselben Geraden trennt.</summary>
        public bool IsSplit(int pointIndex) =>
            pointIndex > 0 && pointIndex < _points.Count - 1
            && OrthogonalRouter.IsStrictlyBetween(_points[pointIndex - 1], _points[pointIndex], _points[pointIndex + 1])
            && OrthogonalRouter.ContainsPoint(_splits, _points[pointIndex]);

        /// <summary>Bereinigt die Linienführung und vergisst Teilungsstellen, an denen die Leitung nicht mehr gerade verläuft.</summary>
        private void SimplifyRoute()
        {
            OrthogonalRouter.Simplify(_points, _splits);
            if (_splits.Count > 0)
                _splits = Enumerable.Range(0, _points.Count).Where(IsSplit).Select(i => _points[i]).ToList();
        }

        /// <summary>Schließt das Verschieben angrenzender Knoten ab: Der erreichte Verlauf gilt, wie er auch gespeichert würde.</summary>
        public void CompleteMove()
        {
            if (_splits.Count > 0)
                NormalizeRoute();
        }

        /// <summary>
        /// Bereitet das Verschieben einer orthogonalen Teillinie vor (fügt an den Enden der Leitung und an Teilungsstellen
        /// Knickpunkte ein) und gibt den aktiven inneren Segment-Index sowie die Bewegungsrichtung zurück.
        /// </summary>
        public (int ActiveIndex, bool IsHorizontal) BeginSubSegmentDrag(int subSegmentIndex)
        {
            if (subSegmentIndex < 0 || subSegmentIndex >= _points.Count - 1)
                throw new ArgumentOutOfRangeException(nameof(subSegmentIndex));

            _hasCustomRoute = true;
            _isLegDragged = true;

            Point a = _points[subSegmentIndex];
            Point b = _points[subSegmentIndex + 1];
            bool isHorizontal = Math.Abs(a.Y - b.Y) <= Math.Abs(a.X - b.X);

            // Endpunkte und das Nachbarstück einer Teilungsstelle bleiben liegen, dort entsteht beim Ziehen ein Versatz
            bool isFixedAtA = subSegmentIndex == 0 || IsSplit(subSegmentIndex);
            bool isFixedAtB = subSegmentIndex + 1 == _points.Count - 1 || IsSplit(subSegmentIndex + 1);
            if (isFixedAtB)
                _points.Insert(subSegmentIndex + 1, b);
            if (isFixedAtA)
                _points.Insert(subSegmentIndex + 1, a);

            int activeIndex = isFixedAtA ? subSegmentIndex + 1 : subSegmentIndex;
            _passableSplits.Clear();
            if (!isFixedAtA)
                AddPassableSplits(activeIndex, -1);
            if (!isFixedAtB)
                AddPassableSplits(activeIndex + 1, 1);

            return (activeIndex, isHorizontal);
        }

        private void AddPassableSplits(int cornerIndex, int step)
        {
            int far = cornerIndex + step;
            while (IsSplit(far))
                far += step;

            for (int i = cornerIndex + step; i != far; i += step)
                _passableSplits.Add((i, _points[i], far));
        }

        /// <summary>
        /// Koordinaten (Y bei waagerechter, X bei senkrechter Teillinie), auf denen die aktive Teillinie einrasten soll:
        /// die parallelen Nachbar-Teillinien (ein Versatz verschwindet, beide werden zu einer Linie) und die Achsen
        /// feststehender Endpunkte. Mitlaufende Endpunkte (verschobene Verbindungspunkte) zählen nicht.
        /// </summary>
        public IEnumerable<double> GetSnapCoordinates(int activeIndex, bool isHorizontal, bool startSlides, bool endSlides)
        {
            int last = _points.Count - 1;

            // Der Punkt vor/nach der aktiven Teillinie liegt jeweils auf der übernächsten, also parallelen Teillinie
            foreach (int i in new[] { activeIndex - 1, activeIndex + 2, 0, last })
            {
                if (i < 0 || i > last || (i == 0 && startSlides) || (i == last && endSlides))
                    continue;

                yield return isHorizontal ? _points[i].Y : _points[i].X;
            }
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

            foreach (var (index, original, farIndex) in _passableSplits)
            {
                Point corner = isHorizontal ? new Point(original.X, coordinate) : new Point(coordinate, original.Y);
                _points[index] = OrthogonalRouter.IsStrictlyBetween(corner, original, _points[farIndex]) ? original : corner;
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
            SimplifyRoute();
            UpdateOrientationsFromPoints();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Points)));
        }

        /// <summary>
        /// Bereinigt nach dem Verschieben überflüssige kollineare oder deckungsgleiche Stützpunkte. Parallele Stücke, die
        /// jetzt fluchten, werden wieder eins; an der Ausgangsstelle losgelassen, bleibt eine Teilung bestehen.
        /// </summary>
        public void EndSubSegmentDrag()
        {
            _isLegDragged = false;
            _passableSplits.Clear();
            NormalizeRoute();
        }

        /// <summary>
        /// Beginnt das gemeinsame Verschieben mit beiden Endknoten. Bis <see cref="EndRigidMove"/> folgt die Linienführung
        /// nur <see cref="MoveRigidly"/>, weil die Endknoten nacheinander wandern und sie sonst verformen würden.
        /// </summary>
        public void BeginRigidMove()
        {
            _rigidMoveStart = [.. _points];
            _rigidMoveStartSplits = [.. _splits];
        }

        /// <summary>Verschiebt alle Stützpunkte gegenüber dem Beginn; die Endknoten müssen bereits verschoben sein.</summary>
        public void MoveRigidly(Vector offset)
        {
            if (_rigidMoveStart == null)
                throw new InvalidOperationException("Es läuft kein gemeinsames Verschieben.");

            _points = _rigidMoveStart.Select(p => DrawingGrid.Clean(p + offset)).ToList();
            _splits = _rigidMoveStartSplits.Select(p => DrawingGrid.Clean(p + offset)).ToList();
            _points[0] = NodeA.Position;
            _points[^1] = NodeB.Position;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Points)));
        }

        public void EndRigidMove()
        {
            _rigidMoveStart = null;

            // Um weniger als einen Rasterschritt verschoben, kann die Führung von der automatischen abweichen
            _hasCustomRoute |= !OrthogonalRouter.AreEqual(_points, BuildOrthogonalPoints(NodeA.Position, NodeB.Position));
        }

        private List<Point> BuildOrthogonalPoints(Point start, Point end)
        {
            return OrthogonalRouter.Build(start, end, _startOrientation, _endOrientation, _grid);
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
            if (e.PropertyName != nameof(NetNode.Position) || _rigidMoveStart != null)
                return;

            if (_splits.Count == 0 || _isLegDragged)
                FollowEndpoints();
            else
                FollowEndpointsKeepingSplits(isEndMoved: ReferenceEquals(sender, NodeB));

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Points)));
        }

        private void FollowEndpoints()
        {
            Point newStart = NodeA.Position;
            Point newEnd = NodeB.Position;

            if (!_hasCustomRoute)
            {
                _points = BuildOrthogonalPoints(newStart, newEnd);
            }
            else if (_points.Count == 2)
            {
                if (Math.Abs(newStart.X - newEnd.X) >= OrthogonalRouter.Epsilon && Math.Abs(newStart.Y - newEnd.Y) >= OrthogonalRouter.Epsilon)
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
        }

        /// <summary>
        /// Führt die Leitung wie ohne Teilungsstellen nach und setzt diese wieder ein. Eine durchgehend gerade Leitung
        /// bekommt den nötigen Versatz an der Teilungsstelle neben dem bewegten Ende.
        /// </summary>
        private void FollowEndpointsKeepingSplits(bool isEndMoved)
        {
            _points = Enumerable.Range(0, _points.Count).Where(i => !IsSplit(i)).Select(i => _points[i]).ToList();
            if (_points.Count == 2)
            {
                if (!TryOffsetAtSplit(isEndMoved))
                    FollowEndpoints();
            }
            else
            {
                Point oldStart = _points[0], oldFirst = _points[1];
                Point oldLast = _points[^2], oldEnd = _points[^1];
                FollowEndpoints();
                ShiftSplits(oldFirst, oldStart, _points[0]);
                ShiftSplits(oldLast, oldEnd, _points[^1]);
            }

            var route = new List<Point> { _points[0] };
            for (int i = 0; i < _points.Count - 1; i++)
            {
                Point a = _points[i], b = _points[i + 1];
                route.AddRange(_splits.Where(p => OrthogonalRouter.IsStrictlyBetween(a, p, b)).OrderBy(p => (p - a).Length));
                route.Add(b);
            }

            _points = route;
        }

        private bool TryOffsetAtSplit(bool isEndMoved)
        {
            Point start = NodeA.Position, end = NodeB.Position;
            bool isHorizontal = _startOrientation == LegOrientation.Horizontal;

            // Das ruhende Ende gibt vor, wo die Leitung bisher verlief
            Point rest = isEndMoved ? start : end;
            var candidates = _splits
                .Where(p => isHorizontal
                    ? OrthogonalRouter.IsStrictlyBetween(new Point(start.X, rest.Y), p, new Point(end.X, rest.Y))
                    : OrthogonalRouter.IsStrictlyBetween(new Point(rest.X, start.Y), p, new Point(rest.X, end.Y)))
                .OrderByDescending(p => (p - rest).Length)
                .ToList();
            bool isAligned = isHorizontal ? Math.Abs(start.Y - end.Y) < OrthogonalRouter.Epsilon : Math.Abs(start.X - end.X) < OrthogonalRouter.Epsilon;
            if (candidates.Count == 0 || isAligned)
                return false;

            Point split = candidates[0];
            _points = isHorizontal
                ? [start, new Point(split.X, start.Y), new Point(split.X, end.Y), end]
                : [start, new Point(start.X, split.Y), new Point(end.X, split.Y), end];
            _hasCustomRoute = true;
            return true;
        }

        /// <summary>Verschiebt die Teilungsstellen auf der Teillinie an einem Ende quer zu ihr mit.</summary>
        private void ShiftSplits(Point corner, Point oldEnd, Point newEnd)
        {
            bool isHorizontal = Math.Abs(corner.Y - oldEnd.Y) < OrthogonalRouter.Epsilon && Math.Abs(corner.X - oldEnd.X) >= OrthogonalRouter.Epsilon;
            for (int i = 0; i < _splits.Count; i++)
            {
                // Auch solche, über die sich das Ende gerade hinweggeschoben hat
                Point p = _splits[i];
                bool isOnLeg = isHorizontal
                    ? Math.Abs(p.Y - corner.Y) < OrthogonalRouter.Epsilon && (p.X - corner.X) * (oldEnd.X - corner.X) > 0
                    : Math.Abs(p.X - corner.X) < OrthogonalRouter.Epsilon && (p.Y - corner.Y) * (oldEnd.Y - corner.Y) > 0;
                if (isOnLeg)
                    _splits[i] = isHorizontal ? new Point(p.X, newEnd.Y) : new Point(newEnd.X, p.Y);
            }
        }

        public void Dispose()
        {
            NodeA.PropertyChanged -= OnEndpointChanged;
            NodeB.PropertyChanged -= OnEndpointChanged;
        }
    }
}
