namespace SmaHo_C_IDE.Layout
{
    /// <summary>
    /// Verteilt die Gatter auf Spalten: Eingänge ganz links, Ausgänge ganz rechts, dazwischen folgt jedes Gatter auf seine
    /// Quellen. Nur Rückkopplungen laufen nach links.
    /// </summary>
    internal static class ColumnAssignment
    {
        /// <summary>
        /// Mehr Gatter stehen nicht untereinander, sonst reichte eine Spalte über die Grenze der Zeichenfläche hinaus
        /// (100000 Einheiten). So hoch, weil eine lange Liste gleicher Zeilen lesbarer ist als aufgeteilte Spalten.
        /// </summary>
        private const int MaxGatesPerColumn = 400;

        /// <summary>Erst eine längere Kette wird in mehrere Zeilen umbrochen.</summary>
        private const int MinColumnsBeforeWrap = 24;

        private const int MaxShorteningRounds = 10;

        public static void Assign(LayoutGraph graph)
        {
            var gates = graph.Gates;
            var successors = gates.Select(_ => new List<LayoutNode>()).ToArray();
            foreach (var net in graph.Nets)
            {
                foreach (var (sink, _) in net.Sinks)
                {
                    if (sink != net.Source.Node && !successors[net.Source.Node.Index].Contains(sink))
                        successors[net.Source.Node.Index].Add(sink);
                }
            }

            var (order, visitRank) = SortBySignalFlow(gates, successors);
            bool hasInputs = gates.Exists(g => g.IsInput);
            foreach (var gate in gates)
                gate.Column = gate.IsInput || !hasInputs ? 0 : 1;
            foreach (var gate in order)
            {
                foreach (var next in successors[gate.Index])
                    next.Column = Math.Max(next.Column, gate.Column + 1);
            }

            ShortenWires(graph, order, successors, hasInputs ? 1 : 0);
            Wrap(graph);
            SplitHighColumns(gates, visitRank);
            RemoveEmptyColumns(gates);
        }

        /// <summary>
        /// Tiefensuche ab den Eingängen. Verbindungen zu einem Gatter, das gerade noch besucht wird, schließen eine Schleife;
        /// sie werden als Rückkopplung aus <paramref name="successors"/> entfernt. Ohne Rekursion wegen langer Ketten.
        /// </summary>
        /// <returns>Reihenfolge, in der jede Quelle vor ihren Zielen steht, und Rang des ersten Besuchs je Gatter.</returns>
        private static (List<LayoutNode> Order, int[] VisitRank) SortBySignalFlow(List<LayoutNode> gates, List<LayoutNode>[] successors)
        {
            var hasSource = new bool[gates.Count];
            foreach (var next in successors.SelectMany(s => s))
                hasSource[next.Index] = true;

            var order = new List<LayoutNode>();
            var visitRank = new int[gates.Count];
            var isActive = new bool[gates.Count];
            int visited = 0;
            foreach (var start in gates.OrderBy(g => hasSource[g.Index]))
            {
                if (visitRank[start.Index] != 0)
                    continue;

                var path = new Stack<(LayoutNode Node, int Next)>();
                Enter(start);
                while (path.TryPop(out var current))
                {
                    var (node, next) = current;
                    if (next == successors[node.Index].Count)
                    {
                        isActive[node.Index] = false;
                        order.Add(node);
                        continue;
                    }

                    var target = successors[node.Index][next];
                    if (isActive[target.Index])
                    {
                        successors[node.Index].RemoveAt(next);
                        path.Push((node, next));
                        continue;
                    }

                    path.Push((node, next + 1));
                    if (visitRank[target.Index] == 0)
                        Enter(target);
                }

                void Enter(LayoutNode node)
                {
                    visitRank[node.Index] = ++visited;
                    isActive[node.Index] = true;
                    path.Push((node, 0));
                }
            }

            order.Reverse();
            return (order, visitRank);
        }

        /// <summary>
        /// Rückt Gatter innerhalb ihres Spielraums dorthin, wo ihre Leitungen zusammen am kürzesten sind. Ausgänge
        /// kommen danach gemeinsam in die letzte Spalte.
        /// </summary>
        private static void ShortenWires(LayoutGraph graph, List<LayoutNode> order, List<LayoutNode>[] successors, int firstColumn)
        {
            var predecessors = graph.Gates.Select(_ => new List<LayoutNode>()).ToArray();
            foreach (var gate in order)
            {
                foreach (var next in successors[gate.Index])
                    predecessors[next.Index].Add(gate);
            }

            var inputs = graph.Gates.Select(_ => new List<LayoutNet>()).ToArray();
            var outputs = graph.Gates.Select(_ => new List<LayoutNet>()).ToArray();
            foreach (var net in graph.Nets)
            {
                outputs[net.Source.Node.Index].Add(net);
                foreach (var sink in net.Sinks.Select(s => s.Node).Distinct())
                    inputs[sink.Index].Add(net);
            }

            PlaceOutputs();
            var movable = order.Where(g => !g.IsInput && !g.IsOutput).ToList();
            for (int round = 0; round < MaxShorteningRounds; round++)
            {
                bool hasMoved = false;
                foreach (var gate in round % 2 == 0 ? movable.AsEnumerable().Reverse() : movable)
                {
                    int from = predecessors[gate.Index].Select(p => p.Column + 1).DefaultIfEmpty(firstColumn).Max();
                    int to = successors[gate.Index].Select(s => s.Column - 1).DefaultIfEmpty(gate.Column).Min();
                    if (from >= to)
                        continue;

                    // Je Netz nur der Bereich, den die übrigen Anschlüsse ohnehin belegen
                    var ranges = inputs[gate.Index].Concat(outputs[gate.Index])
                        .Select(net => net.Sinks.Select(s => s.Node).Append(net.Source.Node).Where(n => n != gate).Select(n => n.Column).ToList())
                        .Where(columns => columns.Count > 0)
                        .Select(columns => (Min: columns.Min(), Max: columns.Max()))
                        .ToList();
                    int best = Enumerable.Range(from, to - from + 1)
                        .MinBy(column => ranges.Sum(r => Math.Max(0, r.Min - column) + Math.Max(0, column - r.Max)));
                    hasMoved |= best != gate.Column;
                    gate.Column = best;
                }

                if (!hasMoved)
                    break;
            }

            PlaceOutputs();

            void PlaceOutputs()
            {
                int last = graph.Gates.Where(g => !g.IsOutput).Select(g => g.Column).DefaultIfEmpty(-1).Max() + 1;
                foreach (var output in graph.Gates.Where(g => g.IsOutput))
                    output.Column = last;
            }
        }

        /// <summary>Bricht sehr lange Ketten wie Textzeilen um, sonst wäre die Zeichnung ein unbenutzbar langer Streifen.</summary>
        private static void Wrap(LayoutGraph graph)
        {
            int width = Math.Max(MinColumnsBeforeWrap, (int)Math.Ceiling(Math.Sqrt(graph.Gates.Count)));
            var inner = graph.Gates.Where(g => !g.IsInput && !g.IsOutput).ToList();
            if (inner.Count == 0 || inner.Max(g => g.Column) <= width)
                return;

            foreach (var gate in inner)
            {
                int column = Math.Max(0, gate.Column - 1);
                gate.Band = column / width;
                gate.Column = 1 + (column % width);
            }

            foreach (var net in graph.Nets.Where(n => n.Source.Node.IsInput))
                net.Source.Node.Band = net.Sinks.Min(s => s.Node.Band);
            foreach (var net in graph.Nets)
            {
                foreach (var (sink, _) in net.Sinks.Where(s => s.Node.IsOutput))
                    (sink.Column, sink.Band) = (width + 1, net.Source.Node.Band);
            }
        }

        private static void SplitHighColumns(List<LayoutNode> gates, int[] visitRank)
        {
            int shift = 0;
            foreach (var column in gates.GroupBy(g => g.Column).OrderBy(g => g.Key).ToList())
            {
                int extra = (column.Count() - 1) / MaxGatesPerColumn;
                int size = (column.Count() + extra) / (extra + 1);
                int index = 0;
                foreach (var gate in column.OrderBy(g => g.Band).ThenBy(g => visitRank[g.Index]).ToList())
                    gate.Column += shift + (index++ / size);
                shift += extra;
            }

            // Vorläufige Reihenfolge von oben nach unten
            foreach (var gate in gates)
                gate.Order = visitRank[gate.Index];
        }

        private static void RemoveEmptyColumns(List<LayoutNode> gates)
        {
            var used = gates.Select(g => g.Column).Distinct().Order().Select((column, i) => (column, i)).ToDictionary(p => p.column, p => p.i);
            foreach (var gate in gates)
                gate.Column = used[gate.Column];
        }
    }
}
