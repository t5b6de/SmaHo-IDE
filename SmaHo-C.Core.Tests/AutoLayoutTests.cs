using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Layout;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.Core.Tests
{
    /// <summary>
    /// Übersetzen, Dekodieren und Anordnen ergibt dieselbe Schaltung, gezeichnet ohne Überlappungen
    /// (<see cref="DrawingAssert"/>).
    /// </summary>
    [TestClass]
    public class AutoLayoutTests
    {
        private readonly SchematicBuilder _project = new();
        private readonly PageBuilder _page;

        public AutoLayoutTests()
        {
            _page = _project.AddPage();
        }

        // ---- Kleine Schaltungen ----

        [TestMethod]
        public void Taster_und_Lampe_liegen_in_einer_Reihe()
        {
            _page.Wire(_page.Add(GateType.DIn, 0).Out(), _page.Add(GateType.DOut, 0).In());

            var page = Arrange().Pages.Single();

            Assert.AreEqual("Zeichnung 1", page.Title);
            var (input, output) = (Find(page, GateType.DIn, 0), Find(page, GateType.DOut, 0));
            Assert.AreEqual((0.0, 0.0), (input.X, input.Y));
            Assert.AreEqual(0.0, output.Y);
            Assert.HasCount(2, page.Nets.Single().Segments.Single().Points);
        }

        [TestMethod]
        public void Beispielschaltung_der_Firmware_Doku()
        {
            _page.AddFirmwareExample();

            var page = Arrange().Pages.Single();

            // Eine Schaltung unter der anderen, geordnet nach dem niedrigsten Eingang
            var tops = Enumerable.Range(0, 3).Select(i => Find(page, GateType.DOut, i).Y).ToList();
            CollectionAssert.AreEqual(tops.Order().ToList(), tops);
            AssertFlow(page);
        }

        [TestMethod]
        public void LEDs_stehen_in_der_Spalte_der_Ausgaenge()
        {
            var not = _page.Add(GateType.Not, 0);
            var led = _page.Add(GateType.Led, 5);
            _page.Wire(_page.Add(GateType.DIn, 0).Out(), not.In(), led.In(1));
            _page.Wire(not.Out(), _page.Add(GateType.DOut, 0).In());
            _page.Wire(_page.Add(GateType.DIn, 1).Out(), led.In(0));

            var page = Arrange().Pages.Single();

            Assert.AreEqual(Find(page, GateType.DOut, 0).X, Find(page, GateType.Led, 5).X);
            AssertFlow(page);
        }

        [TestMethod]
        public void Leeres_Projekt_behaelt_Namen()
        {
            _project.Document.IoNames.Add(new IoNameDocument { Type = GateType.DIn, Id = 4, Name = "Reserve" });

            var arranged = Arrange();

            Assert.IsEmpty(arranged.Pages.Single().Gates);
            Assert.AreEqual("Reserve", arranged.IoNames.Single().Name);
        }

        public static IEnumerable<object[]> ControllerTypes => Enum.GetValues<GateType>()
            .Where(t => GatePool.Find(t) != null && !IoPort.IsIoType(t))
            .Select(t => new object[] { t });

        [TestMethod]
        [DynamicData(nameof(ControllerTypes))]
        public void Jeder_Gattertyp_mit_allen_Anschluessen(GateType type)
        {
            var layout = GatePinLayout.Get(type);
            var gate = _page.Add(type, 0, 1, 2);
            for (int i = 0; i < layout.InputCount; i++)
                _page.Wire(_page.Add(GateType.VIn, i).Out(), gate.In(i));
            for (int i = 0; i < layout.OutputCount; i++)
                _page.Wire(gate.Out(i), _page.Add(GateType.VOut, i).In());

            AssertFlow(Arrange().Pages.Single());
        }

        /// <summary>Auch wenn die Anschlüsse in umgekehrter Reihenfolge belegt sind, muss sich nichts kreuzen.</summary>
        [TestMethod]
        public void Vertauschte_Eingaenge_werden_ohne_Kreuzung_sortiert()
        {
            var and = _page.Add(GateType.And, 0);
            for (int i = 0; i < 4; i++)
                _page.Wire(_page.Add(GateType.DIn, i).Out(), and.In(3 - i));
            _page.Wire(and.Out(), _page.Add(GateType.DOut, 0).In());

            Assert.AreEqual(0, DrawingAssert.CountCrossings(Arrange().Pages.Single()));
        }

        // ---- Rückkopplung ----

        [TestMethod]
        public void Rueckkopplung_verlaeuft_unter_den_Gattern_zurueck()
        {
            var input = _page.Add(GateType.DIn, 0);
            var flipFlop = _page.Add(GateType.RSFlipFlop, 0);
            var delay = _page.Add(GateType.DelayOn, 0, 300);
            _page.Wire(input.Out(), flipFlop.In());
            _page.Wire(flipFlop.Out(), delay.In(), _page.Add(GateType.DOut, 0).In());
            _page.Wire(delay.Out(), flipFlop.In(1));

            var page = Arrange().Pages.Single();

            var (first, second) = (Find(page, GateType.RSFlipFlop, 0), Find(page, GateType.DelayOn, 0));
            Assert.IsLessThan(second.X, first.X + GateGeometry.Width);
            var feedback = page.Nets.Single(n => n.Segments.Any(s => s.From.Gate == second.Key || s.To.Gate == second.Key)
                && n.Segments.All(s => s.From.Gate != Find(page, GateType.DOut, 0).Key && s.To.Gate != Find(page, GateType.DOut, 0).Key));
            Assert.IsGreaterThan(Math.Max(first.Y, second.Y) + GateGeometry.Height, feedback.Segments.SelectMany(s => s.Points).Max(p => p.Y));
        }

        [TestMethod]
        [DataRow(GateType.TFlipFlop)]
        [DataRow(GateType.RSFlipFlop)]
        [DataRow(GateType.DelayStairLight)]
        [DataRow(GateType.Mds)]
        public void Gatter_mit_sich_selbst_verbunden(GateType type)
        {
            var gate = _page.Add(type, 0, 5, 5);
            var layout = GatePinLayout.Get(type);
            _page.Wire([gate.Out(), .. Enumerable.Range(0, layout.InputCount).Select(i => gate.In(i))]);

            Arrange();
        }

        /// <summary>Der Compiler lehnt solche Schleifen ab. Der Benutzer soll sie trotzdem sehen und beheben können.</summary>
        [TestMethod]
        public void Unzulaessige_Schleife_wird_trotzdem_gezeichnet()
        {
            byte[] image = Enumerable.Repeat((byte)0xFF, 65536).ToArray();
            new byte[] { 0x00, 0x00, 0x02 }.CopyTo(image, 0x0300); // NOT auf sich selbst
            var decoded = EepromDecoder.Decode(EepromFormat.Upgrade(image));

            var arranged = AutoLayout.Arrange(decoded.Project!, decoded.Netlist!);

            DrawingAssert.IsClean(arranged.Pages.Single());
            Assert.AreEqual(MessageCode.CombinationalLoop, EepromCompiler.Compile(arranged).Messages.Single().Code);
        }

        // ---- Aufteilung auf Zeichnungen ----

        [TestMethod]
        public void Kleine_Schaltungen_teilen_sich_Blaetter_in_A3_nach_niedrigstem_Eingang()
        {
            for (int i = 0; i < 100; i++)
                _page.Wire(_page.Add(GateType.DIn, i).Out(), _page.Add(GateType.DOut, 99 - i).In());

            var pages = Arrange().Pages;

            Assert.IsGreaterThan(1, pages.Count);
            Assert.IsLessThan(6, pages.Count);
            Assert.IsTrue(pages.All(FitsSheet));
            CollectionAssert.AreEqual(Enumerable.Range(1, pages.Count).Select(i => $"Zeichnung {i}").ToList(), pages.Select(p => p.Title).ToList());

            // Auf jedem Blatt spaltenweise von oben nach unten
            var inputs = pages.SelectMany(p => p.Gates.Where(g => g.Type == GateType.DIn).OrderBy(g => g.X).ThenBy(g => g.Y)).Select(g => g.Id!.Value).ToList();
            CollectionAssert.AreEqual(Enumerable.Range(0, 100).ToList(), inputs);
        }

        [TestMethod]
        public void Grosse_Schaltung_bekommt_eine_eigene_Zeichnung_und_kleine_ruecken_zusammen()
        {
            _page.Wire(_page.Add(GateType.DIn, 0).Out(), _page.Add(GateType.DOut, 0).In());
            _page.Wire([_page.Add(GateType.DIn, 1).Out(), .. Enumerable.Range(1, 20).Select(i => _page.Add(GateType.DOut, i).In())]);
            _page.Wire(_page.Add(GateType.DIn, 2).Out(), _page.Add(GateType.DOut, 30).In());

            var pages = Arrange().Pages;

            Assert.HasCount(2, pages);
            Assert.HasCount(4, pages[0].Gates);
            Assert.HasCount(21, pages[1].Gates);
            Assert.IsFalse(FitsSheet(pages[1]));
        }

        [TestMethod]
        public void Schaltungen_ohne_Eingang_stehen_am_Ende()
        {
            _page.Add(GateType.And, 0);
            _page.Wire(_page.Add(GateType.DIn, 200).Out(), _page.Add(GateType.DOut, 0).In());

            var page = Arrange().Pages.Single();

            Assert.IsGreaterThan(Find(page, GateType.DIn, 200).Y, Find(page, GateType.And, 0).Y);
        }

        // ---- Unabhängig von Reihenfolge und Wiederholung ----

        [TestMethod]
        public void Gleiche_Eingabe_ergibt_dasselbe_Ergebnis_und_bleibt_unveraendert()
        {
            AddRandomCircuit(_page, 7, 80, 20);
            var decoded = Decode();
            string before = ProjectSerializer.Serialize(decoded.Project!);

            string first = ProjectSerializer.Serialize(AutoLayout.Arrange(decoded.Project!, decoded.Netlist!));

            Assert.AreEqual(before, ProjectSerializer.Serialize(decoded.Project!));
            Assert.AreEqual(first, ProjectSerializer.Serialize(AutoLayout.Arrange(decoded.Project!, decoded.Netlist!)));

            // Die Reihenfolge der Gatter und Verbindungen hat keine Bedeutung
            decoded.Project!.Pages[0].Gates.Reverse();
            var reversed = new Netlist(decoded.Netlist!.Sources.Reverse().Select(s => new NetlistSource(s.Source, s.Sinks.Reverse().ToList())).ToList());
            Assert.AreEqual(first, ProjectSerializer.Serialize(AutoLayout.Arrange(decoded.Project, reversed)));
        }

        // ---- Zufällige und große Schaltungen ----

        [TestMethod]
        [DataRow(3)]
        [DataRow(8)]
        [DataRow(25)]
        public void Zufaellige_Schaltungen(int gateCount)
        {
            Parallel.For(0, 60, seed =>
            {
                var project = new SchematicBuilder();
                AddRandomCircuit(project.AddPage(), seed, gateCount, Math.Max(2, gateCount / 4));
                Arrange(project.Document);
            });
        }

        [TestMethod]
        [Timeout(120_000)]
        [DataRow(1)]
        [DataRow(2)]
        public void Volles_Abbild_mit_zufaelligen_Verbindungen(int seed)
        {
            _page.AddFullRandomCircuit(seed);
            var decoded = Decode();
            var watch = System.Diagnostics.Stopwatch.StartNew();

            AutoLayout.Arrange(decoded.Project!, decoded.Netlist!);

            Assert.IsLessThan(20.0, watch.Elapsed.TotalSeconds);
            Arrange();
        }

        [TestMethod]
        [Timeout(60_000)]
        public void Tausend_Standardgatter_in_einer_Schaltung()
        {
            AddRandomCircuit(_page, 3, 1000, 100);

            Arrange();
        }

        /// <summary>So viele Eingänge an einer Quelle, wie die Verteiler des Controllers zulassen.</summary>
        [TestMethod]
        [Timeout(60_000)]
        public void Netz_mit_sehr_vielen_Eingaengen()
        {
            _page.Wire([_page.Add(GateType.DIn, 0).Out(), .. Enumerable.Range(0, 600).Select(i => _page.Add(GateType.And, i).In(i % 4))]);

            Arrange();
        }

        /// <summary>Tausend Gatter hintereinander wären als eine Reihe unbedienbar breit und werden umgebrochen.</summary>
        [TestMethod]
        [Timeout(60_000)]
        public void Lange_Kette_wird_umgebrochen()
        {
            var last = _page.Add(GateType.DIn, 0);
            for (int i = 0; i < 1000; i++)
            {
                var next = _page.Add(GateType.Not, i);
                _page.Wire(last.Out(), next.In());
                last = next;
            }

            _page.Wire(last.Out(), _page.Add(GateType.DOut, 0).In());

            var page = Arrange().Pages.Single();

            Assert.IsLessThan(6000.0, page.Gates.Max(g => g.X));
            Assert.IsLessThan(8000.0, page.Gates.Max(g => g.Y));
        }

        // ---- Hilfen ----

        private ProjectDocument Arrange() => Arrange(_project.Document);

        /// <summary>Übersetzt, dekodiert, ordnet an und prüft Zeichnung und Inhalt.</summary>
        private static ProjectDocument Arrange(ProjectDocument original)
        {
            var decoded = Decode(original);
            var arranged = AutoLayout.Arrange(decoded.Project!, decoded.Netlist!);

            foreach (var page in arranged.Pages)
                DrawingAssert.IsClean(page);

            // Das Abbild enthält Verbindungen, Zeiten und Namen
            var compiled = EepromCompiler.Compile(arranged);
            Assert.IsNotNull(compiled.Image, string.Join("\n", compiled.Messages));
            CollectionAssert.AreEqual(EepromCompiler.Compile(original).Image, compiled.Image);
            CollectionAssert.AreEqual(decoded.Project!.IoNames, arranged.IoNames);

            // Lädt auch nach dem Speichern
            string file = ProjectSerializer.Serialize(arranged);
            Assert.AreEqual(file, ProjectSerializer.Serialize(ProjectSerializer.Deserialize(file)));
            return arranged;
        }

        private EepromDecodeResult Decode() => Decode(_project.Document);

        private static EepromDecodeResult Decode(ProjectDocument original)
        {
            var compiled = EepromCompiler.Compile(original);
            Assert.IsNotNull(compiled.Image, string.Join("\n", compiled.Messages));
            var decoded = EepromDecoder.Decode(compiled.Image);
            Assert.IsEmpty(decoded.Messages);
            return decoded;
        }

        /// <summary>Verbindungen reichen meist nicht weit; Schleifen nur über Speicherglieder.</summary>
        private static void AddRandomCircuit(PageBuilder page, int seed, int gateCount, int portCount)
        {
            GateType[] types = [GateType.And, GateType.Nand, GateType.Or, GateType.Nor, GateType.Xor, GateType.Not, GateType.TFlipFlop, GateType.RSFlipFlop];
            var random = new Random(seed);
            var gates = Enumerable.Range(0, portCount).Select(i => page.Add(GateType.DIn, i)).ToList();
            gates.AddRange(Enumerable.Range(0, gateCount).Select(i => page.Add(types[random.Next(types.Length)], i)));
            gates.AddRange(Enumerable.Range(0, portCount).Select(i => page.Add(GateType.DOut, i)));
            var wires = gates.ToDictionary(g => g.Key, _ => new List<EndpointDocument>());
            for (int i = portCount; i < gates.Count; i++)
            {
                for (int pin = 0; pin < GatePinLayout.Get(gates[i].Type).InputCount; pin++)
                {
                    int source = random.Next(10) == 0
                        ? random.Next(portCount + gateCount)
                        : Math.Min(random.Next(Math.Max(0, i - portCount - 5), i), portCount + gateCount - 1);
                    bool isFeedback = source >= i;
                    if (random.Next(3) == 0 || (isFeedback && !LogicGateBaseModel.IsSequentialType(gates[source].Type)) || wires[source].Count >= 15)
                        continue;
                    wires[source].Add(gates[i].In(pin));
                }
            }

            int lists = 0;
            foreach (var gate in gates.Where(g => wires[g.Key].Count > 0))
            {
                var sinks = wires[gate.Key];
                if (sinks.Count > 1 && ++lists > 45)
                    sinks.RemoveRange(1, sinks.Count - 1);
                page.Wire([gate.Out(), .. sinks]);
            }
        }

        private static GateDocument Find(PageDocument page, GateType type, int id) => page.Gates.Single(g => g.Type == type && g.Id == id);

        private static bool FitsSheet(PageDocument page) =>
            page.Gates.Max(g => g.X) + GateGeometry.Width <= AutoLayout.SheetWidth
            && page.Gates.Max(g => g.Y) + GateGeometry.Height <= AutoLayout.SheetHeight;

        /// <summary>Signale laufen von links nach rechts; Eingänge stehen ganz links, Ausgänge rechts von allen anderen Gattern.</summary>
        private static void AssertFlow(PageDocument page)
        {
            Assert.IsTrue(page.Gates.Where(g => g.Type is GateType.DIn or GateType.VIn).All(g => g.X == 0));
            foreach (var net in page.Nets)
            {
                var pins = net.Segments.SelectMany(s => new[] { s.From, s.To }).Where(e => e.Gate != null)
                    .Select(e => (Gate: page.Gates.Single(g => g.Key == e.Gate), Pin: e.Pin!.Value)).ToList();
                var source = pins.Single(p => p.Pin >= GatePinLayout.Get(p.Gate.Type).InputCount).Gate;
                foreach (var (sink, _) in pins.Where(p => p.Pin < GatePinLayout.Get(p.Gate.Type).InputCount))
                    Assert.IsLessThan(sink.X, source.X + GateGeometry.Width);
            }
        }
    }
}
