using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.ViewModels.Routing;
using SmaHo_C_IDE.Views.Controls;
using System.Windows;

namespace SmaHo_C_IDE.Application
{
    /// <summary>
    /// Verschiebt ein oder mehrere Gatter als starre Gruppe. Leitungen zwischen ihnen wandern samt Knicken und
    /// Verzweigungen unverändert mit; nach außen führende passen sich über ihre Endknoten an.
    /// </summary>
    internal sealed class GateMoveSession
    {
        private readonly List<(LogicGateBaseControl Gate, Point Start)> _gates;
        private readonly List<(JunctionNetNode Junction, Point Start)> _junctions;
        private readonly IReadOnlySet<NetSegment> _innerSegments;

        public int GateCount => _gates.Count;

        public GateMoveSession(IEnumerable<LogicGateBaseControl> gates, NetGraphManager nets)
        {
            _gates = gates.Select(g => (g, g.ViewModel.CurrentPosition)).ToList();

            var wires = nets.FindInnerWires(_gates.Select(g => g.Gate.ViewModel).ToHashSet());
            _junctions = wires.Junctions.Select(j => (j, j.Position)).ToList();
            _innerSegments = wires.Segments;

            foreach (var segment in _innerSegments)
                segment.BeginRigidMove();
        }

        /// <param name="offset">Verschiebung gegenüber dem Beginn, nicht gegenüber dem letzten Aufruf.</param>
        public void MoveTo(Vector offset)
        {
            foreach (var (gate, start) in _gates)
            {
                Point position = DrawingGrid.Clean(start + offset);
                gate.SetPosition(position.X, position.Y);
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
