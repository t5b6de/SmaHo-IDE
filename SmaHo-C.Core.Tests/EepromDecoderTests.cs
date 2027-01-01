using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.Core.Tests
{
    /// <summary>
    /// Hinweg und Rückweg ergeben dieselbe Schaltung; fehlerhafte Abbilder ergeben Meldungen. Adressen und Bytes stehen
    /// wie in <see cref="EepromCompilerTests"/> bewusst als Zahlen hier.
    /// </summary>
    [TestClass]
    public class EepromDecoderTests
    {
        private readonly SchematicBuilder _project = new();
        private readonly PageBuilder _page;

        public EepromDecoderTests()
        {
            _page = _project.AddPage();
        }

        // ---- Übersetzen und Dekodieren ----

        [TestMethod]
        public void Beispielschaltung_der_Firmware_Doku()
        {
            _page.AddFirmwareExample();
            byte[] image = CreateImage(
                (0x0000, "00 00"),
                (0x0002, "A0 0F"),
                (0x0004, "04 00"),
                (0x0006, "05 00"),
                (0x0300, "CC 10 07"),
                (0x0303, "02 FC 00"),
                (0x0EB8, "01 FC 08 07 00 00 06"),
                (0x10A7, "02 00 FC 00 F8"));

            var decoded = DecodeClean(image);

            AssertSameNetlist(NetlistCompiler.Compile(_project.Document).Netlist!, decoded.Netlist!);
            Assert.AreEqual("DIn0 DIn1 DIn2 DIn3 DOut0 DOut1 DOut2 VOut0 And1 TFlipFlop0 DelayStairLight0", Gates(decoded.Project!));
            Assert.AreEqual((ushort)1800, decoded.Project!.Pages[0].Gates.Single(g => g.Type == GateType.DelayStairLight).Time1);
            CollectionAssert.AreEqual(image, EepromCompiler.Compile(decoded.Project).Image);
        }

        [TestMethod]
        public void Leeres_Abbild_ergibt_ein_leeres_Projekt()
        {
            var decoded = DecodeClean(CreateImage());

            Assert.AreEqual(ProjectSerializer.Serialize(ProjectDocument.CreateEmpty()), ProjectSerializer.Serialize(decoded.Project!));
            Assert.IsEmpty(decoded.Netlist!.Sources);
        }

        /// <summary>Ein gelöschtes EEPROM hat keine Formatseite und ist trotzdem in Ordnung.</summary>
        [TestMethod]
        public void Geloeschter_Speicher_ergibt_ein_leeres_Projekt()
        {
            Assert.IsEmpty(DecodeClean(Enumerable.Repeat((byte)0xFF, 65536).ToArray()).Netlist!.Sources);
        }

        [TestMethod]
        [DataRow(0xFF80, "FF FF", DisplayName = "Beschädigt")]
        [DataRow(0xFFFE, "53 A7", DisplayName = "CRC in falscher Reihenfolge")]
        public void Ohne_gueltige_Formatseite_wird_nichts_gedeutet(int address, string bytes)
        {
            byte[] image = CreateImage((0x0000, "00 FC"), (0x0300, "FF FF 99"), (address, bytes));

            AssertOnlyMessage(image, DecodeMessageCode.InvalidFormat);
        }

        public static IEnumerable<object[]> ControllerTypes => Enum.GetValues<GateType>()
            .Where(t => GatePool.Find(t) != null)
            .Select(t => new object[] { t });

        /// <summary>Erste und letzte ID, alle Eingänge und Ausgänge einzeln verbunden.</summary>
        [TestMethod]
        [DynamicData(nameof(ControllerTypes))]
        public void Jeder_Gattertyp_mit_allen_Anschluessen(GateType type)
        {
            var layout = GatePinLayout.Get(type);
            int input = 0, output = 0;
            foreach (int id in new[] { 0, GatePool.Get(type).Count - 1 })
            {
                var gate = _page.Add(type, id, 54000, 7);
                for (int i = 0; i < layout.InputCount; i++)
                    _page.Wire(_page.Add(GateType.VIn, input++).Out(), gate.In(i));
                for (int i = 0; i < layout.OutputCount; i++)
                    _page.Wire(gate.Out(i), _page.Add(GateType.VOut, output++).In());
            }

            if (type is GateType.VIn or GateType.VOut)
            {
                // Hier stoßen Prüfling und Hilfsgatter zusammen
                _page.Page.Gates.Clear();
                _page.Page.Nets.Clear();
                _page.Wire(_page.Add(GateType.VIn, 127).Out(), _page.Add(GateType.VOut, 127).In());
            }

            AssertRoundTrip();
        }

        [TestMethod]
        [DynamicData(nameof(ControllerTypes))]
        public void Unverbundene_Gatter_bleiben_nur_mit_Typfeld_erhalten(GateType type)
        {
            _page.Add(type, 3, 12, 34);

            var decoded = DecodeClean(CompileImage());

            bool isKept = type != GateType.Mds && !IoPort.IsIoType(type);
            Assert.AreEqual(isKept ? $"{type}3" : string.Empty, Gates(decoded.Project!));
        }

        [TestMethod]
        public void Unbenutzte_Ein_und_Ausgaenge_und_Mds_entfallen_neben_benutzten()
        {
            _page.Wire(_page.Add(GateType.DIn, 1).Out(), _page.Add(GateType.DOut, 1).In());
            _page.Add(GateType.DIn, 2);
            _page.Add(GateType.VOut, 2);
            _page.Add(GateType.Mds, 2);
            AddName(GateType.DIn, 2, "Reserve");

            var decoded = AssertRoundTrip();

            Assert.AreEqual("DIn1 DOut1", Gates(decoded.Project!));
            Assert.AreEqual("Reserve", decoded.Project!.IoNames.Single().Name);
        }

        /// <summary>Für den MDS genügt ein einziger Anschluss, egal auf welcher Seite.</summary>
        [TestMethod]
        [DataRow(true, 0)]
        [DataRow(true, 2)]
        [DataRow(false, 0)]
        [DataRow(false, 1)]
        [DataRow(false, 2)]
        public void Mds_mit_nur_einem_Anschluss(bool isInput, int index)
        {
            var mds = _page.Add(GateType.Mds, 29);
            if (isInput)
                _page.Wire(_page.Add(GateType.DIn, 0).Out(), mds.In(index));
            else
                _page.Wire(mds.Out(index), _page.Add(GateType.DOut, 0).In());

            StringAssert.Contains(Gates(AssertRoundTrip().Project!), "Mds29");
        }

        [TestMethod]
        [DataRow(2)]
        [DataRow(16)]
        [DataRow(17)]
        [DataRow(31)]
        [DataRow(32)]
        [DataRow(256)]
        public void Verkettete_Verteiler_werden_aufgeloest(int count)
        {
            _page.Wire([_page.Add(GateType.DIn, 0).Out(), .. Enumerable.Range(0, count).Select(i => _page.Add(GateType.DOut, i).In())]);

            var decoded = AssertRoundTrip();

            Assert.HasCount(count, decoded.Netlist!.Sources.Single().Sinks);
            Assert.HasCount(count, decoded.Project!.Pages[0].Nets.Single().Segments);
        }

        /// <summary>Signal-Flaggen verschwinden, die Verbindung bleibt; Rückkopplung über ein Speicherglied ist erlaubt.</summary>
        [TestMethod]
        public void Mehrere_Zeichnungen_mit_Signalen_und_Rueckkopplung()
        {
            var toggle = _page.Add(GateType.TFlipFlop, 5);
            var delay = _page.Add(GateType.DelayOnOff, 7, 0, 54000);
            _page.Wire(toggle.Out(), delay.In(), _page.AddSource("Licht").In());
            _page.Wire(delay.Out(), toggle.In());
            var other = _project.AddPage();
            other.Wire(other.AddTarget("licht").Out(), other.Add(GateType.DOut, 200).In(), other.Add(GateType.Xor, 900).In(1));

            Assert.HasCount(1, AssertRoundTrip().Project!.Pages);
        }

        [TestMethod]
        public void Namen_aller_Portarten()
        {
            foreach (var type in new[] { GateType.DIn, GateType.DOut, GateType.VIn, GateType.VOut })
            {
                AddName(type, 0, $"Tür 😀 {type}");
                AddName(type, IoPort.GetCount(type) - 1, new string('ä', 16)); // genau 32 Byte, ohne 0x00 am Ende
            }

            Assert.HasCount(8, AssertRoundTrip().Project!.IoNames);
        }

        /// <summary>Volle Pools mit zufälligen Verbindungen, Schleifen nur über Speicherglieder.</summary>
        [TestMethod]
        [DataRow(1)]
        [DataRow(2)]
        [DataRow(3)]
        public void Grosse_zufaellige_Schaltung(int seed)
        {
            _page.AddFullRandomCircuit(seed);

            AssertRoundTrip();
        }

        // ---- Abbilder, die der eigene Compiler so nicht erzeugt ----

        [TestMethod]
        public void Bedeutungslose_Angaben_stoeren_nicht()
        {
            // Pin am Verteiler, Eintrag ohne Ziel, doppelte Senke, Rest hinter der Anzahl, zweite Zeit ohne Verwendung, freier Bereich
            var decoded = DecodeClean(CreateImage(
                (0x0000, "CF 10"),
                (0x10A7, "04 00 FC FF FF 01 FC 00 FC 34 12"),
                (0x0EB8, "FF FF 05 00 07 00 00"),
                (0x1674, "00 01 02 03")));

            Assert.HasCount(2, decoded.Netlist!.Sources.Single(s => s.Source.GateType == GateType.DIn).Sinks);
            var delay = decoded.Project!.Pages[0].Gates.Single(g => g.Type == GateType.DelayOn);
            Assert.AreEqual((ushort)5, delay.Time1);
            Assert.IsNull(delay.Time2);
        }

        /// <summary>16 Verweise je Verteiler über alle 45 Stufen: Jeden Weg einzeln zu verfolgen, dauerte ewig.</summary>
        [TestMethod]
        [Timeout(10_000)]
        public void Vielfach_verzweigte_Verteiler_ohne_Kreis()
        {
            byte[] image = CreateImage((0x0000, "CC 10"));
            for (int list = 0; list < 45; list++)
            {
                int target = list < 44 ? 0x10CC + (4 * (list + 1)) : 0xFC00;
                Write(image, 0x10A7 + (33 * list), "10" + string.Concat(Enumerable.Repeat($"{target & 0xFF:X2}{target >> 8:X2}", 16)));
            }

            Assert.AreEqual(new NetlistPin(GateType.DOut, 0, 0), DecodeClean(image).Netlist!.Sources.Single().Sinks.Single());
        }

        /// <summary>Der Compiler lehnt solche Schleifen ab, der Benutzer soll sie aber sehen und beheben können.</summary>
        [TestMethod]
        public void Schleife_aus_Gattern_wird_dekodiert_und_faellt_erst_bei_der_Pruefung_auf()
        {
            var decoded = DecodeClean(CreateImage((0x0300, "00 00 02")));

            Assert.AreEqual(MessageCode.CombinationalLoop, EepromCompiler.Compile(decoded.Project!).Messages.Single().Code);
        }

        // ---- Fehler ----

        [TestMethod]
        [DataRow(0)]
        [DataRow(1)]
        [DataRow(65535)]
        [DataRow(65537)]
        public void Fehler_falsche_Groesse(int size)
        {
            var message = AssertOnlyMessage(new byte[size], DecodeMessageCode.InvalidSize);
            StringAssert.Contains(message.Text, "65536");
        }

        [TestMethod]
        [DataRow(0x0300, "FF FF 08", "B0")]
        [DataRow(0x0EB5, "FF FF FE", "B999")]
        [DataRow(0x0EB8, "FF FF 00 00 00 00 07", "D0")]
        public void Fehler_unbekannter_Typ(int address, string bytes, string label)
        {
            // I0 zeigt auf das fehlerhafte Gatter, das ergibt keine Folgemeldung
            var message = AssertOnlyMessage(CreateImage((address, bytes), (0x0000, address == 0x0EB8 ? "A0 0F" : "FF FF")), DecodeMessageCode.InvalidGateType);
            StringAssert.StartsWith(message.Text, label + ":");
        }

        [TestMethod]
        [DataRow("F1 D2 00 00 00")]
        [DataRow("05 00 F1 D2 02")]
        [DataRow("05 00 FF FF 00")] // auch die unbenutzte Zeit legt das Gatter lahm
        public void Fehler_ungueltige_Zeit(string settings)
        {
            StringAssert.Contains(AssertOnlyMessage(CreateImage((0x0EB8, "FF FF " + settings)), DecodeMessageCode.InvalidTime).Text, "D0");
        }

        [TestMethod]
        [DataRow("00 00")] // B0 nicht belegt
        [DataRow("A0 0F")] // D0 nicht belegt
        [DataRow("CC 10")] // Verteiler 0 nicht belegt
        [DataRow("80 11")] // hinter dem letzten Verteiler
        [DataRow("FF F7")]
        [DataRow("80 F8")] // VQ128
        [DataRow("FF FB")]
        [DataRow("00 FD")] // Q256
        [DataRow("FE FF")]
        [DataRow("06 00")] // B1 ist ein XOR mit zwei Eingängen
        [DataRow("A5 0F")] // D1 ohne Reset
        [DataRow("57 10")] // vierter Eingang des MDS
        public void Fehler_ungueltiges_Ziel(string target)
        {
            (int, string)[] gates = [(0x0303, "FF FF 05"), (0x0EBF, "FF FF 05 00 00 00 00")];

            var direct = AssertOnlyMessage(CreateImage([(0x01FE, target), .. gates]), DecodeMessageCode.InvalidTarget);
            StringAssert.StartsWith(direct.Text, "I255:");

            var viaList = AssertOnlyMessage(CreateImage([(0x0002, "7C 11"), (0x1653, "02 00 FC " + target), .. gates]), DecodeMessageCode.InvalidTarget);
            StringAssert.StartsWith(viaList.Text, "Verteiler 44:");
        }

        [TestMethod]
        public void Fehler_ungueltige_Anzahl_im_Verteiler()
        {
            StringAssert.Contains(AssertOnlyMessage(CreateImage((0x0000, "CC 10"), (0x10A7, "11 00 FC")), DecodeMessageCode.InvalidListCount).Text, "17");
        }

        [TestMethod]
        [Timeout(10_000)]
        [DataRow(true)]
        [DataRow(false)]
        public void Fehler_Verteiler_im_Kreis(bool hasSource)
        {
            byte[] image = CreateImage((0x10A7, "02 D0 10 00 FC"), (0x10C8, "01 D4 10"), (0x10E9, "01 CC 10"));
            if (hasSource)
                Write(image, 0, "CC 10");

            StringAssert.Contains(AssertOnlyMessage(image, DecodeMessageCode.ListLoop).Text, "Verteiler 0, Verteiler 1, Verteiler 2");
        }

        [TestMethod]
        [Timeout(10_000)]
        public void Fehler_Verteiler_zeigt_auf_sich_selbst()
        {
            StringAssert.Contains(AssertOnlyMessage(CreateImage((0x0000, "CC 10"), (0x10A7, "01 CC 10")), DecodeMessageCode.ListLoop).Text, "auf sich selbst");
        }

        [TestMethod]
        public void Fehler_mehrere_Quellen_an_einem_Eingang()
        {
            var message = AssertOnlyMessage(CreateImage((0x0000, "01 00"), (0x0200, "01 00"), (0x0300, "FF FF 00")), DecodeMessageCode.MultipleDrivers);

            StringAssert.Contains(message.Text, "I0, VI0");
            StringAssert.Contains(message.Text, "B0 (E2)");
        }

        [TestMethod]
        public void Gemeinsamer_Verteiler_ergibt_eine_Meldung_fuer_alle_Ziele()
        {
            var message = AssertOnlyMessage(CreateImage((0x0000, "CC 10 CC 10"), (0x10A7, "02 00 FC 01 FC")), DecodeMessageCode.MultipleDrivers);

            StringAssert.Contains(message.Text, "I0, I1");
            StringAssert.Contains(message.Text, "Q0, Q1");
        }

        /// <summary>Zufällige Abbilder und zufällig beschädigte echte.</summary>
        [TestMethod]
        [Timeout(60_000)]
        public void Beliebiger_Inhalt_ergibt_nie_einen_Absturz()
        {
            _page.AddFirmwareExample();
            byte[] valid = CompileImage();
            var random = new Random(20261229);
            int successes = 0;
            for (int run = 0; run < 400; run++)
            {
                byte[] image;
                if (run % 4 == 0)
                {
                    random.NextBytes(image = new byte[65536]);
                    if (run % 8 == 0)
                        WriteFormat(image); // sonst käme nur die Formatseite an die Reihe
                }
                else
                {
                    image = [.. valid];
                    for (int i = 0; i <= run % 7; i++)
                        image[random.Next(4) == 0 ? random.Next(65536) : random.Next(0x1674)] = (byte)random.Next(256);
                }

                var result = EepromDecoder.Decode(image);

                bool hasErrors = result.Messages.Any(m => m.Severity == MessageSeverity.Error);
                Assert.AreEqual(hasErrors, result.Project == null);
                Assert.AreEqual(hasErrors, result.Netlist == null);
                Assert.IsLessThan(250, result.Messages.Count);
                if (hasErrors)
                    continue;

                successes++;
                var compiled = EepromCompiler.Compile(result.Project!);
                Assert.IsTrue(compiled.Messages.All(m => m.Severity == MessageSeverity.Warning || m.Code == MessageCode.CombinationalLoop), string.Join("\n", compiled.Messages));
            }

            Assert.AreNotEqual(0, successes);
        }

        [TestMethod]
        [DataRow((byte)0x00)]
        [DataRow((byte)0x20)]
        public void Gleichfoermig_gefuelltes_Abbild_wird_abgelehnt(byte value)
        {
            byte[] image = Enumerable.Repeat(value, 65536).ToArray();
            WriteFormat(image);
            var result = EepromDecoder.Decode(image);

            Assert.IsNull(result.Project);
            Assert.IsTrue(result.Messages.All(m => m.Text.Length < 400));
        }

        [TestMethod]
        public void Viele_gleiche_Fehler_werden_zusammengefasst()
        {
            byte[] image = CreateImage();
            for (int id = 0; id < 100; id++)
                image[0x0300 + (3 * id) + 2] = 99;

            var messages = EepromDecoder.Decode(image).Messages;

            Assert.HasCount(21, messages);
            StringAssert.Contains(messages[^1].Text, "80 weitere Fehler");
        }

        // ---- Warnungen ----

        [TestMethod]
        [DataRow(0x0300, "00 FC", "B0")]
        [DataRow(0x0EB8, "FF FF 05 00", "D0")]
        [DataRow(0x10A7, "00 00 FC", "Verteiler 0")]
        public void Warnung_Daten_auf_leerem_Platz(int address, string bytes, string label)
        {
            byte[] image = CreateImage((address, bytes));
            StringAssert.StartsWith(AssertOnlyMessage(image, DecodeMessageCode.UnusedEntryWithData, MessageSeverity.Warning).Text, label);
            Assert.AreEqual(string.Empty, Gates(EepromDecoder.Decode(image).Project!));
        }

        [TestMethod]
        public void Warnung_Verteiler_ohne_Quelle()
        {
            AssertOnlyMessage(CreateImage((0x10A7, "01 00 FC")), DecodeMessageCode.UnusedList, MessageSeverity.Warning);
        }

        [TestMethod]
        [DataRow("41 FC 00")] // Latin-1
        [DataRow("41 09 42 00")] // Steuerzeichen
        public void Warnung_unlesbarer_Name(string bytes)
        {
            byte[] image = CreateImage((0xE060, bytes), (0xC000, "41 00 FF"));

            StringAssert.StartsWith(AssertOnlyMessage(image, DecodeMessageCode.InvalidName, MessageSeverity.Warning).Text, "Q3:");
            Assert.AreEqual("A", EepromDecoder.Decode(image).Project!.IoNames.Single().Name);
        }

        [TestMethod]
        public void LEDs_mit_Liste_und_nur_mit_Modus()
        {
            var decoded = DecodeClean(CreateImage((0x0000, "CC 10 1D F4"), (0x10A7, "03 00 F4 01 F4 14 F4")));

            Assert.AreEqual("DIn0 DIn1 Led0 Led5 Led7", Gates(decoded.Project!));
            Assert.AreEqual(
                "DIn0: Led0.0 Led0.1 Led5.0\nDIn1: Led7.1",
                string.Join("\n", decoded.Netlist!.Sources.Select(s =>
                    $"{s.Source.GateType}{s.Source.GateId}: {string.Join(" ", s.Sinks.Select(p => $"{p.GateType}{p.GateId}.{p.Pin}"))}")));
        }

        /// <summary>Eine LED hat nur die Pins 0 und 1, und hinter LED 15 folgt nichts mehr.</summary>
        [TestMethod]
        [DataRow("16 F4", "P5")]
        [DataRow("17 F4", "P5")]
        [DataRow("40 F4", "Adresse")]
        [DataRow("FF F7", "Adresse")]
        [DataRow("FF F3", "Adresse")]
        public void Fehler_ungueltiges_Ziel_im_Bereich_der_LEDs(string target, string reason)
        {
            StringAssert.Contains(AssertOnlyMessage(CreateImage((0x0000, target)), DecodeMessageCode.InvalidTarget, MessageSeverity.Error).Text, reason);
        }

        // ---- Hilfen ----

        /// <summary>Vergleicht den Schaltplan mit dem dekodierten und diesen mit seiner erneuten Übersetzung.</summary>
        private EepromDecodeResult AssertRoundTrip()
        {
            var decoded = DecodeClean(CompileImage());
            var project = decoded.Project!;

            AssertSameNetlist(WithoutLostGates(NetlistCompiler.Compile(_project.Document).Netlist!), decoded.Netlist!);
            AssertSameNetlist(decoded.Netlist!, NetlistCompiler.Compile(project).Netlist!);
            Assert.AreEqual(Times(_project.Document), Times(project));
            CollectionAssert.AreEqual(new IoNameTable(_project.Document.IoNames).Export(), project.IoNames);

            // Die Nummern der Verteiler folgen der Netzliste, daher ist auch das Abbild wieder gleich
            CollectionAssert.AreEqual(CompileImage(), EepromCompiler.Compile(project).Image);
            Assert.HasCount(project.Pages[0].Gates.Count, project.Pages[0].Gates.Select(g => g.Key).Distinct());
            return decoded;
        }

        /// <summary>Unverbundene Eingänge und MDS stehen in der Netzliste des Schaltplans, aber nicht im Abbild.</summary>
        private static Netlist WithoutLostGates(Netlist netlist)
        {
            var connected = netlist.Sources.Where(s => s.Sinks.Count > 0).SelectMany(s => s.Sinks.Prepend(s.Source))
                .Select(p => (p.GateType, p.GateId)).ToHashSet();
            return new Netlist(netlist.Sources
                .Where(s => (s.Source.GateType != GateType.Mds && !IoPort.IsIoType(s.Source.GateType)) || connected.Contains((s.Source.GateType, s.Source.GateId)))
                .ToList());
        }

        private static void AssertSameNetlist(Netlist expected, Netlist actual) => Assert.AreEqual(Describe(expected), Describe(actual));

        private static string Describe(Netlist netlist) => string.Join("\n", netlist.Sources.Select(s => $"{s.Source} -> {string.Join(", ", s.Sinks)}"));

        private static string Times(ProjectDocument document) => string.Join("\n", document.Pages.SelectMany(p => p.Gates)
            .Where(g => DelayGateModel.IsDelayType(g.Type))
            .OrderBy(g => g.Id)
            .Select(g => $"{g.Id} {g.Type} {g.Time1} {(new DelayGateModel(0, g.Type).UsesTime2 ? g.Time2 : null)}"));

        private static string Gates(ProjectDocument document) => string.Join(' ', document.Pages.Single().Gates.Select(g => $"{g.Type}{g.Id}"));

        private void AddName(GateType type, int id, string name) =>
            _project.Document.IoNames.Add(new IoNameDocument { Type = type, Id = id, Name = name });

        private byte[] CompileImage()
        {
            var result = EepromCompiler.Compile(_project.Document);
            Assert.IsNotNull(result.Image, string.Join("\n", result.Messages));
            return result.Image;
        }

        private static EepromDecodeResult DecodeClean(byte[] image)
        {
            var result = EepromDecoder.Decode(image);
            Assert.IsEmpty(result.Messages, string.Join("\n", result.Messages));
            Assert.IsNotNull(result.Project);
            Assert.IsNotNull(result.Netlist);
            return result;
        }

        private static DecodeMessage AssertOnlyMessage(byte[] image, DecodeMessageCode code, MessageSeverity severity = MessageSeverity.Error)
        {
            var result = EepromDecoder.Decode(image);
            Assert.HasCount(1, result.Messages, string.Join("\n", result.Messages));
            Assert.AreEqual(code, result.Messages[0].Code);
            Assert.AreEqual(severity, result.Messages[0].Severity);
            Assert.AreEqual(severity == MessageSeverity.Error, result.Project == null);
            return result.Messages[0];
        }

        /// <summary>Mit gültiger Formatseite, alles andere Ungenannte ist leer.</summary>
        private static byte[] CreateImage(params (int Address, string Bytes)[] content)
        {
            byte[] image = Enumerable.Repeat((byte)0xFF, 65536).ToArray();
            WriteFormat(image);
            foreach (var (address, bytes) in content)
                Write(image, address, bytes);
            return image;
        }

        private static void WriteFormat(byte[] image)
        {
            image.AsSpan(0xFF80).Fill(0xFF);
            Write(image, 0xFF80, "02 03");
            Write(image, 0xFFFE, "A7 53");
        }

        private static void Write(byte[] image, int address, string bytes) => Convert.FromHexString(bytes.Replace(" ", "")).CopyTo(image, address);
    }
}
