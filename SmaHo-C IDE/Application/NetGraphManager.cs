using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Models.Routing;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.ViewModels.Routing;
using SmaHo_C_IDE.Views.Controls.Routing;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SmaHo_C_IDE.Application
{
    public enum StatusSeverity
    {
        Info,
        Warning,
        Error
    }

    /// <summary>Mögliche Teilungsstelle eines geraden Leitungsstücks.</summary>
    /// <param name="Refusal">Grund, warum hier nicht geteilt werden kann; null, wenn es möglich ist.</param>
    public sealed record WireSplit(MultiPolylineConnector Net, NetSegment Segment, int LegIndex, Point Point, bool IsHorizontal, string? Refusal);

    /// <summary>
    /// Verwaltet alle elektrischen Netze einer Zeichenseite (<see cref="EditorPage"/>).
    /// Unterstützt das Zusammenführen und Trennen von Teilnetzen, Verzweigungen sowie die Zyklus-Prüfung
    /// anhand des projektweiten <see cref="GateGraph"/>.
    /// </summary>
    public class NetGraphManager
    {
        /// <summary>Näher an einem Verzweigungspunkt beginnt kein neuer Abzweig, er schließt am vorhandenen an.</summary>
        private const double cMinJunctionDistance = 6.0;

        /// <summary>
        /// Mindestlänge jedes Stücks nach dem Teilen (2,5 mm). Kürzere ließen sich kaum noch einzeln greifen und lägen
        /// zu dicht an Pins und Verbindungspunkten.
        /// </summary>
        public const double MinSplitLength = 10.0;

        private readonly Canvas _canvas;
        private readonly DrawingGrid _grid;
        private readonly Func<GateGraph> _getProjectGraph;
        private readonly List<MultiPolylineConnector> _nets = [];
        private readonly Dictionary<(LogicGateBaseViewModel Gate, int AnchorIndex), MultiPolylineConnector> _pinOwnership = [];

        public IReadOnlyList<MultiPolylineConnector> Nets => _nets;
        /// <summary>Wird bei jedem Zugriff neu abgeleitet, weil sich die ID eines Ein-/Ausgangs auch ohne Änderung am Netz ändern kann.</summary>
        public IReadOnlyList<GateConnectionModel> LogicalConnections => (
            from net in _nets
            where net.DriverPin != null
            from input in net.InputPins
            select new GateConnectionModel
            {
                FromGateId = net.DriverPin!.Gate.Model.Id,
                FromIndex = net.DriverPin.AnchorIndex,
                ToGateId = input.Gate.Model.Id,
                ToIndex = input.AnchorIndex
            }).ToList();

        public int FeedbackCycleNetCount { get; private set; }

        private (MultiPolylineConnector Net, NetSegment Segment)? _highlightedSegment;
        private readonly WireSelectionHighlight _selectionHighlight = new();
        private readonly CrossingMarkers _crossings;

        /// <summary>Höchstes vergebenes <see cref="NetSegment.DrawOrder"/>.</summary>
        private int _lastDrawOrder;

        public NetGraphManager(Canvas canvas, DrawingGrid grid, Func<GateGraph> getProjectGraph)
        {
            _canvas = canvas;
            _grid = grid;
            _getProjectGraph = getProjectGraph;
            _canvas.Children.Add(_selectionHighlight);
            _crossings = new CrossingMarkers(_nets);
        }

        public bool CanConnect(
            PreConnectedEndpoint? start,
            PreConnectedEndpoint? end,
            out bool hasFeedbackWarning,
            out string message)
        {
            hasFeedbackWarning = false;

            if (start == null || end == null)
            {
                message = "Bitte gültigen Pin oder bestehende Leitung wählen.";
                return false;
            }

            if (IsSameTarget(start, end))
            {
                message = "Start- und Zielpunkt sind identisch.";
                return false;
            }

            var netA = ResolveNet(start);
            var netB = ResolveNet(end);

            if (netA != null && ReferenceEquals(netA, netB))
            {
                message = "Beide Punkte gehören bereits zum selben Netz.";
                return false;
            }

            int outputCount = CountOutputs(netA, start) + CountOutputs(netB, end);
            if (outputCount > 1)
            {
                message = "Kurzschluss: Ein Netz darf maximal einen Ausgang besitzen.";
                return false;
            }

            int inputCount = CountInputs(netA, start) + CountInputs(netB, end);
            if (inputCount > MultiPolylineConnector.MaxOutputUsage)
            {
                message = $"Maximale Anzahl von {MultiPolylineConnector.MaxOutputUsage} Eingängen pro Netz überschritten.";
                return false;
            }

            hasFeedbackWarning = WouldCreateCycle(start, netA, end, netB);
            message = hasFeedbackWarning
                ? "Warnung: Rückkopplung ohne Speicherglied – kann die Logik des Controllers blockieren."
                : "Gültige Verbindung.";
            return true;
        }

        /// <summary>
        /// Verbindet zwei Anschlusspunkte mit genau der Linienführung, die zuvor als Vorschau zu sehen war
        /// (<see cref="PreviewRoute"/> oder selbst gezeichnet).
        /// </summary>
        public bool TryConnect(
            PreConnectedEndpoint start,
            PreConnectedEndpoint end,
            IReadOnlyList<Point> route,
            out string statusMessage,
            out StatusSeverity severity)
        {
            if (!CanConnect(start, end, out bool hasFeedbackWarning, out string reason))
            {
                statusMessage = reason;
                severity = StatusSeverity.Error;
                return false;
            }

            ClearSegmentHighlight();

            var (netA, nodeA) = MaterializeNode(start);
            var (netB, nodeB) = MaterializeNode(end);

            MultiPolylineConnector targetNet;

            if (netA != null && netB != null)
            {
                // Zwei bestehende Teilnetze zusammenführen
                targetNet = netA;
                targetNet.Absorb(netB);
                _nets.Remove(netB);
            }
            else if (netA != null)
            {
                targetNet = netA;
                targetNet.AddNode(nodeB);
            }
            else if (netB != null)
            {
                targetNet = netB;
                targetNet.AddNode(nodeA);
            }
            else
            {
                targetNet = new MultiPolylineConnector(_canvas, _grid, _crossings);
                _nets.Add(targetNet);
                targetNet.AddNode(nodeA);
                targetNet.AddNode(nodeB);
            }

            AddRoutedSegment(targetNet, nodeA, nodeB, route);
            RebuildOwnership();

            if (hasFeedbackWarning)
            {
                statusMessage = "Verbunden (Warnung: Rückkopplung ohne Speicherglied – kann die Logik des Controllers blockieren).";
                severity = StatusSeverity.Warning;
            }
            else if (!targetNet.IsDriven)
            {
                statusMessage = "Teilnetz ohne Ausgang erstellt (gestrichelt) – Ausgang später anschließen.";
                severity = StatusSeverity.Info;
            }
            else
            {
                statusMessage = "Netz verbunden.";
                severity = StatusSeverity.Info;
            }

            return true;
        }

        /// <summary>
        /// Entfernt ein einzelnes Leitungssegment und spaltet das Netz bei Bedarf in Teilnetze auf.
        /// </summary>
        public void RemoveSegment(MultiPolylineConnector net, NetSegment segment)
        {
            ClearSegmentHighlight();
            net.RemoveSegment(segment);
            FinalizeNetAfterRemoval(net);
            RebuildOwnership();
        }

        /// <summary>
        /// Entfernt alle Leitungssegmente gelöschter Gatter und teilt betroffene Netze sauber auf.
        /// </summary>
        public void RemoveGates(IReadOnlySet<LogicGateBaseViewModel> gates)
        {
            ClearSegmentHighlight();

            foreach (var net in _nets.ToList())
            {
                var gatePins = net.Nodes.OfType<PinNetNode>().Where(p => gates.Contains(p.Gate)).ToList();
                if (gatePins.Count == 0)
                    continue;

                foreach (var segment in gatePins.SelectMany(net.GetIncidentSegments).Distinct().ToList())
                    net.RemoveSegment(segment);

                FinalizeNetAfterRemoval(net);
            }

            RebuildOwnership();
        }

        /// <summary>
        /// Ermittelt die Leitungen zwischen den Pins der angegebenen Gatter. Führt ein Netz auch zu anderen Gattern,
        /// gehören nur die Teilstücke dazu, die auf dem Weg zwischen zwei Pins der Gruppe liegen.
        /// </summary>
        public InnerWires FindInnerWires(IReadOnlySet<LogicGateBaseViewModel> gates)
        {
            var segments = new HashSet<NetSegment>();
            var junctions = new HashSet<JunctionNetNode>();
            foreach (var net in _nets)
            {
                if (net.Nodes.OfType<PinNetNode>().Count(p => gates.Contains(p.Gate)) >= 2)
                    CollectInnerWires(net, gates, segments, junctions);
            }

            return new InnerWires(segments, junctions);
        }

        private static void CollectInnerWires(
            MultiPolylineConnector net,
            IReadOnlySet<LogicGateBaseViewModel> gates,
            HashSet<NetSegment> segments,
            HashSet<JunctionNetNode> junctions)
        {
            bool IsOutside(NetNode node) => node is PinNetNode pin && !gates.Contains(pin.Gate);

            var inner = net.Segments.Where(s => !IsOutside(s.NodeA) && !IsOutside(s.NodeB)).ToHashSet();
            var bySegmentEnd = inner
                .SelectMany(s => new[] { (Node: s.NodeA, Segment: s), (Node: s.NodeB, Segment: s) })
                .ToLookup(e => e.Node, e => e.Segment);

            // Verzweigungspunkte, die nur noch an einer Leitung hängen, führen nach außen: von dort aus abbauen
            var openEnds = new Queue<NetNode>(bySegmentEnd.Select(g => g.Key));
            while (openEnds.TryDequeue(out var node))
            {
                if (node is not JunctionNetNode)
                    continue;

                var remaining = bySegmentEnd[node].Where(inner.Contains).ToList();
                if (remaining.Count != 1)
                    continue;

                inner.Remove(remaining[0]);
                openEnds.Enqueue(remaining[0].GetOther(node));
            }

            segments.UnionWith(inner);
            junctions.UnionWith(inner.SelectMany(s => new[] { s.NodeA, s.NodeB }).OfType<JunctionNetNode>());
        }

        /// <summary>Hebt die ausgewählten Leitungen hervor.</summary>
        public void ShowSelection(InnerWires wires) => _selectionHighlight.Show(wires.Segments);

        /// <summary>Beschreibt alle Netze für das Projektmodell.</summary>
        public List<NetDocument> Export(IReadOnlyDictionary<LogicGateBaseViewModel, int> gateKeys)
        {
            return _nets
                .Select(net => DescribeNet(net.Nodes.OfType<JunctionNetNode>().ToList(), net.Segments.Select(Wire.From), gateKeys))
                .ToList();
        }

        /// <summary>
        /// Beschreibt nur die angegebenen Leitungen. Das Ergebnis entspricht dem, was nach dem Löschen aller übrigen Gatter
        /// übrig bliebe: Abzweige nach außen verschwinden samt ihrem Verzweigungspunkt, getrennte Teile werden eigene Netze.
        /// </summary>
        public List<NetDocument> Export(InnerWires wires, IReadOnlyDictionary<LogicGateBaseViewModel, int> gateKeys)
        {
            var result = new List<NetDocument>();
            foreach (var net in _nets)
            {
                var remaining = net.Segments
                    .Where(wires.Segments.Contains)
                    .Select(Wire.From)
                    .ToList();
                JoinAtPassedJunctions(remaining);

                while (remaining.Count > 0)
                {
                    var nodes = new HashSet<NetNode> { remaining[0].NodeA };
                    while (remaining.Any(w => w.Touches(nodes) && (nodes.Add(w.NodeA) | nodes.Add(w.NodeB))))
                    {
                    }

                    result.Add(DescribeNet(
                        net.Nodes.OfType<JunctionNetNode>().Where(nodes.Contains).ToList(),
                        remaining.Where(w => w.Touches(nodes)).ToList(),
                        gateKeys));
                    remaining.RemoveAll(w => w.Touches(nodes));
                }
            }

            return result;
        }

        private sealed record Wire(NetNode NodeA, NetNode NodeB, IReadOnlyList<Point> Points, IReadOnlyList<Point> Splits)
        {
            public static Wire From(NetSegment segment) => new(segment.NodeA, segment.NodeB, segment.Points, segment.Splits);

            public bool Touches(IReadOnlySet<NetNode> nodes) => nodes.Contains(NodeA) || nodes.Contains(NodeB);

            public NetNode GetOther(NetNode node) => ReferenceEquals(NodeA, node) ? NodeB : NodeA;

            public IEnumerable<Point> GetPointsFrom(NetNode node) => ReferenceEquals(NodeA, node) ? Points : Points.Reverse();
        }

        /// <summary>Fasst Leitungen an Verzweigungspunkten zusammen, von denen nur noch zwei abgehen; die Linienführung bleibt gleich.</summary>
        private static void JoinAtPassedJunctions(List<Wire> wires)
        {
            foreach (var junction in wires.SelectMany(w => new[] { w.NodeA, w.NodeB }).OfType<JunctionNetNode>().Distinct().ToList())
            {
                var ends = wires.Where(w => w.NodeA == junction || w.NodeB == junction).ToList();
                if (ends.Count != 2)
                    continue;

                var start = ends[0].GetOther(junction);
                var end = ends[1].GetOther(junction);
                bool wouldCloseRing = start == end
                    || wires.Any(w => (w.NodeA == start && w.NodeB == end) || (w.NodeA == end && w.NodeB == start));
                if (wouldCloseRing)
                    continue;

                wires[wires.IndexOf(ends[0])] = new Wire(start, end,
                    [.. ends[0].GetPointsFrom(start), .. ends[1].GetPointsFrom(junction).Skip(1)],
                    [.. ends[0].Splits, .. ends[1].Splits]);
                wires.Remove(ends[1]);
            }
        }

        private static NetDocument DescribeNet(
            List<JunctionNetNode> junctions,
            IEnumerable<Wire> wires,
            IReadOnlyDictionary<LogicGateBaseViewModel, int> gateKeys)
        {
            EndpointDocument Describe(NetNode node) => node is PinNetNode pin
                ? new EndpointDocument { Gate = gateKeys[pin.Gate], Pin = pin.AnchorIndex }
                : new EndpointDocument { Junction = junctions.IndexOf((JunctionNetNode)node) };

            return new NetDocument
            {
                Junctions = junctions
                    .Select((j, index) => new JunctionDocument { Key = index, X = DrawingGrid.SnapToResolution(j.Position.X), Y = DrawingGrid.SnapToResolution(j.Position.Y) })
                    .ToList(),
                Segments = wires
                    .Select(w => new SegmentDocument
                    {
                        From = Describe(w.NodeA),
                        To = Describe(w.NodeB),
                        Points = DescribeRoute(w.Points, w.Splits)
                    })
                    .ToList()
            };
        }

        /// <summary>
        /// Linienführung ohne Rundungsreste und ohne überflüssige Zwischenpunkte, wie sie beim Verschieben entstehen.
        /// Teilungsstellen bleiben als Punkte auf der Geraden stehen und werden beim Import daran erkannt.
        /// </summary>
        private static List<PointDocument> DescribeRoute(IReadOnlyList<Point> points, IReadOnlyList<Point> splits)
        {
            var route = points.Select(Round).ToList();
            OrthogonalRouter.Simplify(route, splits.Select(Round).ToList());
            return route.Select(p => new PointDocument(p.X, p.Y)).ToList();

            static Point Round(Point p) => new(DrawingGrid.SnapToResolution(p.X), DrawingGrid.SnapToResolution(p.Y));
        }

        /// <summary>
        /// Rang jeder Leitung nach ihrem Alter, in der Reihenfolge von
        /// <see cref="Export(IReadOnlyDictionary{LogicGateBaseViewModel, int})"/>. Gleiche Stände ergeben denselben Text.
        /// </summary>
        public string DescribeDrawOrder()
        {
            var orders = _nets.SelectMany(n => n.Segments).Select(s => s.DrawOrder).ToList();
            var ranks = orders.Distinct().Order().Select((order, index) => (order, index)).ToDictionary(o => o.order, o => o.index + 1);
            return string.Join(' ', orders.Select(o => ranks[o].ToString(CultureInfo.InvariantCulture)));
        }

        /// <summary>
        /// Baut Netze aus dem Projektmodell auf, zusätzlich zu vorhandenen anderer Gatter. Ihre Leitungen gelten als
        /// später gezeichnet als die vorhandenen, untereinander nach <paramref name="drawOrder"/>.
        /// </summary>
        /// <param name="drawOrder">Aus <see cref="DescribeDrawOrder"/>; leer = in der Reihenfolge der Beschreibung.</param>
        /// <exception cref="InvalidDataException">Die Beschreibung ergibt kein gültiges Netz.</exception>
        public void Import(IEnumerable<NetDocument> documents, IReadOnlyDictionary<int, LogicGateBaseViewModel> gates, string drawOrder = "")
        {
            int newest = _lastDrawOrder;
            var orders = new Queue<int>(drawOrder
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(rank => newest + int.Parse(rank, CultureInfo.InvariantCulture)));
            var usedPins = new HashSet<(LogicGateBaseViewModel, int)>();
            foreach (var document in documents)
                _nets.Add(ImportNet(document, gates, usedPins, orders));

            RebuildOwnership();
        }

        private MultiPolylineConnector ImportNet(
            NetDocument document,
            IReadOnlyDictionary<int, LogicGateBaseViewModel> gates,
            HashSet<(LogicGateBaseViewModel, int)> usedPins,
            Queue<int> drawOrders)
        {
            var net = new MultiPolylineConnector(_canvas, _grid, _crossings);
            var pins = new Dictionary<(int Gate, int Pin), PinNetNode>();
            var junctions = new Dictionary<int, JunctionNetNode>();
            foreach (var junction in document.Junctions)
            {
                // Sofort ins Netz aufnehmen, damit die Reihenfolge beim nächsten Export gleich bleibt
                var node = new JunctionNetNode(new Point(junction.X, junction.Y));
                if (!junctions.TryAdd(junction.Key, node))
                    throw new InvalidDataException("Verzweigungspunkt doppelt vorhanden.");
                net.AddNode(node);
            }

            foreach (var segment in document.Segments)
            {
                NetNode from = Resolve(segment.From);
                NetNode to = Resolve(segment.To);
                if (ReferenceEquals(from, to) || net.HasDirectSegment(from, to))
                    throw new InvalidDataException("Leitung verbindet einen Punkt mit sich selbst oder ist doppelt vorhanden.");

                int drawOrder = drawOrders.TryDequeue(out int known) ? known : _lastDrawOrder + 1;
                _lastDrawOrder = Math.Max(_lastDrawOrder, drawOrder);
                var splits = OrthogonalRouter.FindStraightPoints(segment.Points.Select(p => new Point(p.X, p.Y)).ToList());
                net.AddSegment(new NetSegment(from, to, RestoreRoute(segment.Points, splits, from, to), _grid, drawOrder, splits));
            }

            if (net.OutputPins.Count > 1)
                throw new InvalidDataException("Ein Netz hat mehr als einen Ausgang.");
            if (net.InputPins.Count > MultiPolylineConnector.MaxOutputUsage)
                throw new InvalidDataException($"Ein Netz hat mehr als {MultiPolylineConnector.MaxOutputUsage} Eingänge.");

            var components = net.ExtractConnectedComponents();
            if (components.Count != 1 || components[0].Nodes.Count != net.Nodes.Count)
                throw new InvalidDataException("Ein Netz ist leer oder nicht zusammenhängend.");

            return net;

            NetNode Resolve(EndpointDocument endpoint)
            {
                if (endpoint.Junction is int junctionKey && endpoint.Gate == null && endpoint.Pin == null)
                {
                    return junctions.TryGetValue(junctionKey, out var junction)
                        ? junction
                        : throw new InvalidDataException("Leitung verweist auf einen unbekannten Verzweigungspunkt.");
                }

                if (endpoint.Junction != null || endpoint.Gate is not int gateKey || endpoint.Pin is not int pinIndex
                    || !gates.TryGetValue(gateKey, out var gate) || pinIndex < 0 || pinIndex >= gate.Anchors.Length)
                    throw new InvalidDataException("Leitung verweist auf einen unbekannten Anschluss.");

                if (pins.TryGetValue((gateKey, pinIndex), out var existing))
                    return existing;

                if (!usedPins.Add((gate, pinIndex)))
                    throw new InvalidDataException("Ein Anschluss gehört zu mehreren Netzen.");

                var pin = new PinNetNode(gate, pinIndex, !gate.GetSpecificAnchorFromIndex(pinIndex).isInput);
                pins.Add((gateKey, pinIndex), pin);
                return pin;
            }
        }

        /// <summary>
        /// Übernimmt die gespeicherte Linienführung. Passt sie nicht mehr zu den Anschlüssen (z. B. geänderte
        /// Gattergeometrie), werden die Enden angepasst; eine unbrauchbare Führung wird neu verlegt.
        /// </summary>
        private List<Point> RestoreRoute(List<PointDocument> points, IReadOnlyCollection<Point> splits, NetNode from, NetNode to)
        {
            if (points.Count >= 2)
            {
                var route = FitRouteToNodes(points.Select(p => new Point(p.X, p.Y)).ToList(), from.Position, to.Position, splits);
                bool isOrthogonal = route.Zip(route.Skip(1)).All(leg =>
                    Math.Abs(leg.First.X - leg.Second.X) < OrthogonalRouter.Epsilon
                    || Math.Abs(leg.First.Y - leg.Second.Y) < OrthogonalRouter.Epsilon);
                if (isOrthogonal)
                    return route;
            }

            return OrthogonalRouter.Route(from.Position, GetRouteHint(from), to.Position, GetRouteHint(to), AllWirePoints(), _grid);
        }

        /// <summary>
        /// Sucht das Verbindungsziel unter der Maus. Abzweige auf Leitungen rasten entlang der Leitung ein;
        /// <paramref name="alignWith"/> (letzter Punkt der gezeichneten Leitung) erlaubt auch neben dem Raster
        /// einen geraden Anschluss.
        /// </summary>
        public PreConnectedEndpoint? FindConnectTarget(
            Point pos,
            IEnumerable<LogicGateBaseViewModel> gates,
            double pinRadius,
            double wireRadius,
            Point? alignWith = null)
        {
            // Priorität 1: Pin eines Gatters
            foreach (var gate in gates)
            {
                var gatePos = gate.CurrentPosition;
                var anchors = gate.Anchors;
                for (int i = 0; i < anchors.Length; i++)
                {
                    var anchorPos = gatePos + (Vector)anchors[i];
                    if (IsWithinDistance(pos, anchorPos, pinRadius))
                    {
                        var specific = gate.GetSpecificAnchorFromIndex(i);
                        return new PreConnectedEndpoint
                        {
                            Kind = EndpointKind.Pin,
                            SnapPoint = anchorPos,
                            ViewModel = gate,
                            Index = i,
                            IsOutput = !specific.isInput,
                            Net = _pinOwnership.GetValueOrDefault((gate, i))
                        };
                    }
                }
            }

            // Priorität 2: Bestehender Verzweigungspunkt (Lötpunkt)
            var junctionHit = FindNearestJunction(pos, pinRadius);
            if (junctionHit != null)
            {
                return new PreConnectedEndpoint
                {
                    Kind = EndpointKind.Junction,
                    SnapPoint = junctionHit.Value.Junction.Position,
                    Net = junctionHit.Value.Net,
                    Junction = junctionHit.Value.Junction
                };
            }

            // Priorität 3: Bestehendes Leitungssegment (für T-Abzweigungen)
            var segHit = FindNearestSegment(pos, wireRadius);
            if (segHit != null)
            {
                var segment = segHit.Value.Segment;
                Point snapPoint = SnapAlongLeg(segment, segHit.Value.SubSegmentIndex, segHit.Value.ClosestPoint, alignWith, wireRadius);

                // Stark vergrößert reicht der Fangbereich nicht bis zum Verzweigungspunkt; ein zweiter direkt daneben wäre unbrauchbar
                var nearJunction = new[] { segment.NodeA, segment.NodeB }
                    .OfType<JunctionNetNode>()
                    .FirstOrDefault(j => IsWithinDistance(snapPoint, j.Position, cMinJunctionDistance));

                return new PreConnectedEndpoint
                {
                    Kind = nearJunction != null ? EndpointKind.Junction : EndpointKind.Segment,
                    SnapPoint = nearJunction?.Position ?? snapPoint,
                    Net = segHit.Value.Net,
                    Junction = nearJunction,
                    Segment = nearJunction == null ? segment : null
                };
            }

            return null;
        }

        private Point SnapAlongLeg(NetSegment segment, int legIndex, Point closest, Point? alignWith, double tolerance)
        {
            Point a = segment.Points[legIndex];
            Point b = segment.Points[legIndex + 1];
            bool isHorizontal = Math.Abs(a.Y - b.Y) <= Math.Abs(a.X - b.X);

            double raw = isHorizontal ? closest.X : closest.Y;
            double min = isHorizontal ? Math.Min(a.X, b.X) : Math.Min(a.Y, b.Y);
            double max = isHorizontal ? Math.Max(a.X, b.X) : Math.Max(a.Y, b.Y);
            Point PointAt(double c) => isHorizontal ? new Point(c, a.Y) : new Point(a.X, c);

            double[] guides = alignWith is Point p ? [isHorizontal ? p.X : p.Y] : [];
            double snapped = _grid.Snap(raw, guides, tolerance);

            // Ohne passenden Rasterpunkt auf der Teillinie (oder nur auf dem Pin selbst) bleibt es bei der Mausposition
            if (snapped < min || snapped > max || IsAtPin(segment, PointAt(snapped)))
                snapped = Math.Clamp(DrawingGrid.SnapToResolution(raw), min, max);

            return PointAt(snapped);
        }

        /// <summary>
        /// Sucht die Stelle, an der ein Klick das gerade Leitungsstück unter der Maus teilen würde; null, wenn dort keines liegt.
        /// Sie rastet auf dem Raster ein, sofern dort beide Stücke lang genug bleiben.
        /// </summary>
        public WireSplit? FindSplit(Point pos, double radius)
        {
            if (FindNearestSegment(pos, radius) is not { } hit)
                return null;

            var (net, segment, closest, legIndex, isHorizontal) = hit;
            Point a = segment.Points[legIndex];
            Point b = segment.Points[legIndex + 1];
            double raw = isHorizontal ? closest.X : closest.Y;
            double min = (isHorizontal ? Math.Min(a.X, b.X) : Math.Min(a.Y, b.Y)) + MinSplitLength - OrthogonalRouter.Epsilon;
            double max = (isHorizontal ? Math.Max(a.X, b.X) : Math.Max(a.Y, b.Y)) - MinSplitLength + OrthogonalRouter.Epsilon;

            foreach (double at in new[] { _grid.Snap(raw), DrawingGrid.SnapToResolution(raw) })
            {
                if (at >= min && at <= max)
                    return new WireSplit(net, segment, legIndex, isHorizontal ? new Point(at, a.Y) : new Point(a.X, at), isHorizontal, null);
            }

            bool isAtStart = (closest - a).Length <= (closest - b).Length;
            string refusal = min > max
                ? $"Das Leitungsstück ist zu kurz zum Teilen (mindestens {2 * MinSplitLength / DrawingGrid.UnitsPerMillimeter:0.#} mm)."
                : $"Hier lässt sich die Leitung nicht teilen: zu dicht an {DescribePoint(segment, isAtStart ? legIndex : legIndex + 1)}.";
            return new WireSplit(net, segment, legIndex, closest, isHorizontal, refusal);
        }

        private static string DescribePoint(NetSegment segment, int pointIndex)
        {
            NetNode? node = pointIndex == 0 ? segment.NodeA : pointIndex == segment.Points.Count - 1 ? segment.NodeB : null;
            return node switch
            {
                PinNetNode => "einem Pin",
                JunctionNetNode => "einem Verbindungspunkt",
                _ => segment.IsSplit(pointIndex) ? "einer vorhandenen Teilung" : "einer Ecke"
            };
        }

        /// <summary>Schließt das Verschieben von Gattern oder Verzweigungspunkten für alle Leitungen ab.</summary>
        public void CompleteMove()
        {
            foreach (var segment in _nets.SelectMany(n => n.Segments))
                segment.CompleteMove();
        }

        private static bool IsAtPin(NetSegment segment, Point point)
        {
            return (segment.NodeA is PinNetNode && IsWithinDistance(segment.NodeA.Position, point, OrthogonalRouter.Epsilon))
                || (segment.NodeB is PinNetNode && IsWithinDistance(segment.NodeB.Position, point, OrthogonalRouter.Epsilon));
        }

        public (MultiPolylineConnector Net, NetSegment Segment, Point ClosestPoint, int SubSegmentIndex, bool IsHorizontal)? FindNearestSegment(Point pos, double radius)
        {
            MultiPolylineConnector? bestNet = null;
            NetSegment? bestSeg = null;
            double bestDist = radius;
            Point bestPoint = default;
            int bestSubIndex = 0;
            bool bestIsHorizontal = true;

            foreach (var net in _nets)
            {
                var (seg, dist, pt, subIdx, isHoriz) = net.FindNearestSegment(pos);
                if (seg != null && dist <= bestDist)
                {
                    bestDist = dist;
                    bestNet = net;
                    bestSeg = seg;
                    bestPoint = pt;
                    bestSubIndex = subIdx;
                    bestIsHorizontal = isHoriz;
                }
            }

            return bestNet != null && bestSeg != null
                ? (bestNet, bestSeg, bestPoint, bestSubIndex, bestIsHorizontal)
                : null;
        }

        public (MultiPolylineConnector Net, JunctionNetNode Junction)? FindNearestJunction(Point pos, double radius)
        {
            foreach (var net in _nets)
            {
                var junction = net.FindNearestJunction(pos, radius);
                if (junction != null)
                    return (net, junction);
            }

            return null;
        }

        public void SetSegmentHighlight(MultiPolylineConnector? net, NetSegment? segment, ResourceKey? color)
        {
            if (_highlightedSegment is { Net: var prevNet, Segment: var prevSeg })
            {
                if (ReferenceEquals(prevNet, net) && ReferenceEquals(prevSeg, segment))
                    return;

                prevNet.UpdateVisualStyle();
                _highlightedSegment = null;
            }

            if (net != null && segment != null && color != null)
            {
                net.HighlightSegment(segment, color);
                _highlightedSegment = (net, segment);
            }
        }

        public void ClearSegmentHighlight()
        {
            if (_highlightedSegment is { Net: var prevNet })
            {
                prevNet.UpdateVisualStyle();
                _highlightedSegment = null;
            }
        }

        /// <summary>
        /// Legt die Linienführung für eine Verbindung ohne eigene Ecken automatisch fest.
        /// </summary>
        /// <param name="gates">Alle Gatter der Seite; ihre unbeteiligten Pins werden gemieden.</param>
        public List<Point> PreviewRoute(PreConnectedEndpoint start, Point endPoint, PreConnectedEndpoint? endTarget, IEnumerable<LogicGateBaseViewModel> gates)
        {
            return OrthogonalRouter.Route(
                start.SnapPoint,
                GetRouteHint(start),
                endTarget?.SnapPoint ?? endPoint,
                endTarget != null ? GetRouteHint(endTarget) : RouteEndHint.Free,
                AllWirePoints(),
                _grid,
                FindForeignPins(start, endTarget, gates));
        }

        /// <summary>True, wenn ein senkrechtes Stück der Linienführung dicht an einem unbeteiligten Pin verläuft.</summary>
        public bool IsNearForeignPin(IReadOnlyList<Point> route, PreConnectedEndpoint start, PreConnectedEndpoint? end, IEnumerable<LogicGateBaseViewModel> gates) =>
            OrthogonalRouter.IsNearForeignPin(route, FindForeignPins(start, end, gates));

        /// <summary>Alle Pins außer den beiden Enden und denen, die mit der Leitung ohnehin verbunden sind.</summary>
        private List<ForeignPin> FindForeignPins(PreConnectedEndpoint start, PreConnectedEndpoint? end, IEnumerable<LogicGateBaseViewModel> gates)
        {
            var startNet = ResolveNet(start);
            var endNet = end != null ? ResolveNet(end) : null;
            var result = new List<ForeignPin>();
            foreach (var gate in gates)
            {
                var anchors = gate.Anchors;
                for (int i = 0; i < anchors.Length; i++)
                {
                    if (IsPin(start, gate, i) || (end != null && IsPin(end, gate, i)))
                        continue;

                    if (_pinOwnership.TryGetValue((gate, i), out var net) && (ReferenceEquals(net, startNet) || ReferenceEquals(net, endNet)))
                        continue;

                    var hint = RouteEndHint.ForPin(!gate.GetSpecificAnchorFromIndex(i).isInput);
                    result.Add(new ForeignPin(gate.CurrentPosition + (Vector)anchors[i], hint.PreferredDirectionX));
                }
            }

            return result;

            static bool IsPin(PreConnectedEndpoint endpoint, LogicGateBaseViewModel gate, int index) =>
                endpoint.Kind == EndpointKind.Pin && ReferenceEquals(endpoint.ViewModel, gate) && endpoint.Index == index;
        }

        /// <summary>
        /// Rechtwinkliges Teilstück (max. eine Ecke) für das Zeichnen per Klick vom letzten Eckpunkt zur Maus bzw. zum Ziel.
        /// </summary>
        public List<Point> PreviewElbow(Point from, LegOrientation? preferredFirst, Point to, PreConnectedEndpoint? endTarget)
        {
            return OrthogonalRouter.RouteElbow(
                from,
                preferredFirst,
                endTarget?.SnapPoint ?? to,
                endTarget != null ? GetRouteHint(endTarget) : RouteEndHint.Free,
                AllWirePoints(),
                _grid);
        }

        /// <summary>
        /// Fügt ein neues Segment mit der angegebenen Linienführung zwischen zwei Knoten ein.
        /// Lässt sich eine Überdeckung mit einer bereits am Knoten angeschlossenen Leitung nicht vermeiden
        /// (z. B. zweite Leitung vom selben Pin), wird der Abzweig an den tatsächlichen Trennpunkt verlegt,
        /// sodass dort ein sichtbarer Verbindungspunkt entsteht.
        /// </summary>
        private void AddRoutedSegment(MultiPolylineConnector net, NetNode nodeA, NetNode nodeB, IReadOnlyList<Point> plannedRoute)
        {
            var route = FitRouteToNodes(plannedRoute, nodeA.Position, nodeB.Position);

            (nodeA, route) = ReattachAtDivergence(net, nodeA, route);
            route.Reverse();
            (nodeB, route) = ReattachAtDivergence(net, nodeB, route);
            route.Reverse();

            if (!ReferenceEquals(nodeA, nodeB) && !net.HasDirectSegment(nodeA, nodeB))
            {
                net.AddSegment(new NetSegment(nodeA, nodeB, route, _grid, ++_lastDrawOrder));
            }

            // Ggf. überflüssig gewordene Durchgangs-Knoten (Grad 2) wieder entfernen
            net.PruneJunctions();
        }

        private (NetNode Node, List<Point> Route) ReattachAtDivergence(MultiPolylineConnector net, NetNode node, List<Point> route)
        {
            for (int guard = 0; guard < 32; guard++)
            {
                NetSegment? bestSeg = null;
                double bestShared = OrthogonalRouter.Epsilon;

                foreach (var seg in net.GetIncidentSegments(node))
                {
                    double shared = OrthogonalRouter.SharedPrefixLength(route, seg.GetPointsFrom(node));
                    if (shared > bestShared)
                    {
                        bestShared = shared;
                        bestSeg = seg;
                    }
                }

                if (bestSeg == null)
                    break;

                // Neue Leitung würde vollständig auf der bestehenden liegen -> nichts umzuhängen
                if (bestShared >= OrthogonalRouter.Length(route) - OrthogonalRouter.Epsilon)
                    break;

                var segPoints = bestSeg.GetPointsFrom(node);
                NetNode newNode;
                if (bestShared >= OrthogonalRouter.Length(segPoints) - OrthogonalRouter.Epsilon)
                {
                    newNode = bestSeg.GetOther(node);
                }
                else
                {
                    var splitPoint = OrthogonalRouter.PointAtDistance(segPoints, bestShared);
                    newNode = net.SplitSegment(bestSeg, splitPoint);
                }

                route = OrthogonalRouter.TrimStart(route, bestShared);
                route[0] = newNode.Position;
                node = newNode;
            }

            return (node, route);
        }

        /// <summary>
        /// Setzt Start/Ende einer vorgegebenen Route auf die tatsächlichen Knotenpositionen
        /// (z. B. nach geänderter Gattergeometrie) und hält die Führung dabei orthogonal.
        /// </summary>
        private static List<Point> FitRouteToNodes(IReadOnlyList<Point> plannedRoute, Point start, Point end, IReadOnlyCollection<Point>? splits = null)
        {
            var route = new List<Point>(plannedRoute);
            OrthogonalRouter.Simplify(route, splits);

            ReplaceEndpointOrthogonally(route, start);
            route.Reverse();
            ReplaceEndpointOrthogonally(route, end);
            route.Reverse();

            OrthogonalRouter.Simplify(route, splits);
            return route;
        }

        private static void ReplaceEndpointOrthogonally(List<Point> route, Point newPos)
        {
            if ((route[0] - newPos).Length <= OrthogonalRouter.Epsilon)
            {
                route[0] = newPos;
                return;
            }

            route[0] = newPos;
            Point next = route[1];
            bool orthogonal = Math.Abs(next.X - newPos.X) < OrthogonalRouter.Epsilon
                || Math.Abs(next.Y - newPos.Y) < OrthogonalRouter.Epsilon;
            if (!orthogonal)
                route.Insert(1, new Point(next.X, newPos.Y));
        }

        private IEnumerable<IReadOnlyList<Point>> AllWirePoints()
        {
            return _nets.SelectMany(n => n.Segments).Select(s => s.Points).ToList();
        }

        private static RouteEndHint GetRouteHint(NetNode node)
        {
            return node is PinNetNode pin ? RouteEndHint.ForPin(pin.IsOutput) : RouteEndHint.Free;
        }

        private static RouteEndHint GetRouteHint(PreConnectedEndpoint ep)
        {
            return ep.Kind == EndpointKind.Pin ? RouteEndHint.ForPin(ep.IsOutput) : RouteEndHint.Free;
        }

        private (MultiPolylineConnector? Net, NetNode Node) MaterializeNode(PreConnectedEndpoint ep)
        {
            switch (ep.Kind)
            {
                case EndpointKind.Pin:
                {
                    var key = (ep.ViewModel!, ep.Index);
                    if (_pinOwnership.TryGetValue(key, out var existingNet))
                    {
                        var existingPin = existingNet.Nodes.OfType<PinNetNode>()
                            .First(p => p.Matches(ep.ViewModel!, ep.Index));
                        return (existingNet, existingPin);
                    }

                    return (null, new PinNetNode(ep.ViewModel!, ep.Index, ep.IsOutput));
                }

                case EndpointKind.Junction:
                    return (ep.Net, ep.Junction!);

                case EndpointKind.Segment:
                {
                    var net = ep.Net!;
                    var seg = ep.Segment!;
                    var junction = net.SplitSegment(seg, ep.SnapPoint);
                    return (net, junction);
                }

                default:
                    throw new ArgumentOutOfRangeException(nameof(ep.Kind));
            }
        }

        private void FinalizeNetAfterRemoval(MultiPolylineConnector net)
        {
            net.PruneJunctions();

            var components = net.ExtractConnectedComponents();
            if (components.Count == 0)
            {
                net.DetachAllVisualsWithoutDisposing();
                _nets.Remove(net);
                return;
            }

            if (components.Count == 1)
            {
                // Eventuell isolierte Knoten aus dem Netz-Set bereinigen
                var validNodes = components[0].Nodes.ToHashSet();
                var validSegments = components[0].Segments.ToHashSet();

                net.DetachAllVisualsWithoutDisposing();
                foreach (var n in validNodes)
                    net.AddNode(n);
                foreach (var s in validSegments)
                    net.AddSegment(s);

                return;
            }

            // Netz wurde in 2+ getrennte Teilnetze aufgespalten
            net.DetachAllVisualsWithoutDisposing();
            _nets.Remove(net);

            foreach (var (compNodes, compSegments) in components)
            {
                var splitNet = new MultiPolylineConnector(_canvas, _grid, _crossings);
                foreach (var n in compNodes)
                    splitNet.AddNode(n);
                foreach (var s in compSegments)
                    splitNet.AddSegment(s);

                _nets.Add(splitNet);
            }
        }

        private void RebuildOwnership()
        {
            _pinOwnership.Clear();

            foreach (var net in _nets)
            {
                foreach (var pin in net.Nodes.OfType<PinNetNode>())
                {
                    _pinOwnership[(pin.Gate, pin.AnchorIndex)] = net;
                }
            }
        }

        /// <summary>Trägt die Verbindungen dieser Seite in den projektweiten Graphen ein.</summary>
        public void AddConnectionsTo(GateGraph graph)
        {
            foreach (var net in _nets)
            {
                if (net.DriverPin is not { } driver)
                    continue;

                foreach (var input in net.InputPins)
                    graph.Add(driver.Gate, input.Gate);
            }
        }

        /// <summary>
        /// Kennzeichnet Netze mit Rückkopplung. Muss nach jeder Änderung für alle Seiten laufen,
        /// da sich eine Schleife über Signal-Flaggen auf andere Seiten erstrecken kann.
        /// </summary>
        public void UpdateFeedback(GateGraph projectGraph)
        {
            foreach (var net in _nets)
            {
                net.HasFeedbackCycle = net.DriverPin is { } driver
                    && projectGraph.IsInCycle(driver.Gate, net.InputPins.Select(p => p.Gate));
                net.UpdateVisualStyle();
            }

            FeedbackCycleNetCount = _nets.Count(n => n.HasFeedbackCycle);
        }

        private bool WouldCreateCycle(
            PreConnectedEndpoint start,
            MultiPolylineConnector? netA,
            PreConnectedEndpoint end,
            MultiPolylineConnector? netB)
        {
            var driverGate = GetCandidateDriverGate(start, netA) ?? GetCandidateDriverGate(end, netB);
            if (driverGate == null || driverGate.Model.IsSequential)
                return false;

            var inputGates = new HashSet<LogicGateBaseViewModel>();
            CollectCandidateInputGates(start, netA, inputGates);
            CollectCandidateInputGates(end, netB, inputGates);

            if (inputGates.Count == 0)
                return false;

            return _getProjectGraph().ClosesCycle(driverGate, inputGates);
        }

        private MultiPolylineConnector? ResolveNet(PreConnectedEndpoint ep)
        {
            if (ep.Kind == EndpointKind.Pin && ep.ViewModel != null)
                return _pinOwnership.GetValueOrDefault((ep.ViewModel, ep.Index));

            return ep.Net;
        }

        private static int CountOutputs(MultiPolylineConnector? net, PreConnectedEndpoint ep)
        {
            if (net != null)
                return net.OutputPins.Count;

            return ep.Kind == EndpointKind.Pin && ep.IsOutput ? 1 : 0;
        }

        private static int CountInputs(MultiPolylineConnector? net, PreConnectedEndpoint ep)
        {
            if (net != null)
                return net.InputPins.Count;

            return ep.Kind == EndpointKind.Pin && !ep.IsOutput ? 1 : 0;
        }

        private static LogicGateBaseViewModel? GetCandidateDriverGate(PreConnectedEndpoint ep, MultiPolylineConnector? net)
        {
            if (net != null)
                return net.DriverPin?.Gate;

            return ep.Kind == EndpointKind.Pin && ep.IsOutput ? ep.ViewModel : null;
        }

        private static void CollectCandidateInputGates(
            PreConnectedEndpoint ep,
            MultiPolylineConnector? net,
            HashSet<LogicGateBaseViewModel> target)
        {
            if (net != null)
            {
                foreach (var inp in net.InputPins)
                    target.Add(inp.Gate);
            }
            else if (ep.Kind == EndpointKind.Pin && !ep.IsOutput && ep.ViewModel != null)
            {
                target.Add(ep.ViewModel);
            }
        }

        private static bool IsSameTarget(PreConnectedEndpoint a, PreConnectedEndpoint b)
        {
            if (a.Kind != b.Kind)
                return false;

            return a.Kind switch
            {
                EndpointKind.Pin => ReferenceEquals(a.ViewModel, b.ViewModel) && a.Index == b.Index,
                EndpointKind.Junction => ReferenceEquals(a.Junction, b.Junction),
                EndpointKind.Segment => ReferenceEquals(a.Segment, b.Segment),
                _ => false
            };
        }

        private static bool IsWithinDistance(Point a, Point b, double maxDistance)
        {
            double dx = a.X - b.X;
            double dy = a.Y - b.Y;
            return (dx * dx + dy * dy) <= (maxDistance * maxDistance);
        }
    }
}
