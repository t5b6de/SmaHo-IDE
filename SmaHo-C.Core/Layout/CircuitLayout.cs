using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.Layout
{
    /// <summary>
    /// Ordnet eine zusammenhängende Schaltung in Schichten an (Sugiyama): Spalten, Reihenfolge, Höhen, Leitungen.
    /// Überlappungen sind durch den Aufbau ausgeschlossen: Gatter stehen in Spalten mit festem Mindestabstand, senkrechte
    /// Leitungsstücke liegen nur in den Kanälen dazwischen, waagerechte durchqueren Spalten auf eigens freigehaltenen Höhen.
    /// </summary>
    internal static class CircuitLayout
    {
        /// <summary>Raster der Gatter (5 mm). Alle Anschlüsse und fast alle Leitungen liegen damit ebenfalls darauf.</summary>
        public const int GateGrid = 20;

        private const int TrackDistance = 10;

        /// <summary>Freiraum zwischen einer Spalte und der nächsten senkrechten Leitung.</summary>
        private const int ChannelMargin = 20;

        public static ArrangedCircuit Create(Circuit circuit)
        {
            var graph = new LayoutGraph(circuit);
            ColumnAssignment.Assign(graph);
            graph.BuildColumns();
            var channels = Arrange(graph);

            // Kanäle legen die waagerechten Positionen fest; die äußeren gibt es nur für umlaufende Rückkopplungen
            int channelCount = graph.Channels.Length;
            var trunks = new Dictionary<NetPart, (Trunk Trunk, int X)>();
            var columnX = new int[channelCount];
            int x = 0;
            for (int i = 0; i < channelCount; i++)
            {
                int trackCount = channels[i].TrackCount;
                foreach (var (part, trunk) in channels[i].Trunks)
                    trunks.Add(part, (trunk, x + ChannelMargin));

                bool isOuter = i == 0 || i == channelCount - 1;
                if (trackCount > 0 || !isOuter)
                    x += RoundUp((2 * ChannelMargin) + (Math.Max(0, trackCount - 1) * TrackDistance));
                columnX[i] = x;
                x += GateGeometry.Width;
            }

            var nets = graph.Channels.SelectMany(c => c).ToLookup(p => p.Net);
            var documents = graph.Nets.Select(net => BuildNet(net, nets[net], trunks, columnX)).ToList();
            return Normalize(graph, documents, columnX);
        }

        /// <summary>Legt Reihenfolge und Höhen fest: Von allen Vorschlägen gilt der mit dem übersichtlichsten Leitungsverlauf.</summary>
        private static RoutedChannel[] Arrange(LayoutGraph graph)
        {
            RoutedChannel[]? best = null;
            List<LayoutNode>[] bestOrder = [];
            List<int> bestHeights = [];
            foreach (var order in CrossingReduction.FindOrders(graph))
            {
                CrossingReduction.Restore(graph, order);
                HeightAssignment.Assign(graph);
                var channels = graph.Channels.Select(ChannelRouter.Route).ToArray();
                if (best != null && channels.Sum(c => c.Cost) >= best.Sum(c => c.Cost))
                    continue;

                best = channels;
                bestOrder = order;
                bestHeights = order.SelectMany(c => c).Select(n => n.Y).ToList();
            }

            CrossingReduction.Restore(graph, bestOrder);
            foreach (var (node, y) in bestOrder.SelectMany(c => c).Zip(bestHeights))
                node.Y = y;
            return best!;
        }

        private static NetDocument BuildNet(
            LayoutNet net, IEnumerable<NetPart> parts, Dictionary<NetPart, (Trunk Trunk, int X)> trunks, int[] columnX)
        {
            var wires = new WireBuilder();
            AddPin(net.Source.Node, net.Source.Pin, GateGeometry.Width);
            foreach (var (node, pin) in net.Sinks)
                AddPin(node, pin, 0);

            foreach (var part in parts)
            {
                if (!trunks.TryGetValue(part, out var placed))
                {
                    wires.AddLine(GetPoint(part.Left[0]), GetPoint(part.Right[0]));
                    continue;
                }

                var first = placed.Trunk;
                var last = first.Continuation ?? first;
                int firstX = placed.X + (first.Track * TrackDistance);
                int lastX = placed.X + (last.Track * TrackDistance);
                AddTrunk(first, firstX);
                if (last != first)
                {
                    AddTrunk(last, lastX);
                    wires.AddLine((firstX, first.JogY), (lastX, first.JogY));
                }

                foreach (var end in part.Left)
                    wires.AddLine(GetPoint(end), (firstX, end.Y));
                foreach (var end in part.Right)
                    wires.AddLine((lastX, end.Y), GetPoint(end));
            }

            foreach (var end in parts.SelectMany(p => p.Right).Where(e => !e.Node.IsGate))
            {
                var (left, y) = GetPoint(end);
                wires.AddLine((left, y), (left + GateGeometry.Width, y));
            }

            return wires.Build();

            void AddPin(LayoutNode node, int pin, int offsetX) => wires.AddPin(
                columnX[node.Column] + offsetX, node.Y + GateGeometry.GetPinOffset(node.Gate!.Type, pin), node.Index, pin);

            void AddTrunk(Trunk trunk, int trunkX)
            {
                var heights = trunk.Left.Concat(trunk.Right).Distinct().Order().ToList();
                foreach (var (top, bottom) in heights.Zip(heights.Skip(1)))
                    wires.AddLine((trunkX, top), (trunkX, bottom));
            }

            (int X, int Y) GetPoint(LayoutEnd end) =>
                (columnX[end.Node.Column] + (end.IsOnLeftColumn ? GateGeometry.Width : 0), end.Y);
        }

        /// <summary>Verschiebt alles im Raster der Gatter so, dass die linke obere Ecke im Ursprung liegt.</summary>
        private static ArrangedCircuit Normalize(LayoutGraph graph, List<NetDocument> nets, int[] columnX)
        {
            var points = nets.SelectMany(n => n.Segments).SelectMany(s => s.Points).ToList();
            foreach (var gate in graph.Gates)
            {
                points.Add(new PointDocument(columnX[gate.Column], gate.Y));
                points.Add(new PointDocument(columnX[gate.Column] + GateGeometry.Width, gate.Y + GateGeometry.Height));
            }

            double left = RoundDown(points.Min(p => p.X)), top = RoundDown(points.Min(p => p.Y));
            foreach (var net in nets)
            {
                foreach (var junction in net.Junctions)
                    (junction.X, junction.Y) = (junction.X - left, junction.Y - top);
                foreach (var segment in net.Segments)
                    segment.Points = segment.Points.Select(p => new PointDocument(p.X - left, p.Y - top)).ToList();
            }

            return new ArrangedCircuit(
                graph.Gates.Select(g => (g.Gate!, new PointDocument(columnX[g.Column] - left, g.Y - top))).ToList(),
                nets,
                (int)(points.Max(p => p.X) - left),
                (int)(points.Max(p => p.Y) - top));
        }

        private static int RoundUp(int value) => (value + GateGrid - 1) / GateGrid * GateGrid;

        private static double RoundDown(double value) => Math.Floor(value / GateGrid) * GateGrid;
    }
}
