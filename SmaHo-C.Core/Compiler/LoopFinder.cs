namespace SmaHo_C_IDE.Compiler
{
    /// <summary>Sucht Schleifen in einem gerichteten Graphen. Ohne Rekursion, damit lange Ketten den Stapel nicht überlaufen lassen.</summary>
    internal static class LoopFinder
    {
        /// <summary>
        /// Gruppen von Knoten, die sich gegenseitig erreichen (starke Zusammenhangskomponenten nach Kosaraju).
        /// Schleifen mit gemeinsamen Knoten bilden eine Gruppe; die Knoten stehen in Signalrichtung ab dem ersten der Eingabe.
        /// </summary>
        public static List<List<T>> Find<T>(IReadOnlyList<T> nodes, IReadOnlyDictionary<T, HashSet<T>> successors)
            where T : class
        {
            var predecessors = nodes.ToDictionary(n => n, _ => new HashSet<T>());
            foreach (var node in nodes)
            {
                foreach (var next in successors[node])
                    predecessors[next].Add(node);
            }

            var finished = new List<T>();
            var visited = new HashSet<T>();
            foreach (var node in nodes)
                Visit(node, successors, visited, _ => { }, finished.Add);

            var groups = new List<HashSet<T>>();
            visited.Clear();
            foreach (var node in Enumerable.Reverse(finished))
            {
                var group = new HashSet<T>();
                Visit(node, predecessors, visited, n => group.Add(n), _ => { });
                if (group.Count > 1 || (group.Count == 1 && successors[node].Contains(node)))
                    groups.Add(group);
            }

            var groupOf = groups.SelectMany(g => g.Select(n => (Node: n, Group: g))).ToDictionary(p => p.Node, p => p.Group);
            var loops = new List<List<T>>();
            var listed = new HashSet<T>();
            foreach (var node in nodes)
            {
                if (!groupOf.TryGetValue(node, out var group) || listed.Contains(node))
                    continue;

                var inside = group.ToDictionary(n => n, n => successors[n].Where(group.Contains).ToHashSet());
                var loop = new List<T>();
                Visit(node, inside, listed, loop.Add, _ => { });
                loops.Add(loop);
            }

            return loops;
        }

        /// <summary>Tiefensuche ab <paramref name="start"/>.</summary>
        private static void Visit<T>(T start, IReadOnlyDictionary<T, HashSet<T>> edges, HashSet<T> visited, Action<T> onEnter, Action<T> onLeave)
            where T : class
        {
            if (!visited.Add(start))
                return;

            onEnter(start);
            var path = new Stack<(T Node, IEnumerator<T> Next)>();
            path.Push((start, edges[start].AsEnumerable().GetEnumerator()));
            while (path.TryPeek(out var current))
            {
                if (!current.Next.MoveNext())
                {
                    onLeave(current.Node);
                    path.Pop();
                }
                else if (visited.Add(current.Next.Current))
                {
                    onEnter(current.Next.Current);
                    path.Push((current.Next.Current, edges[current.Next.Current].AsEnumerable().GetEnumerator()));
                }
            }
        }
    }
}
