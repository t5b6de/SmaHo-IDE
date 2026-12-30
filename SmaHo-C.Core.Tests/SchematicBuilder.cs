using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.Core.Tests
{
    /// <summary>Baut kleine Schaltpläne für Tests. Die Gatterverweise beginnen auf jeder Seite wieder bei 0.</summary>
    internal sealed class SchematicBuilder
    {
        public ProjectDocument Document { get; } = new();

        public PageBuilder AddPage()
        {
            // Absichtlich gleiche Namen: Sie taugen nicht als Verweis
            var page = new PageDocument { Title = "Seite" };
            Document.Pages.Add(page);
            return new PageBuilder(page);
        }
    }

    internal sealed class PageBuilder(PageDocument page)
    {
        public PageDocument Page { get; } = page;

        public GateDocument Add(GateType type, int? id, ushort? time1 = null, ushort? time2 = null)
        {
            var gate = new GateDocument { Key = Page.Gates.Count, Type = type, Id = id, Time1 = time1, Time2 = time2 };
            Page.Gates.Add(gate);
            return gate;
        }

        public GateDocument AddSource(string? signal) => AddFlag(GateType.SignalSource, signal);

        public GateDocument AddTarget(string? signal) => AddFlag(GateType.SignalTarget, signal);

        /// <summary>Verbindet alle Anschlüsse über einen gemeinsamen Verzweigungspunkt.</summary>
        public NetDocument Wire(params EndpointDocument[] pins)
        {
            var net = new NetDocument { Junctions = [new JunctionDocument { Key = 0 }] };
            foreach (var pin in pins)
                net.Segments.Add(new SegmentDocument { From = pin, To = new EndpointDocument { Junction = 0 } });

            Page.Nets.Add(net);
            return net;
        }

        /// <summary>Beispielschaltung aus eeprom-speicherlayout.md §7.</summary>
        public void AddFirmwareExample()
        {
            var i0 = Add(GateType.DIn, 0);
            var i1 = Add(GateType.DIn, 1);
            var i2 = Add(GateType.DIn, 2);
            var i3 = Add(GateType.DIn, 3);
            var toggle = Add(GateType.TFlipFlop, 0);
            var and = Add(GateType.And, 1);
            var stairLight = Add(GateType.DelayStairLight, 0, time1: 1800);
            var q0 = Add(GateType.DOut, 0);
            var q1 = Add(GateType.DOut, 1);
            var q2 = Add(GateType.DOut, 2);
            var vq0 = Add(GateType.VOut, 0);
            Wire(i0.Out(), toggle.In());
            Wire(vq0.In(), toggle.Out(), q0.In());
            Wire(i1.Out(), stairLight.In());
            Wire(stairLight.Out(), q1.In());
            Wire(i2.Out(), and.In(0));
            Wire(i3.Out(), and.In(1));
            Wire(and.Out(), q2.In());
        }

        /// <summary>Volle Pools mit zufälligen Verbindungen, Schleifen nur über Speicherglieder.</summary>
        public void AddFullRandomCircuit(int seed)
        {
            var random = new Random(seed);
            var types = Enum.GetValues<GateType>().Where(t => GatePool.Find(t) != null).ToList();
            var gates = new List<GateDocument>();
            foreach (var pool in types.GroupBy(GatePool.Get))
            {
                // Nicht aufsteigend, damit die Reihenfolge der Datei keine Rolle spielt
                foreach (int id in Enumerable.Range(0, pool.Key.Count).OrderBy(_ => random.Next()))
                    gates.Add(Add(pool.ElementAt(random.Next(pool.Count())), id, (ushort)random.Next(54001), (ushort)random.Next(54001)));
            }

            var outputs = gates.SelectMany((g, i) => Enumerable.Range(0, GatePinLayout.Get(g.Type).OutputCount).Select(o => (Rank: i, Gate: g, Pin: g.Out(o)))).ToList();
            var branched = outputs.OrderBy(_ => random.Next()).Take(20).ToList();
            var free = new Queue<(int Rank, GateDocument Gate, EndpointDocument Pin)>(outputs.Except(branched).OrderBy(_ => random.Next()));
            var wires = new Dictionary<EndpointDocument, List<EndpointDocument>>();
            for (int rank = 0; rank < gates.Count; rank++)
            {
                for (int i = 0; i < GatePinLayout.Get(gates[rank].Type).InputCount; i++)
                {
                    var source = random.Next(4) == 0 || free.Count == 0 ? branched[random.Next(branched.Count)] : free.Dequeue();
                    if (!LogicGateBaseModel.IsSequentialType(source.Gate.Type) && source.Rank >= rank)
                        continue;
                    if (!wires.TryGetValue(source.Pin, out var sinks))
                        wires.Add(source.Pin, sinks = []);
                    if (sinks.Count < 32) // höchstens drei Verteiler je Quelle
                        sinks.Add(gates[rank].In(i));
                }
            }

            int lists = 0;
            foreach (var (source, sinks) in wires)
            {
                int needed = sinks.Count <= 1 ? 0 : (sinks.Count + 13) / 15;
                if (lists + needed > 45)
                    sinks.RemoveRange(1, sinks.Count - 1);
                else
                    lists += needed;
                Wire([source, .. sinks]);
            }
        }

        private GateDocument AddFlag(GateType type, string? signal)
        {
            var flag = Add(type, null);
            flag.Signal = signal;
            return flag;
        }
    }

    internal static class GateDocumentExtensions
    {
        public static EndpointDocument In(this GateDocument gate, int index = 0) => new() { Gate = gate.Key, Pin = index };

        public static EndpointDocument Out(this GateDocument gate, int index = 0) =>
            new() { Gate = gate.Key, Pin = GatePinLayout.Get(gate.Type).InputCount + index };
    }
}
