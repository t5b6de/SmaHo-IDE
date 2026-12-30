using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Layout;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Printing;
using System.Windows.Controls;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Automatisch angeordnete Projekte im Editor. Die Anordnung selbst prüfen die Tests von SmaHo-C.Core.</summary>
    [STATestClass]
    public class AutoLayoutLoadTests
    {
        private readonly SchematicEditor _editor = new(new TabControl()) { Clipboard = new FakeClipboard() };

        [TestMethod]
        public void Voll_heisst_ein_Blatt_A3_quer_in_Originalgroesse()
        {
            var area = new SheetFormat(PaperFormat.A3, IsLandscape: true, ShowTitleBlock: true).DrawingArea;

            Assert.IsLessThanOrEqualTo(area.Width * DrawingGrid.UnitsPerMillimeter, AutoLayout.SheetWidth);
            Assert.IsLessThanOrEqualTo(area.Height * DrawingGrid.UnitsPerMillimeter, AutoLayout.SheetHeight);
        }

        /// <summary>
        /// Der Editor übernimmt Positionen, Verzweigungen und Leitungswege unverändert, auch Rückkopplungen und Durchgänge, und
        /// übersetzt dieselbe Schaltung.
        /// </summary>
        [TestMethod]
        [DataRow(1, 12)]
        [DataRow(2, 60)]
        public void Editor_uebernimmt_die_Anordnung_unveraendert(int seed, int gateCount)
        {
            byte[] image = EepromCompiler.Compile(CreateCircuit(seed, gateCount)).Image!;
            var decoded = EepromDecoder.Decode(image);
            var arranged = AutoLayout.Arrange(decoded.Project!, decoded.Netlist!);

            _editor.LoadProject(arranged);

            var exported = _editor.ExportProject();
            Assert.AreEqual(Describe(arranged), Describe(exported));
            CollectionAssert.AreEqual(image, EepromCompiler.Compile(exported).Image);
        }

        /// <summary>Reihenfolge und Richtung der Leitungsstücke haben keine Bedeutung.</summary>
        private static string Describe(ProjectDocument project) => string.Join("\n", project.Pages.Select(p => string.Join("\n",
            p.Gates.Select(g => $"{g.Type}{g.Id} {g.X} {g.Y}").Order()
                .Concat(p.Nets.Select(n => string.Join(" | ",
                    n.Segments.Select(s => string.Join(" ", IsForward(s.Points) ? s.Points : s.Points.AsEnumerable().Reverse())).Order())).Order()))));

        private static bool IsForward(List<PointDocument> points) => (points[0].X, points[0].Y).CompareTo((points[^1].X, points[^1].Y)) < 0;

        /// <summary>Jeder Eingang der RS-Flipflops hängt an einer beliebigen Quelle: viele Kreuzungen und Rückkopplungen.</summary>
        private static ProjectDocument CreateCircuit(int seed, int gateCount)
        {
            var random = new Random(seed);
            var gates = Enumerable.Range(0, gateCount).Select(i => new GateDocument { Key = i, Type = GateType.RSFlipFlop, Id = i }).ToList();
            gates.Add(new GateDocument { Key = gateCount, Type = GateType.DIn, Id = 0 });
            gates.Add(new GateDocument { Key = gateCount + 1, Type = GateType.DOut, Id = 0 });
            var inputs = gates.Take(gateCount).SelectMany(g => new[] { (g.Key, Pin: 0), (g.Key, Pin: 1) }).Append((gateCount + 1, 0));
            var nets = inputs.GroupBy(_ => random.Next(gateCount + 1)).Select(net => new NetDocument
            {
                Junctions = [new JunctionDocument { Key = 0 }],
                Segments = net.Append((net.Key, net.Key == gateCount ? 0 : 2)).Select(pin => new SegmentDocument
                {
                    From = new EndpointDocument { Gate = pin.Item1, Pin = pin.Item2 },
                    To = new EndpointDocument { Junction = 0 }
                }).ToList()
            }).ToList();
            return new ProjectDocument { Pages = [new PageDocument { Title = "Seite", Gates = gates, Nets = nets }] };
        }
    }
}
