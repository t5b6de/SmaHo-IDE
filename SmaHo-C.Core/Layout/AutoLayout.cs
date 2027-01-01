using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.Layout
{
    /// <summary>
    /// Ordnet eine Schaltung ohne Positionen an, wie sie der <see cref="EepromDecoder"/> liefert. Zusammenhängendes bleibt auf
    /// einer Zeichnung, kleine Schaltungen teilen sich eine. Gleiche Eingaben ergeben immer dasselbe Ergebnis.
    /// </summary>
    public static class AutoLayout
    {
        /// <summary>
        /// Nutzbare Fläche eines Blattes A3 quer im Maßstab 1:1 mit Schriftfeld (<c>SheetFormat.DrawingArea</c> der IDE)
        /// in Zeicheneinheiten.
        /// </summary>
        public const int SheetWidth = 1600;

        /// <inheritdoc cref="SheetWidth"/>
        public const int SheetHeight = 1048;

        /// <summary>Deutlich mehr als zwischen den Gattern einer Schaltung.</summary>
        private const int CircuitGap = 32;

        private const int StackGap = 100;

        /// <summary>Die Eingabe bleibt unverändert.</summary>
        /// <param name="project">Projekt aus <see cref="EepromDecodeResult.Project"/>: eine Zeichnung mit allen Gattern.</param>
        /// <param name="netlist">Verbindungen dazu aus <see cref="EepromDecodeResult.Netlist"/>.</param>
        public static ProjectDocument Arrange(ProjectDocument project, Netlist netlist)
        {
            var circuits = FindCircuits(project.Pages.SelectMany(p => p.Gates), netlist);
            if (circuits.Count == 0)
            {
                var empty = ProjectDocument.CreateEmpty(project.Settings with { });
                empty.IoNames.AddRange(project.IoNames);
                return empty;
            }

            var pages = new List<PageBuilder>();
            PageBuilder? shared = null;
            foreach (var circuit in circuits.Select(CircuitLayout.Create))
            {
                if (circuit.Width > SheetWidth || circuit.Height > SheetHeight)
                {
                    // Die angefangene Zeichnung nimmt weiterhin kleine Schaltungen auf
                    pages.Add(new PageBuilder());
                    pages[^1].Add(circuit, 0, 0);
                }
                else if (shared == null || !shared.TryStack(circuit))
                {
                    shared = new PageBuilder();
                    shared.TryStack(circuit);
                    pages.Add(shared);
                }
            }

            return new ProjectDocument
            {
                Settings = project.Settings with { },
                IoNames = [.. project.IoNames],
                Pages = pages.Select((p, i) => p.Build($"Zeichnung {i + 1}")).ToList()
            };
        }

        /// <summary>
        /// Elektrisch zusammenhängende Gruppen, geordnet nach ihrem niedrigsten Eingang. Gruppen ohne Eingang folgen danach.
        /// </summary>
        private static List<Circuit> FindCircuits(IEnumerable<GateDocument> documents, Netlist netlist)
        {
            // Diese Reihenfolge ist die Grundlage aller weiteren Entscheidungen
            var gates = documents.OrderBy(g => GetRank(g.Type)).ThenBy(g => g.Id).ThenBy(g => g.Type).ToList();
            var indexes = gates.Select((g, i) => (g, i)).ToDictionary(p => (p.g.Type, p.g.Id!.Value), p => p.i);
            var parents = Enumerable.Range(0, gates.Count).ToArray();
            var nets = netlist.Sources.Where(s => s.Sinks.Count > 0).ToList();
            foreach (var (source, sinks) in nets)
            {
                foreach (var sink in sinks)
                {
                    int a = FindRoot(GetIndex(source)), b = FindRoot(GetIndex(sink));
                    parents[Math.Max(a, b)] = Math.Min(a, b);
                }
            }

            // Die Wurzel ist das erste Gatter der Gruppe und damit der niedrigste Eingang
            var circuits = new SortedDictionary<int, Circuit>();
            for (int i = 0; i < gates.Count; i++)
            {
                int root = FindRoot(i);
                if (!circuits.TryGetValue(root, out var circuit))
                    circuits.Add(root, circuit = new Circuit([], []));
                circuit.Gates.Add(gates[i]);
            }

            foreach (var net in nets.OrderBy(n => GetIndex(n.Source)).ThenBy(n => n.Source.Pin))
            {
                var sinks = net.Sinks.OrderBy(GetIndex).ThenBy(s => s.Pin).ToList();
                circuits[FindRoot(GetIndex(net.Source))].Nets.Add(net with { Sinks = sinks });
            }

            return [.. circuits.Values];

            int GetIndex(NetlistPin pin) => indexes[(pin.GateType, pin.GateId)];

            int FindRoot(int index)
            {
                while (parents[index] != index)
                    index = parents[index] = parents[parents[index]];
                return index;
            }
        }

        private static int GetRank(GateType type) => type switch
        {
            GateType.DIn => 0,
            GateType.VIn => 1,
            GateType.DOut => 3,
            GateType.VOut => 4,
            GateType.Led => 5,
            _ => 2
        };

        /// <summary>Füllt eine Zeichnung: Schaltungen untereinander, neben einem vollen Stapel beginnt der nächste.</summary>
        private sealed class PageBuilder
        {
            private readonly PageDocument _page = new();
            private int _stackX;
            private int _stackWidth;
            private int _bottom;

            public bool TryStack(ArrangedCircuit circuit)
            {
                int x = _stackX;
                int y = _bottom == 0 ? 0 : RoundUp(_bottom + CircuitGap);
                int width = Math.Max(_stackWidth, circuit.Width);
                if (y + circuit.Height > SheetHeight)
                {
                    x = RoundUp(_stackX + _stackWidth + StackGap);
                    y = 0;
                    width = circuit.Width;
                }

                if (x + width > SheetWidth)
                    return false;

                Add(circuit, x, y);
                (_stackX, _stackWidth, _bottom) = (x, width, y + circuit.Height);
                return true;
            }

            /// <summary>Gatterverweise gelten je Zeichnung und werden neu vergeben.</summary>
            public void Add(ArrangedCircuit circuit, int x, int y)
            {
                int firstKey = _page.Gates.Count;
                foreach (var (gate, position) in circuit.Gates)
                {
                    _page.Gates.Add(new GateDocument
                    {
                        Key = _page.Gates.Count,
                        Type = gate.Type,
                        Id = gate.Id,
                        X = position.X + x,
                        Y = position.Y + y,
                        Time1 = gate.Time1,
                        Time2 = gate.Time2
                    });
                }

                foreach (var net in circuit.Nets)
                {
                    foreach (var junction in net.Junctions)
                        (junction.X, junction.Y) = (junction.X + x, junction.Y + y);
                    foreach (var segment in net.Segments)
                    {
                        segment.From.Gate += firstKey;
                        segment.To.Gate += firstKey;
                        segment.Points = segment.Points.Select(p => new PointDocument(p.X + x, p.Y + y)).ToList();
                    }

                    _page.Nets.Add(net);
                }
            }

            public PageDocument Build(string title)
            {
                _page.Title = title;
                return _page;
            }

            private static int RoundUp(int value) => (value + CircuitLayout.GateGrid - 1) / CircuitLayout.GateGrid * CircuitLayout.GateGrid;
        }
    }

    /// <summary>Elektrisch zusammenhängender Teil des Projekts, Gatter und Netze in fester Reihenfolge, Eingänge zuerst.</summary>
    internal sealed record Circuit(List<GateDocument> Gates, List<NetlistSource> Nets);

    /// <summary>
    /// Fertig angeordnete Schaltung mit der linken oberen Ecke im Ursprung. Die Gatterverweise der Netze sind die
    /// Indizes in <paramref name="Gates"/>.
    /// </summary>
    internal sealed record ArrangedCircuit(
        IReadOnlyList<(GateDocument Gate, PointDocument Position)> Gates, IReadOnlyList<NetDocument> Nets, int Width, int Height);
}
