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
