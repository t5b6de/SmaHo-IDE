using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.Core.Tests
{
    /// <summary>Erwartete Adressen und Bytes stehen bewusst als Zahlen hier, damit sie nicht aus dem geprüften Code stammen.</summary>
    [TestClass]
    public class EepromCompilerTests
    {
        private readonly SchematicBuilder _project = new();
        private readonly PageBuilder _page;

        public EepromCompilerTests()
        {
            _page = _project.AddPage();
        }

        /// <summary>Referenz: eeprom-speicherlayout.md §7, das ganze Abbild Byte für Byte.</summary>
        [TestMethod]
        public void Beispielschaltung_der_Firmware_Doku()
        {
            _page.AddFirmwareExample();

            var result = EepromCompiler.Compile(_project.Document);

            Assert.IsEmpty(result.Messages);
            AssertImage(result.Image!,
                (0x0000, "00 00"),
                (0x0002, "A0 0F"),
                (0x0004, "04 00"),
                (0x0006, "05 00"),
                (0x0300, "CC 10 07"),
                (0x0303, "02 FC 00"),
                (0x0EB8, "01 FC 08 07 00 00 06"),
                (0x10A7, "02 00 FC 00 F8"),
                (0xFF80, "02 03"),
                (0xFFFE, "A7 53"));
        }

        [TestMethod]
        public void Leeres_Projekt_enthaelt_nur_die_Formatseite()
        {
            AssertImage(CompileImage());
        }

        /// <summary>Die jeweils letzte ID jedes Bereichs prüft Startadresse, Eintragsgröße und Ziel-ID.</summary>
        [TestMethod]
        public void Letzte_Eintraege_aller_Bereiche()
        {
            var input = _page.Add(GateType.DIn, 255);
            var virtualInput = _page.Add(GateType.VIn, 127);
            var xor = _page.Add(GateType.Xor, 999);
            var delay = _page.Add(GateType.DelayTriggerPulse, 44, 54000, 258);
            var mds = _page.Add(GateType.Mds, 29);
            _page.Wire(input.Out(), xor.In(1));
            _page.Wire(virtualInput.Out(), delay.In(1));
            _page.Wire(xor.Out(), mds.In(2));
            _page.Wire(delay.Out(), _page.Add(GateType.VOut, 127).In());
            _page.Wire(mds.Out(0), _page.Add(GateType.DOut, 255).In());
            _page.Wire(mds.Out(2), _page.Add(GateType.DOut, 254).In());

            AssertImage(CompileImage(),
                (0x01FE, "9D 0F"),
                (0x02FE, "51 10"),
                (0x0EB5, "CA 10 05"),
                (0x0FEC, "7F F8 F0 D2 02 01 05"),
                (0x10A1, "FF FC FF FF FE FC"));
        }

        // ---- Benutzer-LEDs: eeprom-speicherlayout.md §4.6 und §5 ----

        /// <summary>USR2 auf Slave 1 aus dem Beispiel der Doku, dazu die erste und die letzte LED.</summary>
        [TestMethod]
        public void LEDs_haben_nur_eine_Ziel_ID()
        {
            for (int i = 0; i < 3; i++)
            {
                var led = _page.Add(GateType.Led, new[] { 5, 0, 15 }[i]);
                _page.Wire(_page.Add(GateType.DIn, 2 * i).Out(), led.In(0));
                _page.Wire(_page.Add(GateType.DIn, (2 * i) + 1).Out(), led.In(1));
            }

            AssertImage(CompileImage(), (0x0000, "14 F4 15 F4 00 F4 01 F4 3C F4 3D F4"));
        }

        [TestMethod]
        public void Ein_Signal_an_mehreren_LED_Pins_belegt_eine_Liste()
        {
            var led = _page.Add(GateType.Led, 0);
            _page.Wire(_page.Add(GateType.DIn, 0).Out(), led.In(0), led.In(1), _page.Add(GateType.Led, 15).In(0));

            AssertImage(CompileImage(), (0x0000, "CC 10"), (0x10A7, "03 00 F4 01 F4 3C F4"));
        }

        [TestMethod]
        public void LED_ueber_Signal_Flaggen_von_einer_anderen_Zeichnung()
        {
            _page.Wire(_page.Add(GateType.DIn, 0).Out(), _page.AddSource("Alarm").In());
            var other = _project.AddPage();
            other.Wire(other.AddTarget("Alarm").Out(), other.Add(GateType.Led, 5).In(0));

            AssertImage(CompileImage(), (0x0000, "14 F4"));
        }

        [TestMethod]
        [DataRow(GateType.And, 0)]
        [DataRow(GateType.Or, 1)]
        [DataRow(GateType.Not, 2)]
        [DataRow(GateType.Nand, 3)]
        [DataRow(GateType.Nor, 4)]
        [DataRow(GateType.Xor, 5)]
        [DataRow(GateType.RSFlipFlop, 6)]
        [DataRow(GateType.TFlipFlop, 7)]
        public void Standardgatter_ohne_Verbindung_behaelt_seinen_Typ(GateType type, int code)
        {
            _page.Add(type, 0);

            AssertImage(CompileImage(), (0x0300, $"FF FF {code:X2}"));
        }

        [TestMethod]
        [DataRow(GateType.DelayOn, "05 00 00 00 00")]
        [DataRow(GateType.DelayOff, "05 00 00 00 01")]
        [DataRow(GateType.DelayOnOff, "05 00 07 00 02")]
        [DataRow(GateType.DelayStoreOn, "05 00 00 00 03")]
        [DataRow(GateType.DelayPulse, "05 00 00 00 04")]
        [DataRow(GateType.DelayTriggerPulse, "05 00 07 00 05")]
        [DataRow(GateType.DelayStairLight, "05 00 00 00 06")]
        public void Unbenutzte_zweite_Zeit_ist_0(GateType type, string settings)
        {
            _page.Add(type, 0, 5, 7);

            AssertImage(CompileImage(), (0x0EB8, "FF FF " + settings));
        }

        [TestMethod]
        public void Sechzehn_Senken_passen_in_eine_Liste()
        {
            FanOut(_page.Add(GateType.DIn, 0), 16);

            AssertImage(CompileImage(), (0x0000, "CC 10"), (0x10A7, "10 " + Outputs(0, 16)));
        }

        [TestMethod]
        public void Siebzehn_Senken_werden_verkettet()
        {
            FanOut(_page.Add(GateType.DIn, 0), 17);

            AssertImage(CompileImage(),
                (0x0000, "CC 10"),
                (0x10A7, "10 " + Outputs(0, 15) + " D0 10"),
                (0x10C8, "02 " + Outputs(15, 2)));
        }

        [TestMethod]
        [DataRow(31, 2)]
        [DataRow(32, 3)]
        [DataRow(46, 3)]
        [DataRow(47, 4)]
        [DataRow(256, 17)]
        public void Verkettete_Listen_erreichen_jede_Senke_genau_einmal(int sinks, int expectedLists)
        {
            FanOut(_page.Add(GateType.DIn, 0), sinks);

            byte[] image = CompileImage();

            Assert.AreEqual(expectedLists, Enumerable.Range(0, 45).Count(l => image[0x10A7 + (33 * l)] != 0xFF));
            var reached = new List<int>();
            Follow(BitConverter.ToUInt16(image, 0));
            CollectionAssert.AreEqual(Enumerable.Range(0xFC00, sinks).ToList(), reached);

            void Follow(int id)
            {
                if (id is < 0x10CC or > 0x117F)
                {
                    reached.Add(id);
                    return;
                }

                int address = 0x10A7 + (33 * ((id - 0x10CC) / 4));
                Assert.IsTrue(image[address] is >= 1 and <= 16);
                for (int i = 0; i < image[address]; i++)
                    Follow(BitConverter.ToUInt16(image, address + 1 + (2 * i)));
            }
        }

        [TestMethod]
        public void Alle_45_Listen_sind_nutzbar()
        {
            for (int i = 0; i < 45; i++)
                Branch(i);

            byte[] image = CompileImage();

            // Letzte Liste endet mit dem Konfigurationsbereich bei 0x1673
            Assert.AreEqual("7C 11", Hex(image, 0x0058, 2));
            Assert.AreEqual("02 58 FC 59 FC", Hex(image, 0x1653, 5));
            Assert.AreEqual(0xFF, image[0x1674]);
        }

        [TestMethod]
        public void Fehler_zu_viele_Listen()
        {
            var sources = Enumerable.Range(0, 46).Select(Branch).ToList();

            var message = AssertOnlyMessage(MessageCode.TooManyLists, MessageSeverity.Error);

            StringAssert.Contains(message.Text, "46");
            CollectionAssert.AreEquivalent(sources.Select(s => new MessageLocation(0, s.Key)).ToArray(), message.Locations.ToArray());
        }

        /// <summary>95 Senken brauchen sieben Listen, die sechs Verweise dazwischen ergeben zusammen 101 Ereignisse.</summary>
        [TestMethod]
        public void Warnung_zu_viele_Ereignisse_auf_einmal()
        {
            var input = _page.Add(GateType.DIn, 0);
            FanOut(input, 95);

            var message = AssertOnlyMessage(MessageCode.TooManyEvents, MessageSeverity.Warning);

            Assert.AreEqual(new MessageLocation(0, input.Key), message.Location);
        }

        [TestMethod]
        public void Keine_Warnung_bei_100_Ereignissen()
        {
            FanOut(_page.Add(GateType.DIn, 0), 94);

            Assert.IsEmpty(EepromCompiler.Compile(_project.Document).Messages);
        }

        [TestMethod]
        public void Namen_aller_Ports_auch_ohne_platziertes_Gatter()
        {
            string full = new('x', 32);
            AddName(GateType.DIn, 0, " Tür ");
            AddName(GateType.DIn, 255, full);
            AddName(GateType.DOut, 1, "Licht");
            AddName(GateType.DOut, 2, "  ");
            AddName(GateType.DOut, 251, "Q251");
            for (int id = 252; id < 256; id++)
                AddName(GateType.DOut, id, $"Q{id}");
            AddName(GateType.VIn, 0, "App");
            AddName(GateType.VIn, 127, full);
            AddName(GateType.VOut, 1, "Büro");
            AddName(GateType.VOut, 127, full);

            AssertImage(CompileImage(),
                (0x9F80, "51 32 35 32" + string.Concat(Enumerable.Repeat(" 00", 28))),
                (0x9FA0, "51 32 35 33" + string.Concat(Enumerable.Repeat(" 00", 28))),
                (0x9FC0, "51 32 35 34" + string.Concat(Enumerable.Repeat(" 00", 28))),
                (0x9FE0, "51 32 35 35" + string.Concat(Enumerable.Repeat(" 00", 28))),
                (0xFF60, "51 32 35 31" + string.Concat(Enumerable.Repeat(" 00", 28))),
                (0xA000, "41 70 70" + string.Concat(Enumerable.Repeat(" 00", 29))),
                (0xAFE0, string.Join(' ', Enumerable.Repeat("78", 32))),
                (0xB020, "42 C3 BC 72 6F" + string.Concat(Enumerable.Repeat(" 00", 27))),
                (0xBFE0, string.Join(' ', Enumerable.Repeat("78", 32))),
                (0xC000, "54 C3 BC 72" + string.Concat(Enumerable.Repeat(" 00", 28))),
                (0xDFE0, string.Join(' ', Enumerable.Repeat("78", 32))),
                (0xE020, "4C 69 63 68 74" + string.Concat(Enumerable.Repeat(" 00", 27))));
        }

        [TestMethod]
        [DataRow(GateType.And, 0, "Name")]
        [DataRow(GateType.DIn, 256, "Name")]
        [DataRow(GateType.VIn, 128, "Name")]
        [DataRow(GateType.VOut, -1, "Name")]
        [DataRow(GateType.DIn, 0, "ääääääääääääääääx")] // 33 Byte
        [DataRow(GateType.DIn, 0, "a\tb")]
        public void Fehler_ungueltiger_Portname(GateType type, int id, string name)
        {
            AddName(type, id, name);

            Assert.IsNull(AssertOnlyMessage(MessageCode.InvalidIoName, MessageSeverity.Error).Location);
        }

        [TestMethod]
        public void Fehler_doppelter_Portname_verweist_auf_das_platzierte_Gatter()
        {
            var output = _page.Add(GateType.DOut, 3);
            _page.Wire(_page.Add(GateType.DIn, 0).Out(), output.In());
            AddName(GateType.DOut, 3, "A");
            AddName(GateType.DOut, 3, "B");

            var message = AssertOnlyMessage(MessageCode.InvalidIoName, MessageSeverity.Error);

            Assert.AreEqual(new MessageLocation(0, output.Key), message.Location);
        }

        [TestMethod]
        public void Fehler_im_Schaltplan_und_in_Namen_werden_zusammen_gemeldet()
        {
            var not = _page.Add(GateType.Not, 0);
            _page.Wire(not.Out(), not.In());
            AddName(GateType.DIn, 999, "Name");

            var result = EepromCompiler.Compile(_project.Document);

            Assert.IsNull(result.Image);
            CollectionAssert.AreEqual(new[] { MessageCode.InvalidIoName, MessageCode.CombinationalLoop }, result.Messages.Select(m => m.Code).ToArray());
        }

        [TestMethod]
        public void Auslastung_der_Beispielschaltung()
        {
            _page.AddFirmwareExample();
            _project.AddPage().Add(GateType.Mds, 7);
            _page.AddTarget("Licht"); // Flaggen belegen nichts, das Ziel ohne Quelle macht die Listen unbekannt

            AssertUsage("2/1000 1/45 1/30 ?/45 4/256 3/256 0/128 1/128 0/16");

            _page.Page.Gates.RemoveAt(_page.Page.Gates.Count - 1);
            AssertUsage("2/1000 1/45 1/30 1/45 4/256 3/256 0/128 1/128 0/16");
        }

        [TestMethod]
        public void Auslastung_nennt_auch_zu_viele_Listen()
        {
            for (int i = 0; i < 46; i++)
                Branch(i);

            AssertUsage("0/1000 0/45 0/30 46/45 46/256 92/256 0/128 0/128 0/16");
            Assert.IsTrue(EepromCompiler.Compile(_project.Document).Usage.Single(u => u.IsExceeded).Resource == ControllerResource.Lists);
        }

        /// <summary>Ein ungültiger Portname ändert nichts an den Verbindungen, die Listen bleiben zählbar.</summary>
        [TestMethod]
        public void Auslastung_bei_Fehler_ohne_Einfluss_auf_die_Listen()
        {
            FanOut(_page.Add(GateType.DIn, 0), 17);
            AddName(GateType.DIn, 999, "Name");

            AssertUsage("0/1000 0/45 0/30 2/45 1/256 17/256 0/128 0/128 0/16");
        }

        [TestMethod]
        public void Auslastung_mit_ungueltigem_Gattertyp()
        {
            _page.Add(GateType.None, 0);
            _page.Add((GateType)999, 0);
            _page.Add(GateType.And, 0);

            AssertUsage("1/1000 0/45 0/30 ?/45 0/256 0/256 0/128 0/128 0/16");
        }

        private void AssertUsage(string expected)
        {
            var usage = EepromCompiler.Compile(_project.Document).Usage;
            CollectionAssert.AreEqual(Enum.GetValues<ControllerResource>(), usage.Select(u => u.Resource).ToArray());
            Assert.AreEqual(expected, string.Join(' ', usage.Select(u => $"{u.Used?.ToString() ?? "?"}/{u.Available}")));
        }

        private void AddName(GateType type, int id, string name) =>
            _project.Document.IoNames.Add(new IoNameDocument { Type = type, Id = id, Name = name });

        private void FanOut(GateDocument source, int count) =>
            _page.Wire([source.Out(), .. Enumerable.Range(0, count).Select(i => _page.Add(GateType.DOut, i).In())]);

        /// <summary>Eingang mit zwei eigenen Ausgängen, braucht genau eine Liste.</summary>
        private GateDocument Branch(int index)
        {
            var input = _page.Add(GateType.DIn, index);
            _page.Wire(input.Out(), _page.Add(GateType.DOut, 2 * index).In(), _page.Add(GateType.DOut, (2 * index) + 1).In());
            return input;
        }

        private byte[] CompileImage()
        {
            var result = EepromCompiler.Compile(_project.Document);
            Assert.IsNotNull(result.Image, string.Join("\n", result.Messages));
            return result.Image;
        }

        private CompilerMessage AssertOnlyMessage(MessageCode code, MessageSeverity severity)
        {
            var result = EepromCompiler.Compile(_project.Document);
            Assert.HasCount(1, result.Messages, string.Join("\n", result.Messages));
            Assert.AreEqual(code, result.Messages[0].Code);
            Assert.AreEqual(severity, result.Messages[0].Severity);
            Assert.AreEqual(severity == MessageSeverity.Error, result.Image == null);
            return result.Messages[0];
        }

        /// <summary>IDs aufeinanderfolgender physischer Ausgänge in Little Endian.</summary>
        private static string Outputs(int first, int count) =>
            string.Join(' ', Enumerable.Range(first, count).Select(i => $"{i:X2} FC"));

        private static string Hex(byte[] image, int address, int length) =>
            string.Join(' ', image.Skip(address).Take(length).Select(b => b.ToString("X2")));

        /// <summary>Vergleicht das gesamte Abbild; alle nicht genannten Bytes müssen 0xFF sein, außer der Formatseite.</summary>
        private static void AssertImage(byte[] actual, params (int Address, string Bytes)[] expected)
        {
            byte[] image = Enumerable.Repeat((byte)0xFF, 65536).ToArray();
            new byte[] { 0x02, 0x03 }.CopyTo(image, 0xFF80);
            new byte[] { 0xA7, 0x53 }.CopyTo(image, 0xFFFE);
            foreach (var (address, bytes) in expected)
                Convert.FromHexString(bytes.Replace(" ", "")).CopyTo(image, address);

            Assert.HasCount(image.Length, actual);
            var differences = Enumerable.Range(0, image.Length).Where(i => image[i] != actual[i]).Take(20)
                .Select(i => $"0x{i:X4}: erwartet {image[i]:X2}, ist {actual[i]:X2}");
            Assert.AreEqual(string.Empty, string.Join("\n", differences));
        }
    }
}
