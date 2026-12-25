using SmaHo_C_IDE.Models;

namespace SmaHo_C_IDE.ViewModels
{
    /// <summary>Fundstelle eines platzierten Ein-/Ausgangs; die Seitenangaben gelten wie bei <see cref="SignalLocation"/>.</summary>
    public sealed record IoPortLocation(int PageNumber, string PageTitle, IoGateViewModel Gate)
    {
        /// <summary>Auch bei gleichnamigen Seiten eindeutig.</summary>
        public string PageLabel => $"{PageNumber}: {PageTitle}";
    }

    /// <summary>
    /// Momentaufnahme aller platzierten Ein-/Ausgänge des Projekts samt Zugriff auf die Portnamen,
    /// wird nach jeder Änderung neu erstellt.
    /// </summary>
    public sealed class IoPortDirectory
    {
        private readonly Dictionary<(GateType Type, int Id), IoPortLocation> _placed;
        private readonly Action<IoGateModel, int> _moveToFreePort;

        /// <param name="moveToFreePort">Setzt ein Gatter auf einen freien Port und führt den ID-Pool nach.</param>
        public IoPortDirectory(IEnumerable<IoPortLocation> placed, IoNameTable names, Action<IoGateModel, int> moveToFreePort)
        {
            All = placed.ToList();
            _placed = All.ToDictionary(l => (l.Gate.Model.GateType, l.Gate.Model.Id));
            _moveToFreePort = moveToFreePort;
            Names = names;
        }

        public IReadOnlyList<IoPortLocation> All { get; }

        public IoNameTable Names { get; }

        /// <summary>Gatter, das den Port belegt; null, wenn er frei ist.</summary>
        public IoPortLocation? FindGate(GateType type, int id) => _placed.GetValueOrDefault((type, id));

        /// <summary>
        /// Setzt ein Gatter auf einen anderen Port. Ist dieser belegt, tauschen beide Gatter die Ports.
        /// Namen bleiben bei ihren Ports, Leitungen und Positionen bei ihren Gattern.
        /// </summary>
        public void AssignPort(IoGateViewModel gate, int id)
        {
            int oldId = gate.IoModel.Id;
            if (id == oldId)
                return;

            if (FindGate(gate.IoModel.GateType, id) is { } other)
            {
                // Beide IDs bleiben belegt, der ID-Pool ändert sich nicht
                other.Gate.IoModel.SetPort(oldId);
                gate.IoModel.SetPort(id);
            }
            else
            {
                _moveToFreePort(gate.IoModel, id);
            }
        }
    }
}
