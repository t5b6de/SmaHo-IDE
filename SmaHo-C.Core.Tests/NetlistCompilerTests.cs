using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.Core.Tests
{
    [TestClass]
    public class NetlistCompilerTests
    {
        private readonly SchematicBuilder _project = new();
        private readonly PageBuilder _page;

        public NetlistCompilerTests()
        {
            _page = _project.AddPage();
        }

        #region Verbindungsliste

        /// <summary>Beispielschaltung aus eeprom-speicherlayout.md §7.</summary>
        [TestMethod]
        public void Beispielschaltung_der_Firmware_Doku()
        {
            _page.AddFirmwareExample();

            AssertNetlist(
                "DIn0.0 -> TFlipFlop0.0",
                "DIn1.0 -> DelayStairLight0.0",
                "DIn2.0 -> And1.0",
                "DIn3.0 -> And1.1",
                "And1.0 -> DOut2.0",
                "TFlipFlop0.0 -> DOut0.0, VOut0.0",
                "DelayStairLight0.0 -> DOut1.0");
        }

        [TestMethod]
        public void Leeres_Projekt_ergibt_leere_Liste()
        {
            AssertNetlist();
        }

        [TestMethod]
        public void Alle_Ausgaenge_des_Mds_sind_eigene_Quellen()
        {
            var input = _page.Add(GateType.VIn, 5);
            var mds = _page.Add(GateType.Mds, 0);
            var q = _page.Add(GateType.DOut, 7);
            _page.Wire(input.Out(), mds.In(2));
            _page.Wire(mds.Out(2), q.In());

            AssertNetlist("VIn5.0 -> Mds0.2", "Mds0.0 ->", "Mds0.1 ->", "Mds0.2 -> DOut7.0");
        }

        [TestMethod]
        public void Signal_verbindet_Seiten_unabhaengig_von_Schreibweise_und_Leerzeichen()
        {
            var input = _page.Add(GateType.DIn, 0);
            var local = _page.Add(GateType.DOut, 0);
            var source = _page.AddSource("Licht");
            _page.Wire(input.Out(), local.In(), source.In());

            for (int i = 1; i <= 2; i++)
            {
                var other = _project.AddPage();
                var target = other.AddTarget(" LICHT ");
                other.Wire(target.Out(), other.Add(GateType.DOut, i).In());
            }

            AssertNetlist("DIn0.0 -> DOut0.0, DOut1.0, DOut2.0");
        }

        [TestMethod]
        public void Verkettete_Flaggen_werden_vollstaendig_aufgeloest()
        {
            _page.Wire(_page.Add(GateType.DIn, 0).Out(), _page.AddSource("A").In());
            _page.Wire(_page.AddTarget("A").Out(), _page.AddSource("B").In(), _page.Add(GateType.DOut, 0).In());
            var other = _project.AddPage();
            other.Wire(other.AddTarget("B").Out(), other.AddSource("C").In());
            other.Wire(other.AddTarget("C").Out(), other.Add(GateType.DOut, 1).In());

            AssertNetlist("DIn0.0 -> DOut0.0, DOut1.0");
        }

        [TestMethod]
        public void Sehr_lange_Kette_von_Flaggen_wird_aufgeloest()
        {
            const int length = 5000;
            _page.Wire(_page.Add(GateType.DIn, 0).Out(), _page.AddSource("S0").In());
            for (int i = 1; i < length; i++)
                _page.Wire(_page.AddTarget($"S{i - 1}").Out(), _page.AddSource($"S{i}").In());
            _page.Wire(_page.AddTarget($"S{length - 1}").Out(), _page.Add(GateType.DOut, 0).In());

            AssertNetlist("DIn0.0 -> DOut0.0");
        }

        [TestMethod]
        public void Reihenfolge_haengt_nicht_von_der_Zeichenreihenfolge_ab()
        {
            var q1 = _page.Add(GateType.DOut, 1);
            var q0 = _page.Add(GateType.DOut, 0);
            var q2 = _page.Add(GateType.DOut, 2);
            var i1 = _page.Add(GateType.DIn, 1);
            var i0 = _page.Add(GateType.DIn, 0);
            _page.Wire(q1.In(), q0.In(), i1.Out());
            _page.Wire(q2.In(), i0.Out());

            AssertNetlist("DIn0.0 -> DOut2.0", "DIn1.0 -> DOut0.0, DOut1.0");
        }

        #endregion

        #region Fehler

        [TestMethod]
        [DataRow(GateType.None)]
        [DataRow((GateType)999)]
        public void Fehler_ungueltiger_Gattertyp(GateType type)
        {
            // Der angeschlossene Ausgang darf keine Folgemeldung auslösen
            var invalid = _page.Add(type, 0);
            var q = _page.Add(GateType.DOut, 0);
            _page.Wire(new EndpointDocument { Gate = invalid.Key, Pin = 0 }, q.In());

            AssertOnly(MessageCode.InvalidGateType, At(0, invalid));
        }

        [TestMethod]
        [DataRow(GateType.And, null)]
        [DataRow(GateType.And, -1)]
        [DataRow(GateType.TFlipFlop, 1000)]
        [DataRow(GateType.DelayOn, 45)]
        [DataRow(GateType.Mds, 30)]
        [DataRow(GateType.DIn, 256)]
        [DataRow(GateType.DOut, 256)]
        [DataRow(GateType.VIn, 128)]
        [DataRow(GateType.VOut, 128)]
        [DataRow(GateType.Led, 16)]
        [DataRow(GateType.SignalSource, 0)]
        public void Fehler_ungueltige_ID(GateType type, int? id)
        {
            var gate = _page.Add(type, id);
            gate.Signal = type == GateType.SignalSource ? "A" : null;

            AssertError(MessageCode.InvalidId, At(0, gate));
        }

        [TestMethod]
        [DataRow(GateType.And, 999)]
        [DataRow(GateType.DelayOn, 44)]
        [DataRow(GateType.Mds, 29)]
        [DataRow(GateType.DIn, 255)]
        [DataRow(GateType.VOut, 127)]
        [DataRow(GateType.Led, 15)]
        public void Hoechste_ID_ist_zulaessig(GateType type, int id)
        {
            _page.Add(type, id);

            Assert.IsNotNull(Compile().Netlist);
        }

        [TestMethod]
        public void Fehler_doppelte_ID_auch_bei_verschiedenen_Typen_eines_Pools()
        {
            var and = _page.Add(GateType.And, 3);
            _page.Add(GateType.DelayOn, 3); // anderer Pool
            var or = _project.AddPage().Add(GateType.Or, 3);

            AssertError(MessageCode.DuplicateId, At(0, and), At(1, or));
        }

        [TestMethod]
        [DataRow(GateType.DelayOn, 54001, 0)]
        [DataRow(GateType.DelayOnOff, 0, 54001)]
        [DataRow(GateType.DelayTriggerPulse, 0, 65535)]
        public void Fehler_Zeit_zu_lang(GateType type, int time1, int time2)
        {
            var delay = _page.Add(type, 0, (ushort)time1, (ushort)time2);

            AssertError(MessageCode.InvalidTime, At(0, delay));
        }

        [TestMethod]
        public void Beide_Zeiten_werden_einzeln_gemeldet()
        {
            _page.Add(GateType.DelayOnOff, 0, 60000, 60000);

            Assert.AreEqual(2, Compile().Messages.Count(m => m.Code == MessageCode.InvalidTime));
        }

        [TestMethod]
        public void Zeiten_an_den_Grenzen_sind_zulaessig()
        {
            _page.Add(GateType.DelayOnOff, 0, 0, 54000);
            _page.Add(GateType.DelayOnOff, 1, 54000, 0);

            Assert.IsNotNull(Compile().Netlist);
        }

        [TestMethod]
        [DataRow(-1)]
        [DataRow(2)]
        public void Fehler_unbekannter_Pin(int pin)
        {
            var not = _page.Add(GateType.Not, 0);
            var q = _page.Add(GateType.DOut, 0);
            _page.Wire(new EndpointDocument { Gate = not.Key, Pin = pin }, q.In());

            AssertOnly(MessageCode.UnknownPin, At(0, not));
        }

        [TestMethod]
        public void Fehler_unbekanntes_Gatter()
        {
            var q = _page.Add(GateType.DOut, 0);
            _page.Page.Nets.Add(new NetDocument
            {
                Segments = [new SegmentDocument { From = new EndpointDocument { Gate = 99, Pin = 0 }, To = q.In() }]
            });

            AssertOnly(MessageCode.InvalidReference, At(0, q));
        }

        [TestMethod]
        public void Fehler_unbekannter_Verzweigungspunkt()
        {
            var q = _page.Add(GateType.DOut, 0);
            _page.Page.Nets.Add(new NetDocument
            {
                Segments = [new SegmentDocument { From = new EndpointDocument { Junction = 5 }, To = q.In() }]
            });

            AssertOnly(MessageCode.InvalidReference, At(0, q));
        }

        [TestMethod]
        public void Fehler_doppelter_Verzweigungspunkt()
        {
            var net = _page.Wire(_page.Add(GateType.DIn, 0).Out(), _page.Add(GateType.DOut, 0).In());
            net.Junctions.Add(new JunctionDocument { Key = 0 });

            AssertOnly(MessageCode.InvalidReference, new MessageLocation(0, null));
        }

        [TestMethod]
        [DataRow(null, null, null)]
        [DataRow(0, null, null)]
        [DataRow(null, 0, null)]
        [DataRow(0, 0, 0)]
        public void Fehler_unvollstaendiges_oder_mehrdeutiges_Leitungsende(int? gate, int? pin, int? junction)
        {
            var q = _page.Add(GateType.DOut, 0);
            _page.Wire(q.In(), new EndpointDocument { Gate = gate, Pin = pin, Junction = junction });

            AssertOnly(MessageCode.InvalidReference, new MessageLocation(0, null));
        }

        [TestMethod]
        public void Fehler_doppelter_Gatterverweis()
        {
            var first = _page.Add(GateType.DIn, 0);
            var second = _page.Add(GateType.DOut, 0);
            second.Key = first.Key;

            AssertOnly(MessageCode.InvalidReference, At(0, first));
        }

        [TestMethod]
        public void Fehler_mehrere_Quellen_an_einem_Netz()
        {
            var i0 = _page.Add(GateType.DIn, 0);
            var i1 = _page.Add(GateType.DIn, 1);
            _page.Wire(i0.Out(), i1.Out(), _page.Add(GateType.DOut, 0).In());

            AssertOnly(MessageCode.MultipleDrivers, At(0, i0), At(0, i1));
        }

        [TestMethod]
        public void Fehler_mehrere_Quellen_an_einem_Pin_ueber_getrennte_Netze()
        {
            var i0 = _page.Add(GateType.DIn, 0);
            var i1 = _page.Add(GateType.DIn, 1);
            var q = _page.Add(GateType.DOut, 0);
            _page.Wire(i0.Out(), q.In());
            _page.Wire(i1.Out(), q.In());

            AssertOnly(MessageCode.MultipleDrivers, At(0, i0), At(0, i1));
        }

        [TestMethod]
        public void Fehler_Signal_Ziel_und_Gatter_treiben_dasselbe_Netz()
        {
            _page.Wire(_page.Add(GateType.DIn, 0).Out(), _page.AddSource("A").In());
            var target = _page.AddTarget("A");
            var i1 = _page.Add(GateType.DIn, 1);
            _page.Wire(target.Out(), i1.Out(), _page.Add(GateType.DOut, 0).In());

            AssertOnly(MessageCode.MultipleDrivers, At(0, target), At(0, i1));
        }

        [TestMethod]
        public void Fehler_mehrere_Quellen_fuer_ein_Signal()
        {
            var first = _page.AddSource("Licht");
            _page.Wire(_page.Add(GateType.DIn, 0).Out(), first.In());
            var other = _project.AddPage();
            var second = other.AddSource("licht");
            other.Wire(other.Add(GateType.DIn, 1).Out(), second.In());
            other.Wire(other.AddTarget("Licht").Out(), other.Add(GateType.DOut, 0).In());

            AssertOnly(MessageCode.DuplicateSignalSource, At(0, first), At(1, second));
        }

        [TestMethod]
        [DataRow(GateType.SignalSource, null)]
        [DataRow(GateType.SignalSource, "  ")]
        [DataRow(GateType.SignalTarget, null)]
        public void Fehler_Flagge_ohne_Namen(GateType type, string? name)
        {
            var flag = _page.Add(type, null);
            flag.Signal = name;
            if (type == GateType.SignalSource)
                _page.Wire(_page.Add(GateType.DIn, 0).Out(), flag.In());
            else
                _page.Wire(flag.Out(), _page.Add(GateType.DOut, 0).In());

            AssertOnly(MessageCode.UnnamedSignal, At(0, flag));
        }

        [TestMethod]
        public void Fehler_Signal_Ziel_ohne_Quelle()
        {
            var target = _page.AddTarget("Licht");
            _page.Wire(target.Out(), _page.Add(GateType.DOut, 0).In());

            AssertOnly(MessageCode.SignalTargetWithoutSource, At(0, target));
        }

        [TestMethod]
        public void Fehler_Kreis_nur_aus_Flaggen()
        {
            var targetB = _page.AddTarget("B");
            var sourceA = _page.AddSource("A");
            _page.Wire(targetB.Out(), sourceA.In(), _page.Add(GateType.DOut, 0).In());
            var other = _project.AddPage();
            var targetA = other.AddTarget("a");
            var sourceB = other.AddSource("b");
            other.Wire(targetA.Out(), sourceB.In());

            AssertOnly(MessageCode.SignalLoop, At(0, targetB), At(0, sourceA), At(1, targetA), At(1, sourceB));
        }

        [TestMethod]
        public void Fehler_Signal_fuehrt_auf_sich_selbst()
        {
            var target = _page.AddTarget("A");
            var source = _page.AddSource("A");
            _page.Wire(target.Out(), source.In());

            AssertOnly(MessageCode.SignalLoop, At(0, target), At(0, source));
        }

        [TestMethod]
        public void Fehler_Gatter_auf_sich_selbst()
        {
            var not = _page.Add(GateType.Not, 4);
            _page.Wire(not.Out(), not.In());

            AssertOnly(MessageCode.CombinationalLoop, At(0, not));
        }

        [TestMethod]
        public void Fehler_Schleife_ueber_Seiten_nennt_nur_die_beteiligten_Gatter()
        {
            var input = _page.Add(GateType.DIn, 0);
            var or = _page.Add(GateType.Or, 0);
            _page.Wire(input.Out(), or.In(0));
            _page.Wire(_page.AddTarget("zurück").Out(), or.In(1));
            _page.Wire(or.Out(), _page.AddSource("hin").In(), _page.Add(GateType.DOut, 0).In());
            var other = _project.AddPage();
            var not = other.Add(GateType.Not, 1);
            other.Wire(other.AddTarget("hin").Out(), not.In());
            other.Wire(not.Out(), other.AddSource("zurück").In());

            var message = AssertOnly(MessageCode.CombinationalLoop, At(0, or), At(1, not));
            StringAssert.Contains(message.Text, "B0, B1");
        }

        [TestMethod]
        public void Getrennte_Schleifen_werden_einzeln_gemeldet()
        {
            for (int i = 0; i < 2; i++)
            {
                var not = _page.Add(GateType.Not, i);
                _page.Wire(not.Out(), not.In());
            }

            Assert.AreEqual(2, Compile().Messages.Count(m => m.Code == MessageCode.CombinationalLoop));
        }

        [TestMethod]
        public void Schleife_ueber_Speicherglied_ist_zulaessig()
        {
            foreach (var type in Enum.GetValues<GateType>().Where(LogicGateBaseModel.IsSequentialType))
            {
                var project = new SchematicBuilder();
                var page = project.AddPage();
                var memory = page.Add(type, 0);
                var not = page.Add(GateType.Not, 1);
                page.Wire(memory.Out(), not.In());
                page.Wire(not.Out(), memory.In());

                Assert.IsNotNull(NetlistCompiler.Compile(project.Document).Netlist, type.ToString());
            }
        }

        [TestMethod]
        public void Alle_Fehler_werden_gesammelt_und_stehen_vor_den_Warnungen()
        {
            _page.Add(GateType.DOut, 0);
            _page.Add(GateType.DelayOn, 99, 60000);
            var other = _project.AddPage();
            other.AddTarget("fehlt");
            var not = other.Add(GateType.Not, 0);
            other.Wire(not.Out(), not.In());

            var result = Compile();

            Assert.IsNull(result.Netlist);
            var errors = result.Messages.TakeWhile(m => m.Severity == MessageSeverity.Error).ToList();
            CollectionAssert.AreEquivalent(
                new[] { MessageCode.InvalidId, MessageCode.InvalidTime, MessageCode.SignalTargetWithoutSource, MessageCode.CombinationalLoop },
                errors.Select(m => m.Code).ToArray());
            Assert.IsTrue(result.Messages.Skip(errors.Count).All(m => m.Severity == MessageSeverity.Warning));
            Assert.IsTrue(result.Messages.Any(m => m.Code == MessageCode.UnconnectedIo));
        }

        #endregion

        #region Warnungen

        [TestMethod]
        public void Warnung_Gatter_ohne_angeschlossenen_Eingang()
        {
            var and = _page.Add(GateType.And, 0);
            _page.Wire(and.Out(), _page.Add(GateType.DOut, 0).In());

            AssertOnly(MessageCode.GateWithoutInput, At(0, and));
        }

        [TestMethod]
        public void Warnung_Gatter_ohne_genutzten_Ausgang()
        {
            var mds = _page.Add(GateType.Mds, 0);
            _page.Wire(_page.Add(GateType.DIn, 0).Out(), mds.In());

            AssertOnly(MessageCode.GateOutputUnused, At(0, mds));
        }

        [TestMethod]
        public void Warnung_Ausgang_fuehrt_nur_zu_Signal_ohne_Ziel()
        {
            var input = _page.Add(GateType.DIn, 0);
            var not = _page.Add(GateType.Not, 0);
            _page.Wire(input.Out(), not.In());
            _page.Wire(not.Out(), _page.AddSource("ungenutzt").In());

            AssertOnly(MessageCode.GateOutputUnused, At(0, not));
        }

        [TestMethod]
        public void Warnung_Netz_ohne_Treiber()
        {
            var q0 = _page.Add(GateType.DOut, 0);
            var q1 = _page.Add(GateType.DOut, 1);
            _page.Wire(q0.In(), q1.In());

            AssertOnly(MessageCode.UndrivenNet, At(0, q0), At(0, q1));
        }

        [TestMethod]
        public void Warnung_Leitung_ohne_Gatter()
        {
            _page.Wire();

            AssertOnly(MessageCode.UndrivenNet, new MessageLocation(0, null));
        }

        [TestMethod]
        public void Warnung_Signal_Quellen_ohne_Treiber_auch_verkettet()
        {
            var sourceA = _page.AddSource("A");
            var sourceB = _page.AddSource("B");
            _page.Wire(_page.AddTarget("A").Out(), sourceB.In());
            _page.Wire(_page.AddTarget("B").Out(), _page.Add(GateType.DOut, 0).In());

            var result = Compile();

            Assert.IsNotNull(result.Netlist);
            Assert.IsEmpty(result.Netlist.Sources);
            CollectionAssert.AreEqual(
                new[] { (MessageCode.UndrivenSignalSource, At(0, sourceA)), (MessageCode.UndrivenSignalSource, At(0, sourceB)) },
                result.Messages.Select(m => (m.Code, m.Locations.Single())).ToArray());
        }

        [TestMethod]
        [DataRow(GateType.DIn)]
        [DataRow(GateType.DOut)]
        [DataRow(GateType.VIn)]
        [DataRow(GateType.VOut)]
        [DataRow(GateType.Led)]
        public void Warnung_Ein_Ausgang_ohne_Verbindung(GateType type)
        {
            var io = _page.Add(type, 0);

            AssertOnly(MessageCode.UnconnectedIo, At(0, io));
        }

        [TestMethod]
        public void Warnung_LED_nur_mit_Modus()
        {
            var led = _page.Add(GateType.Led, 5);
            _page.Wire(_page.Add(GateType.DIn, 0).Out(), led.In(1));

            StringAssert.StartsWith(AssertOnly(MessageCode.LedWithoutEnable, At(0, led)).Text, "P5: Enable");
        }

        [TestMethod]
        public void LED_braucht_keinen_Modus()
        {
            _page.Wire(_page.Add(GateType.DIn, 0).Out(), _page.Add(GateType.Led, 5).In(0));

            AssertNetlist("DIn0.0 -> Led5.0");
        }

        [TestMethod]
        public void Fehler_LED_zweimal_auf_verschiedenen_Zeichnungen()
        {
            var first = _page.Add(GateType.Led, 5);
            var second = _project.AddPage().Add(GateType.Led, 5);

            AssertError(MessageCode.DuplicateId, At(0, first), At(1, second));
        }

        #endregion

        private NetlistResult Compile()
        {
            var result = NetlistCompiler.Compile(_project.Document);
            Assert.AreEqual(result.Messages.Any(m => m.Severity == MessageSeverity.Error), result.Netlist == null);
            Assert.IsTrue(result.Messages.All(m => m.Text.Length > 0));
            return result;
        }

        private static MessageLocation At(int page, GateDocument gate) => new(page, gate.Key);

        /// <summary>Erwartet genau eine Meldung, also auch keine Folgemeldungen.</summary>
        private CompilerMessage AssertOnly(MessageCode code, params MessageLocation[] locations)
        {
            var result = Compile();
            Assert.HasCount(1, result.Messages, string.Join("\n", result.Messages));

            var message = result.Messages[0];
            Assert.AreEqual(code, message.Code);
            Assert.AreEqual(code >= MessageCode.GateWithoutInput ? MessageSeverity.Warning : MessageSeverity.Error, message.Severity);
            CollectionAssert.AreEquivalent(locations, message.Locations.ToArray());
            return message;
        }

        /// <summary>Erwartet genau einen Fehler; Warnungen zu offenen Anschlüssen sind erlaubt.</summary>
        private void AssertError(MessageCode code, params MessageLocation[] locations)
        {
            var errors = Compile().Messages.Where(m => m.Severity == MessageSeverity.Error).ToList();
            Assert.HasCount(1, errors, string.Join("\n", errors));
            Assert.AreEqual(code, errors[0].Code);
            CollectionAssert.AreEquivalent(locations, errors[0].Locations.ToArray());
        }

        /// <summary>Vergleicht die Liste als "TypID.Pin -> TypID.Pin, ..." und erwartet keine Meldungen.</summary>
        private void AssertNetlist(params string[] expected)
        {
            var result = Compile();
            Assert.IsEmpty(result.Messages, string.Join("\n", result.Messages));

            string[] actual = result.Netlist!.Sources
                .Select(s => $"{Format(s.Source)} -> {string.Join(", ", s.Sinks.Select(Format))}".TrimEnd())
                .ToArray();
            CollectionAssert.AreEqual(expected, actual, string.Join("\n", actual));

            static string Format(NetlistPin pin) => $"{pin.GateType}{pin.GateId}.{pin.Pin}";
        }
    }
}
