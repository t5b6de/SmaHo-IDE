using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.ViewModels.Routing;
using SmaHo_C_IDE.Views.Controls;
using System.Windows;

namespace SmaHo_C_IDE.Application
{
    /// <summary>
    /// Verschiebt Gatter, Texte und Rahmen als starre Gruppe. Leitungen zwischen den Gattern wandern samt Knicken und
    /// Verzweigungen unverändert mit; nach außen führende passen sich über ihre Endknoten an.
    /// </summary>
    internal sealed class ElementMoveSession
    {
        private readonly List<(IPageElement Element, Point Start)> _elements;
        private readonly List<(JunctionNetNode Junction, Point Start)> _junctions;
        private readonly IReadOnlySet<NetSegment> _innerSegments;

        /// <param name="elements">Alles, was sich bewegt, einschließlich des Inhalts von Rahmen.</param>
        public ElementMoveSession(IEnumerable<IPageElement> elements, NetGraphManager nets)
        {
            _elements = elements.Select(e => (e, e.Position)).ToList();

            var wires = nets.FindInnerWires(_elements.Select(e => e.Element).OfType<LogicGateBaseControl>().Select(g => g.ViewModel).ToHashSet());
            _junctions = wires.Junctions.Select(j => (j, j.Position)).ToList();
            _innerSegments = wires.Segments;

            foreach (var segment in _innerSegments)
                segment.BeginRigidMove();
        }

        /// <param name="offset">Verschiebung gegenüber dem Beginn, nicht gegenüber dem letzten Aufruf.</param>
        public void MoveTo(Vector offset)
        {
            foreach (var (element, start) in _elements)
            {
                Point position = DrawingGrid.Clean(start + offset);
                element.SetPosition(position.X, position.Y);
            }

            foreach (var (junction, start) in _junctions)
                junction.SetPosition(DrawingGrid.Clean(start + offset));

            // Zuletzt, weil die Enden auf den bereits verschobenen Knoten liegen
            foreach (var segment in _innerSegments)
                segment.MoveRigidly(offset);
        }

        public void End()
        {
            foreach (var segment in _innerSegments)
                segment.EndRigidMove();
        }
    }
}
