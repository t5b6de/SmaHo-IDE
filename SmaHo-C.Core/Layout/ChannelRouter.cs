namespace SmaHo_C_IDE.Layout
{
    /// <summary>Senkrechtes Stück einer Leitung in einem Kanal.</summary>
    internal sealed class Trunk(NetPart part, IEnumerable<int> left, IEnumerable<int> right)
    {
        public NetPart Part { get; } = part;

        /// <summary>Höhen, auf denen die Leitung von links ankommt, aufsteigend.</summary>
        public List<int> Left { get; } = left.Distinct().Order().ToList();

        /// <summary>Höhen, auf denen sie nach rechts weiterführt, aufsteigend.</summary>
        public List<int> Right { get; } = right.Distinct().Order().ToList();

        public int Top => Math.Min(Left.Count > 0 ? Left[0] : int.MaxValue, Right.Count > 0 ? Right[0] : int.MaxValue);
        public int Bottom => Math.Max(Left.Count > 0 ? Left[^1] : int.MinValue, Right.Count > 0 ? Right[^1] : int.MinValue);

        /// <summary>Spur im Kanal, von links gezählt.</summary>
        public int Track { get; set; }

        /// <summary>Zweiter Teil eines versetzten Stammes mit den Enden rechts, siehe <see cref="ChannelRouter"/>.</summary>
        public Trunk? Continuation { get; set; }

        /// <summary>Höhe der Verbindung zu <see cref="Continuation"/>.</summary>
        public int JogY { get; set; }

        public bool Overlaps(Trunk other) => Top <= other.Bottom && other.Top <= Bottom;
    }

    /// <param name="Trunks">Stamm je Netz; Netze, die gerade durchlaufen, fehlen.</param>
    /// <param name="Cost">Je niedriger, desto übersichtlicher.</param>
    internal sealed record RoutedChannel(Dictionary<NetPart, Trunk> Trunks, int TrackCount, long Cost);

    /// <summary>
    /// Verteilt die senkrechten Stücke eines Kanals auf Spuren. Teilen sich zwei Stücke eine Höhe, liegen sie auf verschiedenen
    /// Spuren. Kommt auf einer Höhe eine Leitung von links an und führt eine andere nach rechts weiter, muss die erste weiter
    /// links liegen, sonst lägen sie übereinander. Widersprechen sich diese Bedingungen, wird ein Stamm in zwei Teile versetzt.
    /// </summary>
    internal static class ChannelRouter
    {
        // In Zeicheneinheiten: So viel längere Leitungen ist es wert, eine Kreuzung oder einen Knick zu vermeiden
        private const int CostPerCrossing = 400;
        private const int CostPerTrunk = 40;

        public static RoutedChannel Route(List<NetPart> channel)
        {
            var trunks = channel
                .Select(p => new Trunk(p, p.Left.Select(e => e.Y), p.Right.Select(e => e.Y)))
                .Where(t => t.Top < t.Bottom)
                .ToList();
            var result = trunks.ToDictionary(t => t.Part);

            SplitContradictions(trunks);
            int trackCount = AssignTracks(trunks);
            return new RoutedChannel(result, trackCount, GetCost(channel, result, trunks));
        }

        /// <summary>Zählt die gezeichneten Kreuzungen und die Länge der senkrechten Stücke.</summary>
        private static long GetCost(List<NetPart> channel, Dictionary<NetPart, Trunk> routed, List<Trunk> trunks)
        {
            var straight = channel.Where(p => !routed.ContainsKey(p)).Select(p => p.Left[0].Y).Order().ToList();
            long crossings = trunks.Sum(t => CountInside(straight, t.Top, t.Bottom));
            for (int a = 0; a < trunks.Count; a++)
            {
                for (int b = a + 1; b < trunks.Count; b++)
                {
                    if (trunks[a].Overlaps(trunks[b]))
                        crossings += trunks[a].Track < trunks[b].Track ? CountCrossings(trunks[a], trunks[b]) : CountCrossings(trunks[b], trunks[a]);
                }
            }

            return (crossings * CostPerCrossing) + trunks.Sum(t => CostPerTrunk + t.Bottom - t.Top);
        }

        /// <summary>Für jeden Stamm die Stämme, die links von ihm liegen müssen.</summary>
        private static List<Trunk>[] FindRequired(List<Trunk> trunks)
        {
            // Auf der Höhe eines Versatzes gibt es keine fremden Enden, dort zählt nur die Reihenfolge der beiden Teile
            var firstParts = trunks.Where(t => t.Continuation != null).ToDictionary(t => t.Continuation!);
            var arriving = trunks.Where(t => !firstParts.ContainsKey(t))
                .SelectMany(t => t.Left.Select(y => (y, t)))
                .ToDictionary(p => p.y, p => p.t);
            return trunks.Select(t => t.Right
                .Select(y => arriving.GetValueOrDefault(y))
                .Append(firstParts.GetValueOrDefault(t))
                .OfType<Trunk>()
                .Where(other => other != t)
                .Distinct()
                .ToList()).ToArray();
        }

        private static void SplitContradictions(List<Trunk> trunks)
        {
            var usedJogs = new HashSet<int>();
            var remaining = trunks.Zip(FindRequired(trunks)).ToDictionary(p => p.First, p => p.Second.ToHashSet());
            var followers = remaining.SelectMany(r => r.Value.Select(required => (required, r.Key))).ToLookup(p => p.required, p => p.Key);
            var ready = new Queue<Trunk>(trunks.Where(t => remaining[t].Count == 0));
            while (remaining.Count > 0)
            {
                while (ready.TryDequeue(out var trunk))
                {
                    if (remaining.Remove(trunk))
                        Release(trunk);
                }

                if (remaining.Count == 0)
                    return;

                // Jeder übrige Stamm wartet auf einen anderen: Rückwärts gelangt man sicher auf einen Kreis
                var visited = new HashSet<Trunk>();
                var current = trunks.First(remaining.ContainsKey);
                while (visited.Add(current))
                    current = remaining[current].MinBy(trunks.IndexOf)!;

                // Der linke Teil wartet auf niemanden, der rechte hält niemanden auf
                int middle = (current.Top + current.Bottom) / 2 / CircuitLayout.GateGrid * CircuitLayout.GateGrid;
                int jog = Enumerable.Range(0, int.MaxValue)
                    .Select(i => middle + (CircuitLayout.GateGrid / 2) + (i % 2 == 0 ? i / 2 : -(i + 1) / 2) * CircuitLayout.GateGrid)
                    .First(usedJogs.Add);
                current.Continuation = new Trunk(current.Part, [jog], current.Right);
                current.Right.Clear();
                current.Right.Add(jog);
                current.JogY = jog;
                trunks.Insert(trunks.IndexOf(current) + 1, current.Continuation);
                remaining.Remove(current);
                Release(current);
            }

            void Release(Trunk trunk)
            {
                foreach (var follower in followers[trunk])
                {
                    if (remaining.TryGetValue(follower, out var required) && required.Remove(trunk) && required.Count == 0)
                        ready.Enqueue(follower);
                }
            }
        }

        /// <summary>
        /// Reiht die Stämme so, dass wenige waagerechte Stücke fremde Stämme kreuzen, und schiebt sie dann so weit wie
        /// möglich nach links.
        /// </summary>
        private static int AssignTracks(List<Trunk> trunks)
        {
            int count = trunks.Count;
            var score = new int[count];
            var gain = new int[count, count];
            for (int a = 0; a < count; a++)
            {
                for (int b = a + 1; b < count; b++)
                {
                    if (!trunks[a].Overlaps(trunks[b]))
                        continue;

                    // Positiv: a links von b kostet mehr als umgekehrt
                    int difference = CountCrossings(trunks[a], trunks[b]) - CountCrossings(trunks[b], trunks[a]);
                    gain[a, b] = difference;
                    gain[b, a] = -difference;
                    score[a] += difference;
                    score[b] -= difference;
                }
            }

            var indexes = trunks.Select((t, i) => (t, i)).ToDictionary(p => p.t, p => p.i);
            var waiting = new int[count];
            var followers = trunks.Select(_ => new List<int>()).ToArray();
            var required = FindRequired(trunks);
            for (int i = 0; i < count; i++)
            {
                waiting[i] = required[i].Count;
                foreach (var left in required[i])
                    followers[indexes[left]].Add(i);
            }

            var placed = new List<Trunk>(count);
            var isPlaced = new bool[count];
            int trackCount = 0;
            for (int n = 0; n < count; n++)
            {
                int next = -1;
                for (int i = 0; i < count; i++)
                {
                    if (!isPlaced[i] && waiting[i] == 0 && (next < 0 || score[i] < score[next]))
                        next = i;
                }

                var trunk = trunks[next];
                foreach (var left in placed)
                {
                    if (left.Track >= trunk.Track && left.Overlaps(trunk))
                        trunk.Track = left.Track + 1;
                }

                trackCount = Math.Max(trackCount, trunk.Track + 1);
                placed.Add(trunk);
                isPlaced[next] = true;
                foreach (int follower in followers[next])
                    waiting[follower]--;
                for (int i = 0; i < count; i++)
                    score[i] -= gain[i, next];
            }

            return trackCount;
        }

        /// <summary>Kreuzungen, wenn der erste Stamm links vom zweiten liegt.</summary>
        private static int CountCrossings(Trunk left, Trunk right) =>
            CountInside(right.Left, left.Top, left.Bottom) + CountInside(left.Right, right.Top, right.Bottom);

        private static int CountInside(List<int> sorted, int top, int bottom)
        {
            int from = sorted.BinarySearch(top + 1);
            int to = sorted.BinarySearch(bottom);
            return Math.Max(0, (to < 0 ? ~to : to) - (from < 0 ? ~from : from));
        }
    }
}
