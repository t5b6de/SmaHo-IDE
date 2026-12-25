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
