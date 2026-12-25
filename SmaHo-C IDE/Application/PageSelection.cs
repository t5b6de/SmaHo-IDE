using SmaHo_C_IDE.Views.Controls;

namespace SmaHo_C_IDE.Application
{
    /// <summary>
    /// Ausgewählte Gatter einer Seite und die Leitungen zwischen ihnen. Reine Anzeige- und Bedienhilfe:
    /// gehört weder zum Projekt noch zum Verlauf und verweist auf Objekte, die nach Undo/Redo ungültig sind.
    /// </summary>
    public sealed class PageSelection
    {
        private readonly IReadOnlyList<LogicGateBaseControl> _pageGates;
        private readonly NetGraphManager _nets;

        /// <summary>Ausgewählte Gatter in der Reihenfolge der Seite.</summary>
        public IReadOnlyList<LogicGateBaseControl> Gates { get; private set; } = [];

        /// <summary>Leitungen zwischen den ausgewählten Gattern; sie gehören automatisch zur Auswahl.</summary>
        public InnerWires Wires { get; private set; } = InnerWires.None;

        public bool IsEmpty => Gates.Count == 0;

        /// <param name="pageGates">Laufend aktuelle Liste aller Gatter der Seite.</param>
        internal PageSelection(IReadOnlyList<LogicGateBaseControl> pageGates, NetGraphManager nets)
        {
            _pageGates = pageGates;
            _nets = nets;
        }

        public void Set(IEnumerable<LogicGateBaseControl> gates)
        {
            var selected = gates.ToHashSet();
            if (selected.SetEquals(Gates))
                return;

            foreach (var gate in _pageGates)
                gate.IsSelected = selected.Contains(gate);

            Gates = _pageGates.Where(selected.Contains).ToList();
            Wires = _nets.FindInnerWires(Gates.Select(g => g.ViewModel).ToHashSet());
            _nets.ShowSelection(Wires);
        }

        public void Add(IEnumerable<LogicGateBaseControl> gates) => Set(Gates.Concat(gates));

        public void Remove(LogicGateBaseControl gate) => Set(Gates.Where(g => !ReferenceEquals(g, gate)));

        public void Clear() => Set([]);
    }
}
