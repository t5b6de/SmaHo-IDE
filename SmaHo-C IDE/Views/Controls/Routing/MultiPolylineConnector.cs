using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.ViewModels.Routing;
using SmaHo_C_IDE.Views.Coloring;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SmaHo_C_IDE.Views.Controls.Routing
{
    /// <summary>
    /// Repräsentiert ein zusammenhängendes elektrisches Netz (Graph aus Pin-/Verzweigungsknoten und Leitungssegmenten)
    /// auf einem <see cref="Canvas"/>. Ein Netz darf maximal einen Ausgang (Treiber) und beliebig viele Eingänge besitzen.
    /// </summary>
    public class MultiPolylineConnector : IDisposable
    {
        private static readonly DoubleCollection UndrivenDashArray = (DoubleCollection)new DoubleCollection([5, 3]).GetAsFrozen();

        private readonly Canvas _canvas;
        private readonly DrawingGrid _grid;
        private readonly CrossingMarkers _crossings;
        private readonly HashSet<NetNode> _nodes = [];
        private readonly List<NetSegment> _segments = [];
        private readonly Dictionary<NetSegment, WireLine> _segmentLines = [];
        private readonly Dictionary<JunctionNetNode, Ellipse> _junctionDots = [];
        private readonly Dictionary<JunctionNetNode, System.ComponentModel.PropertyChangedEventHandler> _junctionHandlers = [];

        public IReadOnlyCollection<NetNode> Nodes => _nodes;
        public IReadOnlyList<NetSegment> Segments => _segments;

        /// <summary>Gezeichnete Leitungen in der Reihenfolge von <see cref="Segments"/>.</summary>
        public IEnumerable<WireLine> Lines => _segments.Select(s => _segmentLines[s]);

        public IReadOnlyList<PinNetNode> OutputPins => _nodes.OfType<PinNetNode>().Where(p => p.IsOutput).ToList();
        public IReadOnlyList<PinNetNode> InputPins => _nodes.OfType<PinNetNode>().Where(p => !p.IsOutput).ToList();

        public PinNetNode? DriverPin => OutputPins.FirstOrDefault();
        public bool IsDriven => OutputPins.Count == 1;
        public bool HasFeedbackCycle { get; set; }

        public MultiPolylineConnector(Canvas canvas, DrawingGrid grid, CrossingMarkers crossings)
        {
            _canvas = canvas;
            _grid = grid;
            _crossings = crossings;
        }

        public void AddNode(NetNode node)
        {
            if (_nodes.Add(node) && node is JunctionNetNode junction)
            {
                AttachJunctionVisual(junction);
            }
        }

        public void AddSegment(NetSegment segment)
        {
            AddSegmentWithoutRefresh(segment);
            RefreshVisuals();
        }

        /// <summary>Für viele Segmente nacheinander, deren Darstellung erst am Ende mit <see cref="RefreshVisuals"/> stimmen muss.</summary>
        public void AddSegmentWithoutRefresh(NetSegment segment)
        {
            if (!_nodes.Contains(segment.NodeA))
                AddNode(segment.NodeA);
            if (!_nodes.Contains(segment.NodeB))
                AddNode(segment.NodeB);

            if (_segments.Contains(segment))
                return;

            _segments.Add(segment);
            AttachSegmentVisual(segment);
        }

        public void RefreshVisuals()
        {
            UpdateJunctionVisibility();
            UpdateVisualStyle();
        }

        public void RemoveSegment(NetSegment segment)
        {
            if (!_segments.Remove(segment))
                return;

            DetachSegmentVisual(segment);
            segment.Dispose();
            UpdateJunctionVisibility();
        }

        public bool HasDirectSegment(NetNode a, NetNode b)
        {
            return _segments.Any(s =>
                (ReferenceEquals(s.NodeA, a) && ReferenceEquals(s.NodeB, b)) ||
                (ReferenceEquals(s.NodeA, b) && ReferenceEquals(s.NodeB, a)));
        }

        public List<NetSegment> GetIncidentSegments(NetNode node)
        {
            return _segments.Where(s => s.Connects(node)).ToList();
        }

        /// <summary>
        /// Teilt ein bestehendes Leitungssegment an der angegebenen Position durch Einfügen eines Verzweigungsknotens.
        /// </summary>
        public JunctionNetNode SplitSegment(NetSegment segment, Point position)
        {
            var nodeA = segment.NodeA;
            var nodeB = segment.NodeB;

            // Linienführung exakt am Trennpunkt aufteilen, damit die bestehende Leitung ihre Form behält
            var (firstPoints, secondPoints) = segment.SplitPointsAt(position);
            var junction = new JunctionNetNode(firstPoints[^1])
            {
                ReplacesSplit = OrthogonalRouter.ContainsPoint(segment.Splits, firstPoints[^1])
            };

            RemoveSegment(segment);

            AddNode(junction);
            AddSegment(new NetSegment(nodeA, junction, firstPoints, _grid, segment.DrawOrder, segment.Splits));
            AddSegment(new NetSegment(junction, nodeB, secondPoints, _grid, segment.DrawOrder, segment.Splits));

            return junction;
        }

        /// <summary>
        /// Bereinigt überflüssige Verzweigungspunkte (Grad 0, Grad 1 oder Grad 2) nach dem Entfernen von Leitungen.
        /// </summary>
        public void PruneJunctions()
        {
            bool changed;
            do
            {
                changed = false;
                var junctions = _nodes.OfType<JunctionNetNode>().ToList();

                foreach (var junction in junctions)
                {
                    var incident = GetIncidentSegments(junction);

                    if (incident.Count == 0)
                    {
                        RemoveNodeInternal(junction, dispose: true);
                        changed = true;
                    }
                    else if (incident.Count == 1)
                    {
                        RemoveSegment(incident[0]);
                        RemoveNodeInternal(junction, dispose: true);
                        changed = true;
                    }
                    else if (incident.Count == 2)
                    {
                        var seg1 = incident[0];
                        var seg2 = incident[1];
                        var neighborA = seg1.GetOther(junction);
                        var neighborB = seg2.GetOther(junction);

                        // Linienführung beider Teilstücke zusammensetzen (Form der Restleitung bleibt erhalten)
                        var mergedPoints = seg1.GetPointsFrom(neighborA);
                        mergedPoints.AddRange(seg2.GetPointsFrom(junction).Skip(1));

                        var splits = seg1.Splits.Concat(seg2.Splits);
                        if (junction.ReplacesSplit)
                            splits = splits.Append(junction.Position);

                        RemoveSegment(seg1);
                        RemoveSegment(seg2);
                        RemoveNodeInternal(junction, dispose: true);

                        if (!ReferenceEquals(neighborA, neighborB) && !HasDirectSegment(neighborA, neighborB))
                        {
                            AddSegment(new NetSegment(neighborA, neighborB, mergedPoints, _grid, Math.Max(seg1.DrawOrder, seg2.DrawOrder), splits));
                        }

                        changed = true;
                    }
                }
            } while (changed);

            foreach (var junction in _nodes.OfType<JunctionNetNode>())
                junction.ReplacesSplit = false;

            UpdateJunctionVisibility();
        }

        /// <summary>
        /// Zerlegt das Netz mittels BFS in seine Zusammenhangskomponenten.
        /// Isolierte Knoten ohne Segmente werden entfernt und verworfen.
        /// </summary>
        public List<(List<NetNode> Nodes, List<NetSegment> Segments)> ExtractConnectedComponents()
        {
            var result = new List<(List<NetNode>, List<NetSegment>)>();
            var visited = new HashSet<NetNode>();

            foreach (var start in _nodes)
            {
                if (!visited.Add(start))
                    continue;

                var compNodes = new List<NetNode>();
                var compSegments = new HashSet<NetSegment>();
                var queue = new Queue<NetNode>();
                queue.Enqueue(start);

                while (queue.Count > 0)
                {
                    var current = queue.Dequeue();
                    compNodes.Add(current);

                    foreach (var seg in GetIncidentSegments(current))
                    {
                        compSegments.Add(seg);
                        var other = seg.GetOther(current);
                        if (visited.Add(other))
                        {
                            queue.Enqueue(other);
                        }
                    }
                }

                if (compSegments.Count == 0)
                {
                    start.Dispose();
                    continue;
                }

                result.Add((compNodes, compSegments.ToList()));
            }

            return result;
        }

        /// <summary>
        /// Übernimmt alle Knoten und Segmente eines anderen Netzes (für Netz-Zusammenführung).
        /// </summary>
        public void Absorb(MultiPolylineConnector other)
        {
            var nodes = other._nodes.ToList();
            var segments = other._segments.ToList();

            other.DetachAllVisualsWithoutDisposing();

            foreach (var node in nodes)
                AddNode(node);

            foreach (var seg in segments)
                AddSegmentWithoutRefresh(seg);

            RefreshVisuals();
        }

        /// <summary>
        /// Entfernt die Canvas-Elemente dieses Netzes, ohne die zugrundeliegenden Knoten/Segmente zu verwerfen.
        /// </summary>
        public void DetachAllVisualsWithoutDisposing()
        {
            RemoveAllLines();

            foreach (var (junction, handler) in _junctionHandlers)
                junction.PropertyChanged -= handler;
            _junctionHandlers.Clear();

            foreach (var dot in _junctionDots.Values)
                _canvas.Children.Remove(dot);
            _junctionDots.Clear();

            _segments.Clear();
            _nodes.Clear();
        }

        public void UpdateVisualStyle()
        {
            var (color, dash, tooltip) = GetCurrentStyle();

            foreach (var line in _segmentLines.Values)
            {
                line.SetColor(color);
                line.StrokeDashArray = dash;
                line.StrokeThickness = 2;
                line.ToolTip = tooltip;
                Panel.SetZIndex(line, 1);
            }

            foreach (var dot in _junctionDots.Values)
            {
                dot.SetResourceReference(Shape.FillProperty, color);
                Panel.SetZIndex(dot, 2);
            }
        }

        public void HighlightSegment(NetSegment segment, ResourceKey color)
        {
            if (_segmentLines.TryGetValue(segment, out var line))
            {
                line.SetColor(color);
                line.StrokeThickness = 3;
                Panel.SetZIndex(line, 5);
            }
        }

        public (NetSegment? Segment, double Distance, Point ClosestPoint, int SubSegmentIndex, bool IsHorizontal) FindNearestSegment(Point point)
        {
            NetSegment? bestSeg = null;
            double bestDist = double.MaxValue;
            Point bestPt = default;
            int bestSubIndex = 0;
            bool bestIsHorizontal = true;

            foreach (var seg in _segments)
            {
                var (dist, pt, subIdx, isHoriz) = seg.HitTest(point);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    bestSeg = seg;
                    bestPt = pt;
                    bestSubIndex = subIdx;
                    bestIsHorizontal = isHoriz;
                }
            }

            return (bestSeg, bestDist, bestPt, bestSubIndex, bestIsHorizontal);
        }

        public JunctionNetNode? FindNearestJunction(Point point, double radius)
        {
            JunctionNetNode? best = null;
            double bestDistSq = radius * radius;

            foreach (var junction in _nodes.OfType<JunctionNetNode>())
            {
                double dx = point.X - junction.Position.X;
                double dy = point.Y - junction.Position.Y;
                double distSq = dx * dx + dy * dy;
                if (distSq <= bestDistSq)
                {
                    bestDistSq = distSq;
                    best = junction;
                }
            }

            return best;
        }

        private (ResourceKey Color, DoubleCollection? Dash, string? Tooltip) GetCurrentStyle()
        {
            if (!IsDriven)
            {
                return (SchemeColors.WireUndriven, UndrivenDashArray, "Offenes Teilnetz: noch kein Ausgang angeschlossen.");
            }

            if (HasFeedbackCycle)
            {
                return (SchemeColors.WireFeedback, null, "Warnung: Rückkopplung ohne Speicherglied (Flipflop, Zeitfunktion, MDS) – kann die Logik des Controllers blockieren.");
            }

            return (SchemeColors.WireDriven, null, null);
        }

        private void AttachSegmentVisual(NetSegment segment)
        {
            var line = new WireLine(segment, _crossings.Invalidate)
            {
                StrokeThickness = 2
            };
            line.SetColor(SchemeColors.WireDriven);

            Panel.SetZIndex(line, 1);
            _canvas.Children.Add(line);
            _segmentLines[segment] = line;
            _crossings.Invalidate();
        }

        private void DetachSegmentVisual(NetSegment segment)
        {
            if (_segmentLines.Remove(segment, out var line))
            {
                RemoveLine(line);
                _crossings.Invalidate();
            }
        }

        private void RemoveAllLines()
        {
            foreach (var line in _segmentLines.Values)
                RemoveLine(line);
            _segmentLines.Clear();
            _crossings.Invalidate();
        }

        private void RemoveLine(WireLine line)
        {
            line.Detach();
            _canvas.Children.Remove(line);
        }

        private void AttachJunctionVisual(JunctionNetNode junction)
        {
            var dot = new Ellipse
            {
                Width = 8,
                Height = 8,
                IsHitTestVisible = false
            };

            dot.SetResourceReference(Shape.FillProperty, SchemeColors.WireDriven);
            PositionJunctionDot(dot, junction.Position);
            Panel.SetZIndex(dot, 2);
            _canvas.Children.Add(dot);
            _junctionDots[junction] = dot;

            System.ComponentModel.PropertyChangedEventHandler handler = (_, e) =>
            {
                if (e.PropertyName == nameof(NetNode.Position))
                {
                    PositionJunctionDot(dot, junction.Position);
                }
            };

            junction.PropertyChanged += handler;
            _junctionHandlers[junction] = handler;
        }

        private void UpdateJunctionVisibility()
        {
            var degrees = _segments.SelectMany(s => new[] { s.NodeA, s.NodeB }).CountBy(node => node).ToDictionary();
            foreach (var (junction, dot) in _junctionDots)
                dot.Visibility = degrees.GetValueOrDefault(junction) >= 3 ? Visibility.Visible : Visibility.Collapsed;
        }

        private static void PositionJunctionDot(Ellipse dot, Point position)
        {
            Canvas.SetLeft(dot, position.X - dot.Width / 2.0);
            Canvas.SetTop(dot, position.Y - dot.Height / 2.0);
        }

        private void RemoveNodeInternal(NetNode node, bool dispose)
        {
            _nodes.Remove(node);

            if (node is JunctionNetNode junction)
            {
                if (_junctionHandlers.Remove(junction, out var handler))
                    junction.PropertyChanged -= handler;

                if (_junctionDots.Remove(junction, out var dot))
                    _canvas.Children.Remove(dot);
            }

            if (dispose)
                node.Dispose();
        }

        public void Dispose()
        {
            RemoveAllLines();

            foreach (var (junction, handler) in _junctionHandlers)
                junction.PropertyChanged -= handler;
            _junctionHandlers.Clear();

            foreach (var dot in _junctionDots.Values)
                _canvas.Children.Remove(dot);
            _junctionDots.Clear();

            foreach (var seg in _segments)
                seg.Dispose();
            _segments.Clear();

            foreach (var node in _nodes)
                node.Dispose();
            _nodes.Clear();
        }
    }
}
