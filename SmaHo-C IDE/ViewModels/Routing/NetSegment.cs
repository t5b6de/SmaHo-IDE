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

        public IReadOnlyList<Point> Points => _points;

        public NetSegment(NetNode nodeA, NetNode nodeB)
        {
            NodeA = nodeA;
            NodeB = nodeB;
            _points = BuildOrthogonalPoints(NodeA.Position, NodeB.Position);

            NodeA.PropertyChanged += OnEndpointChanged;
            NodeB.PropertyChanged += OnEndpointChanged;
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
            if (activeIndex <= 0 || activeIndex >= _points.Count - 2)
                return;

            Point pA = _points[activeIndex];
            Point pB = _points[activeIndex + 1];

            if (isHorizontal)
            {
                double newY = SnapCoordinate(targetPoint.Y, _points[0].Y, _points[^1].Y);
                _points[activeIndex] = new Point(pA.X, newY);
                _points[activeIndex + 1] = new Point(pB.X, newY);
            }
            else
            {
                double newX = SnapCoordinate(targetPoint.X, _points[0].X, _points[^1].X);
                _points[activeIndex] = new Point(newX, pA.Y);
                _points[activeIndex + 1] = new Point(newX, pB.Y);
            }

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Points)));
        }

        /// <summary>
        /// Bereinigt nach dem Verschieben überflüssige kollineare oder deckungsgleiche Stützpunkte.
        /// </summary>
        public void EndSubSegmentDrag()
        {
            SimplifyOrthogonalPoints();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Points)));
        }

        private void SimplifyOrthogonalPoints()
        {
            if (_points.Count <= 2)
                return;

            // Deckungsgleiche Punkte zusammenfassen (Endpunkte bleiben erhalten)
            for (int i = _points.Count - 2; i >= 1; i--)
            {
                if ((_points[i] - _points[i + 1]).Length < 1.0 || (_points[i] - _points[i - 1]).Length < 1.0)
                {
                    _points.RemoveAt(i);
                }
            }

            // Kollineare Zwischenpunkte entfernen
            bool removed;
            do
            {
                removed = false;
                for (int i = 1; i < _points.Count - 1; i++)
                {
                    Point prev = _points[i - 1];
                    Point curr = _points[i];
                    Point next = _points[i + 1];

                    bool sameX = Math.Abs(prev.X - curr.X) < 0.5 && Math.Abs(curr.X - next.X) < 0.5;
                    bool sameY = Math.Abs(prev.Y - curr.Y) < 0.5 && Math.Abs(curr.Y - next.Y) < 0.5;

                    if (sameX || sameY)
                    {
                        _points.RemoveAt(i);
                        removed = true;
                        break;
                    }
                }
            } while (removed && _points.Count > 2);
        }

        private static double SnapCoordinate(double value, double refA, double refB)
        {
            if (Math.Abs(value - refA) <= SnapAlignmentTolerance)
                return refA;
            if (Math.Abs(value - refB) <= SnapAlignmentTolerance)
                return refB;
            return value;
        }

        private static List<Point> BuildOrthogonalPoints(Point start, Point end)
        {
            if (Math.Abs(start.X - end.X) < 0.5 || Math.Abs(start.Y - end.Y) < 0.5)
            {
                return [start, end];
            }

            double midX = start.X + (end.X - start.X) / 2.0;
            return
            [
                start,
                new Point(midX, start.Y),
                new Point(midX, end.Y),
                end
            ];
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
                bool firstIsHorizontal = Math.Abs(_points[0].Y - _points[1].Y) <= Math.Abs(_points[0].X - _points[1].X);
                bool lastIsHorizontal = Math.Abs(_points[^1].Y - _points[^2].Y) <= Math.Abs(_points[^1].X - _points[^2].X);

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
