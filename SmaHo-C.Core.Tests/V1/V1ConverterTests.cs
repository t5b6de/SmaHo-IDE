using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.V1;

namespace SmaHo_C_IDE.Core.Tests.V1
{
    /// <summary>
    /// Der Konverter für Firmware 1.20 (<c>Tools/V1-Konverter</c>). Verglichen wird das Verhalten: alte Konfiguration in
    /// <see cref="V1Simulator"/> gegen das übersetzte Abbild des erzeugten Schaltplans in <see cref="LogicSimulator"/>.
    /// </summary>
    [TestClass]
    public class V1ConverterTests
    {
        private readonly V1DumpBuilder _dump = new();

        // ---- Verhalten ----

        /// <summary>
        /// Taster derselben Funktion werden dabei nie gleichzeitig gedrückt, das ist ein bekannter Unterschied. Alte Zeiten um
        /// einen Takt verlängert, ebenfalls bekannt.
        /// </summary>
        [TestMethod]
        public void Zufaellige_Tastenfolgen_ergeben_dieselben_Ausgaenge()
        {
            int changes = 0;
            for (int seed = 0; seed < 150; seed++)
            {
                var random = new Random(seed);
                var dump = new V1DumpBuilder();
                var functions = AddRandomFunctions(dump, random);
                var (before, after) = CreateSimulators(dump, extraTicks: 1);

                // Beim Start höchstens ein aktiver Eingang je Funktion, ab 64 wertet die alte Firmware ihn nicht aus
                var active = functions.Select(f => f[random.Next(f.Length)]).Where(i => i < 64 && random.Next(3) == 0).ToHashSet();
                before.Start(active);
                after.Start(active);
                AssertSame($"Start {seed}");

                for (int step = 0; step < 400; step++)
                {
                    bool[] previous = [.. after.Outputs];
                    if (random.Next(2) == 0)
                    {
                        before.Tick();
                        after.Tick();
                    }
                    else
                    {
                        var function = functions[random.Next(functions.Count)];
                        int input = function.FirstOrDefault(active.Contains, function[random.Next(function.Length)]);
                        bool state = active.Add(input) || !active.Remove(input);
                        before.SetInput(input, state);
                        after.SetInput(input, state);
                    }

                    AssertSame($"Folge {seed}, Schritt {step}");
                    changes += previous.Zip(after.Outputs).Count(p => p.First != p.Second);
                }

                void AssertSame(string message) => CollectionAssert.AreEqual(before.Outputs[..128], after.Outputs[..128], message);
            }

            Assert.IsGreaterThan(10_000, changes);
        }

        /// <summary>Signal und Modus-Taster eines MDS dürfen dagegen gleichzeitig aktiv sein.</summary>
        /// <returns>Eingänge, von denen immer nur einer aktiv sein soll.</returns>
        private static List<int[]> AddRandomFunctions(V1DumpBuilder dump, Random random)
        {
            var inputs = new Queue<int>(Enumerable.Range(0, 128).OrderBy(_ => random.Next()));
            var outputs = new Queue<int>(Enumerable.Range(0, 128).OrderBy(_ => random.Next()));
            var groups = new Queue<int>(Enumerable.Range(0, 256).OrderBy(_ => random.Next()));
            var functions = new List<int[]>();
            int mds = 0;
            for (int i = 0; i < 8; i++)
            {
                switch (random.Next(4))
                {
                    case 0:
                        AddFunction(V1InputType.Button, AddGroup(random.Next(1, 6)), random.Next(1, 11));
                        break;
                    case 1:
                        AddFunction(V1InputType.DelayButton, AddGroup(random.Next(1, 4)), random.Next(1, 6));
                        break;
                    case 2:
                        AddFunction(V1InputType.BlinkSwitch, AddGroup(random.Next(1, 4)), 1);
                        break;
                    default:
                        int leds = random.Next(3);
                        dump.Mds(mds, AddGroup(random.Next(4)), AddGroup(leds, onlyReal: true), AddGroup(leds, onlyReal: true));
                        bool hasSignal = random.Next(4) > 0;
                        if (hasSignal)
                            AddFunction(V1InputType.MdsSignal, mds, 1);
                        if (!hasSignal || random.Next(4) > 0)
                            AddFunction(V1InputType.MdsMode, mds, random.Next(1, 7));
                        mds++;
                        break;
                }
            }

            return functions;

            int AddGroup(int count, bool onlyReal = false)
            {
                int group = groups.Dequeue();
                var members = Enumerable.Range(0, count).Select(_ => outputs.Dequeue()).ToList();
                if (!onlyReal && random.Next(4) == 0)
                    members.Add(random.Next(128, 256));
                dump.Group(group, [.. members], (ushort)random.Next(1, 8), (ushort)random.Next(1, 8));
                return group;
            }

            void AddFunction(V1InputType type, int target, int count)
            {
                int[] used = Enumerable.Range(0, count).Select(_ => inputs.Dequeue()).ToArray();
                foreach (int input in used)
                    dump.Input(input, type, target);
                functions.Add(used);
            }
        }

        [TestMethod]
        public void Kurzes_Klingeln_ergibt_den_vollen_Gong()
        {
            _dump.Input(5, V1InputType.BlinkSwitch, 3).Group(3, [10, 11], onTime: 8, offTime: 25);
            var (before, after) = CreateSimulators(_dump);
            before.Start([]);
            after.Start([]);

            before.SetInput(5, true);
            before.SetInput(5, false);
            after.SetInput(5, true);
            after.SetInput(5, false);

            Assert.AreEqual(8, CountTicks(() => before.Outputs[10], before.Tick));
            Assert.AreEqual(9, CountTicks(() => after.Outputs[10] && after.Outputs[11], after.Tick)); // ein Takt mehr, steht im Bericht

            // Danach bleibt es ruhig, und nach der Pause klingelt es wieder
            Assert.AreEqual(0, Enumerable.Range(0, 100).Count(_ => { after.Tick(); return after.Outputs[10]; }));
            after.SetInput(5, true);
            Assert.IsTrue(after.Outputs[10]);
        }

        [TestMethod]
        public void Kurzes_Klingeln_waehrend_der_Pause_bleibt_wie_bisher_ohne_Wirkung()
        {
            _dump.Input(5, V1InputType.BlinkSwitch, 3).Group(3, [10], onTime: 2, offTime: 5);
            var (_, after) = CreateSimulators(_dump);
            after.Start([]);
            after.SetInput(5, true);
            after.SetInput(5, false);
            CountTicks(() => after.Outputs[10], after.Tick);

            after.SetInput(5, true);
            after.SetInput(5, false);

            Assert.AreEqual(0, Enumerable.Range(0, 20).Count(_ => { after.Tick(); return after.Outputs[10]; }));
        }

        [TestMethod]
        public void Bekannter_Unterschied_bei_gleichzeitig_gedrueckten_Tastern()
        {
            _dump.Input(0, V1InputType.Button, 0).Input(1, V1InputType.Button, 0).Group(0, [7]);
            var (before, after) = CreateSimulators(_dump);
            before.Start([]);
            after.Start([]);

            foreach (int input in new[] { 0, 1 })
            {
                before.SetInput(input, true);
                after.SetInput(input, true);
            }

            Assert.IsFalse(before.Outputs[7]);
            Assert.IsTrue(after.Outputs[7]);
            StringAssert.Contains(CreateReport(), "Mehrere Taster gleichzeitig");
        }

        [TestMethod]
        public void Bekannter_Unterschied_beim_Start_mit_aktiven_Eingaengen_ab_64()
        {
            _dump.Input(64, V1InputType.MdsSignal, 0).Mds(0, 1, 2, 3).Group(1, [7]).Group(2, []).Group(3, []);
            var (before, after) = CreateSimulators(_dump);

            before.Start([64]);
            after.Start([64]);

            Assert.IsFalse(before.Outputs[7]);
            Assert.IsTrue(after.Outputs[7]);
            before.SetInput(65, true);
            Assert.IsTrue(before.Outputs[7]);
            StringAssert.Contains(CreateReport(), "Eingänge ab I64 beim Start");
        }

        private static int CountTicks(Func<bool> isActive, Action tick)
        {
            int count = 0;
            for (; isActive(); count++)
                tick();
            return count;
        }

        private static (V1Simulator Before, LogicSimulator After) CreateSimulators(V1DumpBuilder dump, int extraTicks = 0)
        {
            var result = V1Converter.Convert(dump.Build());
            Assert.IsEmpty(result.Errors);
            return (new V1Simulator(dump.Data, extraTicks), new LogicSimulator(EepromCompiler.Compile(result.Project!).Image!));
        }

        // ---- Schaltplan ----

        [TestMethod]
        [DataRow(1, 0)]
        [DataRow(2, 1)]
        [DataRow(4, 1)]
        [DataRow(5, 2)]
        [DataRow(7, 2)]
        [DataRow(8, 3)]
        public void Taster_werden_nur_bei_Bedarf_ueber_OR_verknuepft(int buttons, int expectedGates)
        {
            for (int i = 0; i < buttons; i++)
                _dump.Input(i, V1InputType.Button, 9);
            _dump.Group(9, [3, 4]);

            var gates = Convert().Project!.Pages.Single().Gates;

            Assert.AreEqual(expectedGates, gates.Count(g => g.Type == GateType.Or));
            Assert.AreEqual(1, gates.Count(g => g.Type == GateType.TFlipFlop));
            Assert.AreEqual(2, gates.Count(g => g.Type == GateType.DOut));
        }

        [TestMethod]
        public void Mds_ohne_Signal_behaelt_einen_offenen_Eingang()
        {
            _dump.Input(33, V1InputType.MdsMode, 5).Mds(5, 90, 91, 92).Group(90, [200]).Group(91, [50]).Group(92, [51]);

            var project = Convert().Project!;

            var mds = project.Pages.Single().Gates.Single(g => g.Type == GateType.Mds);
            Assert.AreEqual(5, mds.Id);
            Assert.IsFalse(project.Pages[0].Nets.SelectMany(n => n.Segments).Any(s =>
                (s.From.Gate == mds.Key && s.From.Pin == 0) || (s.To.Gate == mds.Key && s.To.Pin == 0)));
            CollectionAssert.AreEquivalent(new[] { 50, 51 }, project.Pages[0].Gates.Where(g => g.Type == GateType.DOut).Select(g => g.Id!.Value).ToList());
            string report = CreateReport();
            StringAssert.Contains(report, "In bleibt offen");
            StringAssert.Contains(report, "Q200 aus Gruppe 90");
        }

        // ---- Ablehnen statt raten ----

        [TestMethod]
        [DataRow(V1InputType.Switch)]
        [DataRow(V1InputType.NButton)]
        [DataRow(V1InputType.OffButton)]
        [DataRow(V1InputType.OnButton)]
        [DataRow(V1InputType.NSwitch)]
        [DataRow(V1InputType.BlinkButton)]
        [DataRow((V1InputType)0x07)]
        public void Andere_Funktionen_werden_abgelehnt(V1InputType type)
        {
            _dump.Input(17, type, 0).Group(0, [1], 5, 5);

            AssertRefused("I17");
        }

        [TestMethod]
        public void Ausgang_mit_mehreren_Funktionen_wird_abgelehnt()
        {
            _dump.Input(0, V1InputType.Button, 1).Input(1, V1InputType.Button, 2).Group(1, [40, 41]).Group(2, [42, 41]);

            AssertRefused("Q41 hat mehrere Funktionen");
        }

        [TestMethod]
        public void Verschiedene_Funktionen_an_einer_Gruppe_werden_abgelehnt()
        {
            _dump.Input(0, V1InputType.Button, 1).Input(1, V1InputType.DelayButton, 1).Group(1, [40], 5, 5);

            AssertRefused("verschiedenen Funktionen");
        }

        [TestMethod]
        [DataRow(0, 5)]
        [DataRow(5, 0)]
        [DataRow(54001, 5)]
        [DataRow(5, 65535)]
        public void Unzulaessige_Zeiten_werden_abgelehnt(int onTime, int offTime)
        {
            _dump.Input(0, V1InputType.DelayButton, 1).Group(1, [40], (ushort)onTime, (ushort)offTime);

            AssertRefused("Gruppe 1");
        }

        [TestMethod]
        public void Fehlende_Gruppe_wird_abgelehnt()
        {
            _dump.Input(0, V1InputType.Button, 77);

            AssertRefused("nicht eingerichtet");
        }

        [TestMethod]
        [DataRow((byte)1)]
        [DataRow((byte)255)]
        public void Mds_mit_anderem_Startmodus_wird_abgelehnt(byte startMode)
        {
            _dump.Input(0, V1InputType.MdsSignal, 2).Mds(2, 1, 2, 3, startMode).Group(1, [1]).Group(2, [2]).Group(3, [3]);

            AssertRefused("MDS 2");
        }

        [TestMethod]
        public void Mehrere_Signale_an_einem_Mds_werden_abgelehnt()
        {
            _dump.Input(0, V1InputType.MdsSignal, 2).Input(1, V1InputType.MdsSignal, 2).Mds(2, 1, 2, 3).Group(1, [1]).Group(2, [2]).Group(3, [3]);

            AssertRefused("Mehrere Signaleingänge");
        }

        private void AssertRefused(string expected)
        {
            var result = Convert();
            Assert.IsNull(result.Project);
            StringAssert.Contains(string.Join("\n", result.Errors), expected);
        }

        // ---- Namen und Bericht ----

        /// <summary>Gruppe 0 und Eingang 128 liegen an derselben Adresse.</summary>
        [TestMethod]
        public void Namen_liegen_vertauscht_und_Eintraege_ab_128_zaehlen_nicht()
        {
            _dump.Input(3, V1InputType.Button, 0, "Taster").Group(0, [2]).OutputName(2, "Lampe").InputName(130, "Rest").OutputName(130, "Füller");

            var project = Convert().Project!;

            CollectionAssert.AreEquivalent(new[] { (GateType.DIn, 3, "Taster"), (GateType.DOut, 2, "Lampe") },
                project.IoNames.Select(n => (n.Type, n.Id, n.Name)).ToList());
            string report = CreateReport();
            StringAssert.Contains(report, "Q130 \"Füller\"");
            StringAssert.Contains(report, "I130 \"Rest\"");
        }

        [TestMethod]
        [DataRow("Kurz bleibt  unverändert", "Kurz bleibt  unverändert")]
        [DataRow("Dachboden - Beleuchtung Treppe 3b", "Dachboden - Bel. Treppe 3b")]
        [DataRow("Anzeige Pumpenhaus Störung (Keller 1)", "Anzei. Pumpe. Störu. (Keller 1)")]
        public void Namen_werden_nur_so_weit_wie_noetig_gekuerzt(string name, string expected) =>
            Assert.AreEqual(expected, NameShortener.Shorten(name));

        [TestMethod]
        [DataRow("ÄÖÜÄÖÜÄÖÜÄÖÜÄÖÜÄÖÜÄÖÜÄÖÜ")]
        [DataRow("1234567890123456789012345678901234567890")]
        [DataRow("a b c d e f g h i j k l m n o p q r s t u v")]
        [DataRow("🙂🙂🙂🙂🙂🙂🙂🙂🙂🙂🙂🙂")]
        public void Jeder_Name_passt_nach_dem_Kuerzen(string name)
        {
            string shortened = NameShortener.Shorten(name);

            Assert.IsNull(IoPort.ValidateName(shortened));
            Assert.IsGreaterThan(8, shortened.Length);
            Assert.IsFalse(shortened.Contains('\uFFFD') || char.IsHighSurrogate(shortened[^2]));
        }

        [TestMethod]
        public void Bericht_nennt_Ungenutztes_und_Gekuerztes()
        {
            _dump.Input(3, V1InputType.Button, 20, "Taster mit einem sehr langen Namen im Flur").Group(20, [2], name: "Flurlicht")
                .InputName(4, "Fensterkontakt").OutputName(9, "Heizung")
                .Group(21, [30], 45, 15, "Altes Gerät");

            string report = CreateReport();

            StringAssert.Contains(report, "Gruppe 20 \"Flurlicht\"");
            StringAssert.Contains(report, "I3: \"Taster mit einem sehr langen Namen im Flur\" -> ");
            StringAssert.Contains(report, "I4 \"Fensterkontakt\"");
            StringAssert.Contains(report, "Q9 \"Heizung\"");
            StringAssert.Contains(report, "Gruppe 21 \"Altes Gerät\": Q30; ein 4,5 s, aus 1,5 s");
        }

        [TestMethod]
        public void Falsche_Dateigroesse_wird_abgelehnt() => Assert.ThrowsExactly<InvalidDataException>(() => new V1Dump(new byte[100]));

        private V1Result Convert() => V1Converter.Convert(_dump.Build());

        private string CreateReport()
        {
            var dump = _dump.Build();
            return Report.Create(dump, V1Converter.Convert(dump), "test.bin");
        }
    }
}
