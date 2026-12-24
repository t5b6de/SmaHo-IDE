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

        public void Add(LogicGateBaseViewModel from, LogicGateBaseViewModel to)
        {
            if (!_targets.TryGetValue(from, out var targets))
            {
                targets = [];
                _targets[from] = targets;
            }

            targets.Add(to);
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
