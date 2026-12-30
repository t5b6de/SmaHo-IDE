namespace SmaHo_C_IDE.Layout
{
    /// <summary>
    /// Bestimmt die Höhen aller Knoten bei fester Reihenfolge, sodass möglichst viele Leitungen gerade verlaufen. Alle Höhen
    /// sind Vielfache von <see cref="CircuitLayout.GateGrid"/>, weil jede ein Wunschwert eines Nachbarn ist.
    /// </summary>
    internal static class HeightAssignment
    {
        private const int GateDistance = 120;
        private const int PassageDistance = 20;

        /// <summary>Höhere leere Streifen quer durch alle Spalten werden gekürzt.</summary>
        private const int MaxEmptyStrip = 40;

        private const int MaxRounds = 8;
        private const int RoundsForLargeGraph = 3;
        private const int LargeGraph = 4000;

        // Lange Leitungen quer durch mehrere Spalten sollen vor allem anderen gerade sein
        private const int PassageWeight = 8;
        private const int MixedWeight = 2;

        /// <summary>Gewicht einer Leitung ohne Verzweigung, Verzweigungen teilen es unter sich auf.</summary>
        private const int WeightPerNet = 256;

        public static void Assign(LayoutGraph graph)
        {
            foreach (var column in graph.Columns)
            {
                for (int i = 0; i < column.Count; i++)
                    column[i].Y = i == 0 ? 0 : column[i - 1].Y + GetDistance(column[i - 1]);
            }

            int rounds = graph.Columns.Sum(c => c.Count) > LargeGraph ? RoundsForLargeGraph : MaxRounds;
            var columns = graph.Columns;
            long lowest = long.MaxValue;
            var best = new List<int>();
            for (int round = 0; round < rounds; round++)
            {
                for (int i = 1; i < columns.Length; i++)
                    Align(columns[i], n => n.LeftEnds);
                for (int i = columns.Length - 2; i >= 0; i--)
                    Align(columns[i], n => n.RightEnds);
                Keep();

                foreach (var column in columns)
                    Align(column, n => n.LeftEnds.Concat(n.RightEnds));
                foreach (var column in columns.Reverse())
                    Align(column, n => n.LeftEnds.Concat(n.RightEnds));
                Keep();
            }

            int index = 0;
            foreach (var node in columns.SelectMany(c => c))
                node.Y = best[index++];

            RemoveEmptyStrips(graph);

            void Keep()
            {
                long cost = GetCost(graph);
                if (cost >= lowest)
                    return;

                lowest = cost;
                best = columns.SelectMany(c => c).Select(n => n.Y).ToList();
            }
        }

        /// <summary>
        /// Teile, die nur eine Leitung verbindet, können weit auseinander liegen: Kein einzelnes Gatter hätte es dichter
        /// an seinen Nachbarn besser, nur der ganze Teil zusammen.
        /// </summary>
        private static void RemoveEmptyStrips(LayoutGraph graph)
        {
            int? end = null;
            int shift = 0;
            foreach (var node in graph.Columns.SelectMany(c => c).OrderBy(n => n.Y).ToList())
            {
                shift += Math.Max(0, node.Y - (end ?? node.Y) - MaxEmptyStrip);
                end = Math.Max(end ?? node.Y, node.Y + GetDistance(node));
                node.Y -= shift;
            }
        }

        private static int GetDistance(LayoutNode upper) => upper.IsGate ? GateDistance : PassageDistance;

        /// <summary>
        /// Eine Leitung kann nur zu einem ihrer Ziele gerade verlaufen. Ein Netz mit vielen Zielen (z. B. "Alles aus") soll
        /// daher nicht alle Gatter von ihren übrigen Nachbarn weg auf seine Höhe ziehen.
        /// </summary>
        private static int GetWeight(LayoutEnd a, LayoutEnd b)
        {
            int weight = (a.Node.IsGate, b.Node.IsGate) switch
            {
                (false, false) => PassageWeight,
                (true, true) => 1,
                _ => MixedWeight
            };
            return Math.Max(1, weight * WeightPerNet / a.Part.Branches);
        }

        private static long GetCost(LayoutGraph graph) => graph.Channels.SelectMany(c => c)
            .Sum(p => p.Arriving.Sum(l => p.Right.Sum(r => (long)GetWeight(l, r) * Math.Abs(l.Y - r.Y))));

        /// <summary>
        /// Kleinste gewichtete Summe aller Abweichungen von den Wunschhöhen unter Einhaltung von Reihenfolge und
        /// Mindestabständen: Zieht man die Abstände ab, bleibt eine monotone Regression. Knoten, die sich gegenseitig
        /// wegdrücken, bilden einen Block, der auf dem Median ihrer Wünsche liegt.
        /// </summary>
        private static void Align(List<LayoutNode> column, Func<LayoutNode, IEnumerable<LayoutEnd>> getEnds)
        {
            var blocks = new Stack<Block>();
            int distance = 0;
            for (int i = 0; i < column.Count; i++)
            {
                var node = column[i];
                if (i > 0)
                    distance += GetDistance(column[i - 1]);

                var wishes = new List<(int Y, int Weight)>();
                foreach (var end in getEnds(node))
                {
                    foreach (var other in end.Opposite)
                        wishes.Add((other.Y - end.Offset - distance, GetWeight(end, other)));
                }

                if (wishes.Count == 0)
                    wishes.Add((node.Y - distance, 1));
                wishes.Sort();

                var block = new Block(wishes, 1);
                while (blocks.TryPeek(out var upper) && upper.Y > block.Y)
                    block = blocks.Pop().Merge(block);
                blocks.Push(block);
            }

            int index = 0;
            distance = 0;
            foreach (var block in blocks.Reverse())
            {
                for (int i = 0; i < block.Count; i++, index++)
                {
                    if (index > 0)
                        distance += GetDistance(column[index - 1]);
                    column[index].Y = block.Y + distance;
                }
            }
        }

        private sealed class Block
        {
            private readonly List<(int Y, int Weight)> _wishes;

            public Block(List<(int Y, int Weight)> sortedWishes, int count)
            {
                _wishes = sortedWishes;
                Count = count;

                int half = (sortedWishes.Sum(w => w.Weight) + 1) / 2;
                foreach (var (y, weight) in sortedWishes)
                {
                    Y = y;
                    half -= weight;
                    if (half <= 0)
                        break;
                }
            }

            /// <summary>Gewichteter Median der Wünsche.</summary>
            public int Y { get; }

            public int Count { get; }

            public Block Merge(Block lower)
            {
                var merged = new List<(int Y, int Weight)>(_wishes.Count + lower._wishes.Count);
                int a = 0, b = 0;
                while (a < _wishes.Count || b < lower._wishes.Count)
                    merged.Add(b == lower._wishes.Count || (a < _wishes.Count && _wishes[a].Y <= lower._wishes[b].Y) ? _wishes[a++] : lower._wishes[b++]);
                return new Block(merged, Count + lower.Count);
            }
        }
    }
}
