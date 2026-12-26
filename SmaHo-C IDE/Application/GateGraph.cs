using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.ViewModels;

namespace SmaHo_C_IDE.Application
{
    /// <summary>
    /// Gerichteter Signalfluss zwischen Gattern über alle Seiten, einschließlich der Verbindungen über Signal-Flaggen.
    /// Dient der Erkennung von Rückkopplungen.
    /// </summary>
    public class GateGraph
    {
        private readonly Dictionary<LogicGateBaseViewModel, HashSet<LogicGateBaseViewModel>> _targets = [];

        /// <summary>Nummer der Schleife je beteiligtem Gatter; null, solange nicht ermittelt.</summary>
        private Dictionary<LogicGateBaseViewModel, int>? _loops;

        public void Add(LogicGateBaseViewModel from, LogicGateBaseViewModel to)
        {
            if (!_targets.TryGetValue(from, out var targets))
            {
                targets = [];
                _targets[from] = targets;
            }

            targets.Add(to);
            _loops = null;
        }

        /// <summary>
        /// Wie <see cref="ClosesCycle"/>, aber nur für ein bereits eingetragenes Netz. Die Schleifen werden einmal für den
        /// ganzen Graphen ermittelt; eine eigene Suche je Netz wäre bei vielen Gattern nach jeder Änderung spürbar.
        /// </summary>
        public bool IsInCycle(LogicGateBaseViewModel driver, IEnumerable<LogicGateBaseViewModel> inputs)
        {
            _loops ??= FindLoops();
            return _loops.TryGetValue(driver, out int loop)
                && inputs.Any(input => _loops.TryGetValue(input, out int other) && other == loop);
        }

        private Dictionary<LogicGateBaseViewModel, int> FindLoops()
        {
            var nodes = _targets.Keys.Concat(_targets.Values.SelectMany(t => t)).Where(g => !g.Model.IsSequential).Distinct().ToList();
            var successors = nodes.ToDictionary(
                g => g,
                g => _targets.TryGetValue(g, out var targets) ? targets.Where(t => !t.Model.IsSequential).ToHashSet() : []);

            return LoopFinder.Find(nodes, successors)
                .SelectMany((loop, index) => loop.Select(gate => (Gate: gate, Index: index)))
                .ToDictionary(l => l.Gate, l => l.Index);
        }

        /// <summary>
        /// True, wenn ein Netz von <paramref name="driver"/> zu <paramref name="inputs"/> Teil einer Schleife ohne
        /// Speicherglied ist bzw. würde. Schleifen über FF, Verzögerung oder MDS sind unkritisch.
        /// </summary>
        public bool ClosesCycle(LogicGateBaseViewModel driver, IEnumerable<LogicGateBaseViewModel> inputs)
        {
            return !driver.Model.IsSequential
                && inputs.Any(input => ReferenceEquals(input, driver) || IsReachable(input, driver));
        }

        private bool IsReachable(LogicGateBaseViewModel start, LogicGateBaseViewModel target)
        {
            var visited = new HashSet<LogicGateBaseViewModel> { start };
            var queue = new Queue<LogicGateBaseViewModel>();
            queue.Enqueue(start);

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();

                // Speicherglieder entkoppeln Ein- und Ausgang: Pfade über sie bilden keine kombinatorische Schleife.
                if (current.Model.IsSequential || !_targets.TryGetValue(current, out var neighbors))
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
    }
}
