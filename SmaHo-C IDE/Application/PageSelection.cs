using SmaHo_C_IDE.Views.Controls;

namespace SmaHo_C_IDE.Application
{
    /// <summary>
    /// Ausgewählte Gatter, Texte und Rahmen einer Seite und die Leitungen zwischen den Gattern. Reine Anzeige- und
    /// Bedienhilfe: gehört weder zum Projekt noch zum Verlauf und verweist auf Objekte, die nach Undo/Redo ungültig sind.
    /// </summary>
    public sealed class PageSelection
    {
        private readonly Func<IEnumerable<IPageElement>> _getPageElements;
        private readonly NetGraphManager _nets;

        /// <summary>Alles Ausgewählte außer den Leitungen in der Reihenfolge der Seite.</summary>
        public IReadOnlyList<IPageElement> Elements { get; private set; } = [];

        /// <summary>Ausgewählte Gatter in der Reihenfolge der Seite.</summary>
        public IReadOnlyList<LogicGateBaseControl> Gates { get; private set; } = [];

        /// <summary>Leitungen zwischen den ausgewählten Gattern; sie gehören automatisch zur Auswahl.</summary>
        public InnerWires Wires { get; private set; } = InnerWires.None;

        public bool IsEmpty => Elements.Count == 0;

        internal event Action? Changed;

        /// <param name="getPageElements">Liefert alle auswählbaren Elemente der Seite.</param>
        internal PageSelection(Func<IEnumerable<IPageElement>> getPageElements, NetGraphManager nets)
        {
            _getPageElements = getPageElements;
            _nets = nets;
        }

        public void Set(IEnumerable<IPageElement> elements)
        {
            var selected = elements.ToHashSet();
            if (selected.SetEquals(Elements))
                return;

            var pageElements = _getPageElements().ToList();
            foreach (var element in pageElements)
                element.IsSelected = selected.Contains(element);

            Elements = pageElements.Where(selected.Contains).ToList();
            Gates = Elements.OfType<LogicGateBaseControl>().ToList();
            Wires = _nets.FindInnerWires(Gates.Select(g => g.ViewModel).ToHashSet());
            _nets.ShowSelection(Wires);
            Changed?.Invoke();
        }

        public void Clear() => Set([]);
    }
}
