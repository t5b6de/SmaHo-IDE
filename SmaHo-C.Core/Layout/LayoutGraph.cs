using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.Layout
{
    /// <summary>Gatter oder Stelle, an der eine Leitung eine Spalte durchquert.</summary>
    internal sealed class LayoutNode(int index, GateDocument? gate)
    {
        /// <summary>Bei Gattern der Index in <see cref="LayoutGraph.Gates"/>, bei Durchgängen der des Gatters an der Quelle.</summary>
        public int Index { get; } = index;

        /// <summary>Null bei einem Durchgang.</summary>
        public GateDocument? Gate { get; } = gate;

        public bool IsGate => Gate != null;
        public bool IsInput => Gate?.Type is GateType.DIn or GateType.VIn;
        public bool IsOutput => Gate?.Type is GateType.DOut or GateType.VOut or GateType.Led;

        public int Column { get; set; }

        /// <summary>Zeile einer umbrochenen, sehr langen Schaltung; sonst 0.</summary>
        public int Band { get; set; }

        /// <summary>Platz in der Spalte von oben.</summary>
        public int Order { get; set; }

        /// <summary>Oberkante des Gatters oder Höhe des Durchgangs.</summary>
        public int Y { get; set; }

        /// <summary>Leitungsenden am linken und rechten Rand.</summary>
        public List<LayoutEnd> LeftEnds { get; } = [];

        /// <inheritdoc cref="LeftEnds"/>
        public List<LayoutEnd> RightEnds { get; } = [];
    }

    /// <summary>Ende einer Leitung am Rand einer Spalte.</summary>
    /// <param name="Pin">Globaler Anschlussindex, -1 bei einem Durchgang.</param>
    internal sealed record LayoutEnd(LayoutNode Node, int Pin, int Offset)
    {
        public int Y => Node.Y + Offset;

        /// <summary>Platz in der Spalte, feiner als <see cref="LayoutNode.Order"/>.</summary>
        public int Rank => (Node.Order * 128) + Offset;

        /// <summary>Abschnitt der Leitung im Kanal neben der Spalte.</summary>
        public NetPart Part { get; set; } = null!;

        public bool IsOnLeftColumn { get; set; }

        /// <summary>
        /// Hier kehrt die Leitung neben der Quelle um und läuft zurück. Die Ziele rechts gehören zur Quelle, nicht zur Rückführung.
        /// </summary>
        public bool IsReturn => IsOnLeftColumn && !Node.IsGate && Node.Column == Part.Net.Source.Node.Column;

        /// <summary>Enden auf der anderen Seite des Kanals, nach denen sich dieses in Reihenfolge und Höhe richtet.</summary>
        public IReadOnlyList<LayoutEnd> Opposite => !IsOnLeftColumn ? Part.Arriving : IsReturn ? [] : Part.Right;
    }

    /// <summary>Teil eines Netzes in einem Kanal.</summary>
    internal sealed class NetPart(LayoutNet net)
    {
        public LayoutNet Net { get; } = net;

        /// <summary>Enden an der Spalte links des Kanals.</summary>
        public List<LayoutEnd> Left { get; } = [];

        /// <summary>Enden an der Spalte rechts des Kanals.</summary>
        public List<LayoutEnd> Right { get; } = [];

        /// <summary><see cref="Left"/> ohne die Rückführung.</summary>
        public List<LayoutEnd> Arriving { get; } = [];

        /// <summary>Anzahl der Verbindungen zwischen beiden Seiten, mindestens 1.</summary>
        public int Branches => Math.Max(1, Arriving.Count * Right.Count);

        /// <summary>
        /// Gewicht einer Kreuzung mit einer einzelnen Verbindung. Eine fremde Leitung kreuzt den gemeinsamen Stamm nur einmal,
        /// auch wenn dahinter viele Ziele liegen.
        /// </summary>
        public int CrossingWeight { get; set; } = 1;
    }

    internal sealed class LayoutNet((LayoutNode Node, int Pin) source, List<(LayoutNode Node, int Pin)> sinks)
    {
        public (LayoutNode Node, int Pin) Source { get; } = source;
        public List<(LayoutNode Node, int Pin)> Sinks { get; } = sinks;
    }

    /// <summary>Spalten aus Gattern und Durchgängen, dazwischen Kanäle für die senkrechten Leitungsstücke.</summary>
    internal sealed class LayoutGraph
    {
        public LayoutGraph(Circuit circuit)
        {
            Gates = circuit.Gates.Select((g, i) => new LayoutNode(i, g)).ToList();
            var nodes = Gates.ToDictionary(n => (n.Gate!.Type, n.Gate.Id!.Value));
            Nets = circuit.Nets.Select(net => new LayoutNet(
                (nodes[(net.Source.GateType, net.Source.GateId)], GatePinLayout.Get(net.Source.GateType).InputCount + net.Source.Pin),
                net.Sinks.Select(s => (nodes[(s.GateType, s.GateId)], s.Pin)).ToList())).ToList();
        }

        public List<LayoutNode> Gates { get; }
        public List<LayoutNet> Nets { get; }

        /// <summary>Knoten je Spalte von oben nach unten.</summary>
        public List<LayoutNode>[] Columns { get; private set; } = [];

        /// <summary>Kanal i liegt links von Spalte i, der letzte rechts der letzten Spalte.</summary>
        public List<NetPart>[] Channels { get; private set; } = [];

        /// <summary>
        /// Legt Durchgänge und Kanäle an, sobald die Spalten der Gatter feststehen. Ein Netz belegt jeden Kanal zwischen
        /// Quelle und Zielen genau einmal. Liegt ein Ziel in der Spalte der Quelle oder davor, läuft die Leitung rechts der
        /// Quelle herum und durch deren Spalte zurück; Rückkopplungen brauchen daher keinen Sonderfall.
        /// </summary>
        public void BuildColumns()
        {
            int count = Gates.Max(g => g.Column) + 1;
            Columns = Enumerable.Range(0, count).Select(_ => new List<LayoutNode>()).ToArray();
            Channels = Enumerable.Range(0, count + 1).Select(_ => new List<NetPart>()).ToArray();
            foreach (var gate in Gates)
                Columns[gate.Column].Add(gate);

            foreach (var net in Nets)
            {
                int start = net.Source.Node.Column + 1;
                int first = Math.Min(start, net.Sinks.Min(s => s.Node.Column));
                int last = Math.Max(start, net.Sinks.Max(s => s.Node.Column));
                var parts = Enumerable.Range(first, last - first + 1).Select(_ => new NetPart(net)).ToArray();
                AddEnd(net.Source.Node, net.Source.Pin, parts[start - first], isOnLeftColumn: true);
                foreach (var (node, pin) in net.Sinks)
                    AddEnd(node, pin, parts[node.Column - first], isOnLeftColumn: false);

                for (int column = first; column < last; column++)
                {
                    var passage = new LayoutNode(net.Source.Node.Index, null) { Column = column, Band = net.Source.Node.Band };
                    Columns[column].Add(passage);
                    AddEnd(passage, -1, parts[column - first], isOnLeftColumn: false);
                    AddEnd(passage, -1, parts[column - first + 1], isOnLeftColumn: true);
                }

                for (int i = 0; i < parts.Length; i++)
                    Channels[first + i].Add(parts[i]);
            }
        }

        private static void AddEnd(LayoutNode node, int pin, NetPart part, bool isOnLeftColumn)
        {
            int offset = node.Gate == null ? 0 : GateGeometry.GetPinOffset(node.Gate.Type, pin);
            var end = new LayoutEnd(node, pin, offset) { Part = part, IsOnLeftColumn = isOnLeftColumn };
            (isOnLeftColumn ? part.Left : part.Right).Add(end);
            (isOnLeftColumn ? node.RightEnds : node.LeftEnds).Add(end);
            if (isOnLeftColumn && !end.IsReturn)
                part.Arriving.Add(end);
        }
    }
}
