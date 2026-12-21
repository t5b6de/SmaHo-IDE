using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models.Routing;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.ViewModels.Routing;
using SmaHo_C_IDE.Views.Controls.Routing;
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

    /// <summary>
    /// Verwaltet alle elektrischen Netze und den gerichteten Gatter-Graphen einer Zeichenseite (<see cref="EditorPage"/>).
    /// Unterstützt das Zusammenführen und Trennen von Teilnetzen, Verzweigungen sowie Zyklus-Prüfung (BFS).
    /// </summary>
    public class NetGraphManager
    {
        private readonly Canvas _canvas;
        private readonly List<MultiPolylineConnector> _nets = [];
        private readonly Dictionary<(LogicGateBaseViewModel Gate, int AnchorIndex), MultiPolylineConnector> _pinOwnership = [];

        public IReadOnlyList<MultiPolylineConnector> Nets => _nets;
        public List<GateConnectionModel> LogicalConnections { get; } = [];
        public int FeedbackCycleNetCount { get; private set; }

        private (MultiPolylineConnector Net, NetSegment Segment)? _highlightedSegment;

        public NetGraphManager(Canvas canvas)
        {
            _canvas = canvas;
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

        public bool TryConnect(
            PreConnectedEndpoint start,
            PreConnectedEndpoint end,
            out string statusMessage,
            out StatusSeverity severity)
        {
            return TryConnect(start, end, null, out statusMessage, out severity);
        }

        /// <summary>
        /// Verbindet zwei Anschlusspunkte. Mit <paramref name="manualRoute"/> wird die vom Benutzer per Klick
        /// gezeichnete Linienführung (Start, Ecken, Ziel) übernommen, sonst automatisch geroutet.
        /// </summary>
        public bool TryConnect(
            PreConnectedEndpoint start,
            PreConnectedEndpoint end,
            IReadOnlyList<Point>? manualRoute,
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
                targetNet = new MultiPolylineConnector(_canvas);
                _nets.Add(targetNet);
                targetNet.AddNode(nodeA);
                targetNet.AddNode(nodeB);
            }

            AddRoutedSegment(targetNet, nodeA, nodeB, manualRoute);
            RebuildOwnershipAndGraphState();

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
            RebuildOwnershipAndGraphState();
        }

        /// <summary>
        /// Entfernt alle Leitungssegmente eines gelöschten Gatters und teilt betroffene Netze sauber auf.
        /// </summary>
        public void RemoveGate(LogicGateBaseViewModel gate)
        {
            ClearSegmentHighlight();

            var affectedNets = _nets
                .Where(n => n.Nodes.OfType<PinNetNode>().Any(p => ReferenceEquals(p.Gate, gate)))
                .ToList();

            foreach (var net in affectedNets)
            {
                var gateNodes = net.Nodes.OfType<PinNetNode>().Where(p => ReferenceEquals(p.Gate, gate)).ToList();
                foreach (var pinNode in gateNodes)
                {
                    foreach (var seg in net.GetIncidentSegments(pinNode))
                    {
                        net.RemoveSegment(seg);
                    }
                }

                FinalizeNetAfterRemoval(net);
            }

            RebuildOwnershipAndGraphState();
        }

        public PreConnectedEndpoint? FindConnectTarget(
            Point pos,
            IEnumerable<LogicGateBaseViewModel> gates,
            double pinRadius,
            double wireRadius)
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
                return new PreConnectedEndpoint
                {
                    Kind = EndpointKind.Segment,
                    SnapPoint = segHit.Value.ClosestPoint,
                    Net = segHit.Value.Net,
                    Segment = segHit.Value.Segment
                };
            }

            return null;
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

        public void SetSegmentHighlight(MultiPolylineConnector? net, NetSegment? segment, Brush? brush)
        {
            if (_highlightedSegment is { Net: var prevNet, Segment: var prevSeg })
            {
                if (ReferenceEquals(prevNet, net) && ReferenceEquals(prevSeg, segment))
                    return;

                prevNet.UpdateVisualStyle();
                _highlightedSegment = null;
            }

            if (net != null && segment != null && brush != null)
            {
                net.HighlightSegment(segment, brush);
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
        /// Berechnet die Vorschau-Linienführung für eine Verbindung, die gerade gezogen wird.
        /// </summary>
        public List<Point> PreviewRoute(PreConnectedEndpoint start, Point endPoint, PreConnectedEndpoint? endTarget)
        {
            return OrthogonalRouter.Route(
                start.SnapPoint,
                GetRouteHint(start),
                endTarget?.SnapPoint ?? endPoint,
                endTarget != null ? GetRouteHint(endTarget) : RouteEndHint.Free,
                AllWirePoints());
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
                AllWirePoints());
        }

        /// <summary>
        /// Fügt ein neues, überlappungsfrei geroutetes Segment zwischen zwei Knoten ein.
        /// Lässt sich eine Überdeckung mit einer bereits am Knoten angeschlossenen Leitung nicht vermeiden
        /// (z. B. zweite Leitung vom selben Pin), wird der Abzweig an den tatsächlichen Trennpunkt verlegt,
        /// sodass dort ein sichtbarer Verbindungspunkt entsteht.
        /// </summary>
        private void AddRoutedSegment(MultiPolylineConnector net, NetNode nodeA, NetNode nodeB, IReadOnlyList<Point>? manualRoute)
        {
            var route = manualRoute is { Count: >= 2 }
                ? FitRouteToNodes(manualRoute, nodeA.Position, nodeB.Position)
                : OrthogonalRouter.Route(
                    nodeA.Position,
                    GetRouteHint(nodeA),
                    nodeB.Position,
                    GetRouteHint(nodeB),
                    AllWirePoints());

            (nodeA, route) = ReattachAtDivergence(net, nodeA, route);
            route.Reverse();
            (nodeB, route) = ReattachAtDivergence(net, nodeB, route);
            route.Reverse();

            if (!ReferenceEquals(nodeA, nodeB) && !net.HasDirectSegment(nodeA, nodeB))
            {
                net.AddSegment(new NetSegment(nodeA, nodeB, route));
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
        /// Setzt Start/Ende einer manuell gezeichneten Route auf die tatsächlichen Knotenpositionen
        /// (z. B. nach Einrasten auf einen nahen Verbindungspunkt) und hält die Führung dabei orthogonal.
        /// </summary>
        private static List<Point> FitRouteToNodes(IReadOnlyList<Point> manualRoute, Point start, Point end)
        {
            var route = new List<Point>(manualRoute);
            OrthogonalRouter.Simplify(route);

            ReplaceEndpointOrthogonally(route, start);
            route.Reverse();
            ReplaceEndpointOrthogonally(route, end);
            route.Reverse();

            OrthogonalRouter.Simplify(route);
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
                    const double snapToExistingJunctionRadius = 6.0;

                    if (seg.NodeA is JunctionNetNode jA && IsWithinDistance(ep.SnapPoint, jA.Position, snapToExistingJunctionRadius))
                        return (net, jA);

                    if (seg.NodeB is JunctionNetNode jB && IsWithinDistance(ep.SnapPoint, jB.Position, snapToExistingJunctionRadius))
                        return (net, jB);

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
                var splitNet = new MultiPolylineConnector(_canvas);
                foreach (var n in compNodes)
                    splitNet.AddNode(n);
                foreach (var s in compSegments)
                    splitNet.AddSegment(s);

                _nets.Add(splitNet);
            }
        }

        private void RebuildOwnershipAndGraphState()
        {
            _pinOwnership.Clear();
            LogicalConnections.Clear();

            var directedAdj = new Dictionary<LogicGateBaseViewModel, HashSet<LogicGateBaseViewModel>>();

            foreach (var net in _nets)
            {
                foreach (var pin in net.Nodes.OfType<PinNetNode>())
                {
                    _pinOwnership[(pin.Gate, pin.AnchorIndex)] = net;
                }

                if (net.DriverPin is { } driver)
                {
                    if (!directedAdj.TryGetValue(driver.Gate, out var targets))
                    {
                        targets = [];
                        directedAdj[driver.Gate] = targets;
                    }

                    foreach (var input in net.InputPins)
                    {
                        targets.Add(input.Gate);
                        LogicalConnections.Add(new GateConnectionModel
                        {
                            FromGateId = driver.Gate.Model.Id,
                            FromIndex = driver.AnchorIndex,
                            ToGateId = input.Gate.Model.Id,
                            ToIndex = input.AnchorIndex
                        });
                    }
                }
            }

            int cycleCount = 0;
            foreach (var net in _nets)
            {
                bool hasCycle = false;
                // Rückkopplungen über Speicherglieder (FF, Verzögerung, MDS) sind unkritisch.
                if (net.DriverPin is { } driver && !driver.Gate.Model.IsSequential)
                {
                    hasCycle = net.InputPins.Any(inp =>
                        ReferenceEquals(inp.Gate, driver.Gate) ||
                        IsReachable(directedAdj, inp.Gate, driver.Gate));
                }

                net.HasFeedbackCycle = hasCycle;
                if (hasCycle)
                    cycleCount++;

                net.UpdateVisualStyle();
            }

            FeedbackCycleNetCount = cycleCount;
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

            if (inputGates.Contains(driverGate))
                return true;

            var adj = BuildCurrentDirectedAdjacency();
            return inputGates.Any(inpGate => IsReachable(adj, inpGate, driverGate));
        }

        private Dictionary<LogicGateBaseViewModel, HashSet<LogicGateBaseViewModel>> BuildCurrentDirectedAdjacency()
        {
            var adj = new Dictionary<LogicGateBaseViewModel, HashSet<LogicGateBaseViewModel>>();
            foreach (var net in _nets)
            {
                if (net.DriverPin is not { } driver)
                    continue;

                if (!adj.TryGetValue(driver.Gate, out var targets))
                {
                    targets = [];
                    adj[driver.Gate] = targets;
                }

                foreach (var inp in net.InputPins)
                    targets.Add(inp.Gate);
            }

            return adj;
        }

        private static bool IsReachable(
            Dictionary<LogicGateBaseViewModel, HashSet<LogicGateBaseViewModel>> adj,
            LogicGateBaseViewModel start,
            LogicGateBaseViewModel target)
        {
            var visited = new HashSet<LogicGateBaseViewModel> { start };
            var queue = new Queue<LogicGateBaseViewModel>();
            queue.Enqueue(start);

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();

                // Speicherglieder entkoppeln Ein- und Ausgang: Pfade über sie bilden keine kombinatorische Schleife.
                if (current.Model.IsSequential)
                    continue;

                if (!adj.TryGetValue(current, out var neighbors))
                    continue;

                foreach (var next in neighbors)
                {
                    if (ReferenceEquals(next, target))
                        return true;

                    if (visited.Add(next))
                        queue.Enqueue(next);
                }
            }

            return false;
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
