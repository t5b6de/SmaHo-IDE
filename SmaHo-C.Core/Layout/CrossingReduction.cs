namespace SmaHo_C_IDE.Layout
{
    /// <summary>
    /// Sucht Reihenfolgen in den Spalten, bei denen sich wenige Leitungen kreuzen: abwechselnd nach dem Mittelwert der Nachbarn
    /// links und rechts, danach durch Tauschen benachbarter Knoten. Gezählt wird dabei nur annähernd, weil Höhen und Spuren
    /// noch fehlen. Welcher Vorschlag wirklich der beste ist, entscheidet <see cref="CircuitLayout"/> am fertigen Verlauf.
    /// </summary>
    internal static class CrossingReduction
    {
        private const int MaxRounds = 12;

        /// <summary>So viele Runden ohne Verbesserung beenden die Suche.</summary>
        private const int MaxIdleRounds = 4;

        // Knoten samt Durchgängen, ab denen weniger probiert wird, damit auch volle Abbilder in Sekunden fertig sind
        private const int MediumGraph = 400;
        private const int LargeGraph = 4000;

        /// <returns>Mindestens ein Vorschlag, jeweils die Knoten je Spalte.</returns>
        public static List<List<LayoutNode>[]> FindOrders(LayoutGraph graph)
        {
            // Durchgänge beginnen neben dem Gatter, von dem die Leitung kommt
            foreach (var column in graph.Columns)
            {
                foreach (var passage in column.Where(n => !n.IsGate))
                    passage.Order = graph.Gates[passage.Index].Order;
            }

            foreach (var column in graph.Columns)
                Apply(column, column.OrderBy(n => n.Band).ThenBy(n => n.Order).ThenBy(n => n.IsGate ? 0 : 1).ToList());

            // Von beiden Seiten beginnen: Die Suche bleibt sonst leicht in einer Anordnung hängen, die sich nur durch
            // gleichzeitiges Tauschen in mehreren Spalten verbessern ließe
            int size = graph.Columns.Sum(c => c.Count);
            var start = Save(graph);
            var result = new List<List<LayoutNode>[]>();
            foreach (bool isWeighted in new[] { false, true })
            {
                foreach (var part in graph.Channels.SelectMany(c => c))
                    part.CrossingWeight = isWeighted ? Math.Max(1, (int)(32 / Math.Sqrt(part.Branches))) : 1;

                foreach (bool leftFirst in new[] { true, false })
                {
                    Restore(graph, start);
                    result.AddRange(Search(graph, leftFirst, size > LargeGraph)
                        .OrderBy(o => o.Crossings)
                        .Take(size > MediumGraph ? 1 : MaxRounds)
                        .Select(o => o.Order));
                }

                if (size > LargeGraph)
                    break;
            }

            return result;
        }

        private static List<(long Crossings, List<LayoutNode>[] Order)> Search(LayoutGraph graph, bool leftFirst, bool isLarge)
        {
            var found = new List<(long Crossings, List<LayoutNode>[] Order)> { (CountCrossings(graph), Save(graph)) };
            long fewest = found[0].Crossings;
            int idle = 0;
            for (int round = 0; round < (isLarge ? MaxRounds / 2 : MaxRounds) && idle < MaxIdleRounds; round++)
            {
                if (leftFirst || round > 0)
                {
                    for (int i = 1; i < graph.Columns.Length; i++)
                        SortByNeighbours(graph.Columns[i], n => n.LeftEnds);
                }

                for (int i = graph.Columns.Length - 2; i >= 0; i--)
                    SortByNeighbours(graph.Columns[i], n => n.RightEnds);
                if (!isLarge)
                    SwapNeighbours(graph);

                long crossings = CountCrossings(graph);
                idle = crossings < fewest ? 0 : idle + 1;
                fewest = Math.Min(fewest, crossings);
                if (!found.Exists(f => f.Crossings == crossings && f.Order.Zip(graph.Columns).All(p => p.First.SequenceEqual(p.Second))))
                    found.Add((crossings, Save(graph)));
            }

            return found;
        }

        private static List<LayoutNode>[] Save(LayoutGraph graph) => graph.Columns.Select(c => c.ToList()).ToArray();

        public static void Restore(LayoutGraph graph, List<LayoutNode>[] saved)
        {
            for (int i = 0; i < saved.Length; i++)
                Apply(graph.Columns[i], saved[i]);
        }

        private static void Apply(List<LayoutNode> column, List<LayoutNode> order)
        {
            for (int i = 0; i < order.Count; i++)
            {
                column[i] = order[i];
                order[i].Order = i;
            }
        }

        private static void SortByNeighbours(List<LayoutNode> column, Func<LayoutNode, List<LayoutEnd>> getEnds)
        {
            // Knoten ohne Nachbarn auf dieser Seite bleiben unter ihrem bisherigen Vorgänger
            double previous = double.MinValue;
            var keyed = new List<(LayoutNode Node, double Key)>(column.Count);
            foreach (var node in column)
            {
                double sum = 0, weights = 0;
                foreach (var end in getEnds(node))
                {
                    if (end.Opposite.Count == 0)
                        continue;

                    // Netze mit vielen Zielen sagen wenig darüber, wohin ein einzelnes gehört
                    double weight = 1.0 / end.Part.Branches;
                    sum += (end.Opposite.Average(e => e.Rank) - end.Offset) * weight;
                    weights += weight;
                }

                if (weights > 0)
                    previous = sum / weights;
                keyed.Add((node, previous));
            }

            Apply(column, keyed.OrderBy(k => k.Node.Band).ThenBy(k => k.Key).Select(k => k.Node).ToList());
        }

        /// <summary>Tauscht benachbarte Knoten, solange das Kreuzungen spart.</summary>
        private static void SwapNeighbours(LayoutGraph graph)
        {
            bool hasChanged = true;
            for (int round = 0; hasChanged && round < 8; round++)
            {
                hasChanged = false;
                foreach (var column in graph.Columns)
                {
                    for (int i = 0; i + 1 < column.Count; i++)
                    {
                        var (upper, lower) = (column[i], column[i + 1]);
                        if (upper.Band != lower.Band)
                            continue;

                        long gain = GetSwapGain(upper.LeftEnds, lower.LeftEnds) + GetSwapGain(upper.RightEnds, lower.RightEnds);
                        if (gain <= 0)
                            continue;

                        (column[i], column[i + 1]) = (lower, upper);
                        (lower.Order, upper.Order) = (i, i + 1);
                        hasChanged = true;
                    }
                }
            }
        }

        /// <summary>Gewichtete Kreuzungen, die entfallen, wenn die Knoten dieser Enden ihre Plätze tauschen.</summary>
        private static long GetSwapGain(List<LayoutEnd> upper, List<LayoutEnd> lower)
        {
            long gain = 0;
            foreach (var a in upper)
            {
                foreach (var b in lower)
                {
                    if (a.Part == b.Part)
                        continue;

                    int weight = a.Part.CrossingWeight * b.Part.CrossingWeight;
                    foreach (var toA in a.Opposite)
                    {
                        foreach (var toB in b.Opposite)
                            gain += Math.Sign(toA.Rank - toB.Rank) * weight;
                    }
                }
            }

            return gain;
        }

        /// <summary>Gewichtete Kreuzungen in allen Kanälen, summiert mit einem Fenwick-Baum über die Plätze der rechten Spalte.</summary>
        private static long CountCrossings(LayoutGraph graph)
        {
            long crossings = 0;
            foreach (var channel in graph.Channels)
            {
                var lines = channel
                    .SelectMany(p => p.Arriving.SelectMany(l => p.Right.Select(r => (Left: l.Rank, Right: r.Rank, Weight: p.CrossingWeight))))
                    .ToList();
                if (lines.Count < 2)
                    continue;

                lines.Sort();
                var places = lines.Select(l => l.Right).Distinct().Order().Select((rank, i) => (rank, i)).ToDictionary(p => p.rank, p => p.i + 1);
                var tree = new long[places.Count + 1];
                long total = 0;
                for (int i = 0; i < lines.Count;)
                {
                    int next = i;
                    for (; next < lines.Count && lines[next].Left == lines[i].Left; next++)
                    {
                        long notBelow = 0;
                        for (int k = places[lines[next].Right]; k > 0; k -= k & -k)
                            notBelow += tree[k];
                        crossings += (total - notBelow) * lines[next].Weight;
                    }

                    // Leitungen desselben Anschlusses kreuzen sich nicht
                    for (; i < next; i++)
                    {
                        total += lines[i].Weight;
                        for (int k = places[lines[i].Right]; k < tree.Length; k += k & -k)
                            tree[k] += lines[i].Weight;
                    }
                }
            }

            return crossings;
        }
    }
}
