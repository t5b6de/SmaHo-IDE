using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Text;

namespace SmaHo_C_IDE.Protocol.Tests
{
    /// <summary>Paketformat, Prüfsummen und Suche im Datenstrom, mit den Zahlen aus <c>uart-protokoll.md</c>.</summary>
    [TestClass]
    public sealed class PacketTests
    {
        private static readonly byte[] Ok = [0x5A, 0x04, 0xFF, 0x47, 0x2B, 0x80];

        /// <summary>OK der Firmware ohne CRC-16.</summary>
        private static readonly byte[] LegacyOk = [0x5A, 0x02, 0xFF, 0x47];

        private static string Describe(IEnumerable<Packet> packets) =>
            string.Join(" ", packets.Select(p => $"{p.Command:X2}:{Convert.ToHexString(p.Data)}"));

        private static string Parse(params byte[][] chunks)
        {
            var parser = new PacketParser();
            return Describe(chunks.SelectMany(c => parser.Push(c)).ToList());
        }

        [TestMethod]
        public void Pruefsummen_entsprechen_den_Pruefwerten()
        {
            byte[] text = Encoding.ASCII.GetBytes("123456789");
            Assert.AreEqual(0xA1, Crc8.Compute(text));
            Assert.AreEqual(0, Crc8.Compute([.. text, 0xA1]));
            Assert.AreEqual(0x29B1, Crc16.Compute(text));
            Assert.AreEqual(0, Crc16.Compute([.. text, 0x29, 0xB1]));
        }

        /// <summary>Alle Beispiele aus §2.1. VINP_SET sendet die IDE nie, hier geht es nur um das Format.</summary>
        [TestMethod]
        [DataRow("5A0301587D", 0x01, "", DisplayName = "PING")]
        [DataRow("5A04FF472B80", 0xFF, "47", DisplayName = "ST G")]
        [DataRow("5A030518F9", 0x05, "", DisplayName = "INFO_REQ")]
        [DataRow("5A07A502010203433B", 0xA5, "02010203", DisplayName = "INFO_RES")]
        [DataRow("5A050D05019500", 0x0D, "0501", DisplayName = "VINP_SET")]
        [DataRow("5A050A0003CF27", 0x0A, "0003", DisplayName = "READ_EE")]
        public void Beispielpakete_der_Dokumentation(string bytes, int command, string data)
        {
            Assert.AreEqual(bytes, Convert.ToHexString(new Packet((byte)command, Convert.FromHexString(data)).ToBytes()));
            Assert.AreEqual($"{command:X2}:{data}", Parse(Convert.FromHexString(bytes)));
        }

        [TestMethod]
        public void Ein_Paket_fasst_hoechstens_131_Datenbytes()
        {
            byte[] largest = new Packet(0x10, new byte[131]).ToBytes();
            Assert.HasCount(136, largest);
            Assert.AreEqual(134, largest[1]);
            Assert.AreEqual($"10:{new string('0', 262)}", Parse(largest));
            Assert.ThrowsExactly<ArgumentException>(() => new Packet(0x10, new byte[132]));
        }

        /// <summary>Lesen und Übertragen, aber nichts, was direkt schaltet: kein OUT (02), VINP_SET (0D) oder LED_CTR (0E).</summary>
        [TestMethod]
        public void Es_gibt_keine_schaltenden_Befehle() =>
            CollectionAssert.AreEquivalent(new byte[] { 0x01, 0x05, 0x0A, 0x0F, 0xBA, 0xCC }, Enum.GetValues<HostCommand>().Select(c => (byte)c).ToArray());

        /// <summary>Erstes Paket mit dieser Eigenschaft, um 0x5A an eine bestimmte Stelle zu bekommen.</summary>
        private static Packet FindPacket(Func<byte[], bool> condition) =>
            Enumerable.Range(0, 0x10000).Select(i => new Packet(0x53, [(byte)(i >> 8), (byte)i])).First(p => condition(p.ToBytes()));

        [TestMethod]
        public void Parser_findet_Pakete_bei_jeder_Teilung()
        {
            Packet[] packets =
            [
                new(0xFF, [0x47]),
                new(0x03, [0x5A, 0x01]),
                new(0x53, new byte[0x5A - 3]), // 0x5A in der Länge
                new(0x5A, [0x5A, 0x5A, 0x04, 0xFF, 0x47]),
                new(0x53, Ok), // vollständiges Paket in den Daten
                FindPacket(b => b[^2] == 0x5A),
                FindPacket(b => b[^1] == 0x5A),
                new(0xFF, [0x47])
            ];
            byte[] stream = packets.SelectMany(p => p.ToBytes()).ToArray();
            string expected = Describe(packets);

            Assert.AreEqual(expected, Parse(stream));
            Assert.AreEqual(expected, Parse(stream.Select(b => new[] { b }).ToArray()));
            for (int i = 0; i <= stream.Length; i++)
                Assert.AreEqual(expected, Parse(stream[..i], stream[i..]));
        }

        [TestMethod]
        [DataRow(new byte[] { 0x00, 0x47, 0xFF }, DisplayName = "Fremde Bytes")]
        [DataRow(new byte[] { 0x5A, 0x00 }, DisplayName = "Länge 0")]
        [DataRow(new byte[] { 0x5A, 0x02 }, DisplayName = "Länge 2")]
        [DataRow(new byte[] { 0x5A, 0x02, 0xFF }, DisplayName = "Halbes OK im alten Format")]
        [DataRow(new byte[] { 0x5A, 0x87 }, DisplayName = "Länge 135")]
        [DataRow(new byte[] { 0x5A, 0x04, 0xFF, 0x47, 0x2B, 0x81 }, DisplayName = "Falsche CRC")]
        [DataRow(new byte[] { 0x5A, 0x04, 0xFF }, DisplayName = "Paket verschluckt den Anfang des nächsten")]
        [DataRow(new byte[] { 0x5A, 0x03, 0xFF }, DisplayName = "Länge endet mitten im nächsten Paket")]
        public void Parser_findet_nach_Stoerungen_wieder_an(byte[] garbage)
        {
            byte[] stream = [.. garbage, .. Ok];
            Assert.AreEqual("FF:47", Parse(stream));
            Assert.AreEqual("FF:47", Parse(stream.Select(b => new[] { b }).ToArray()));
        }

        [TestMethod]
        public void Jedes_verfaelschte_Bit_macht_ein_Paket_ungueltig()
        {
            for (int bit = 0; bit < Ok.Length * 8; bit++)
            {
                byte[] damaged = [.. Ok];
                damaged[bit / 8] ^= (byte)(1 << (bit % 8));
                var parser = new PacketParser();
                Assert.IsEmpty(parser.Push(damaged));
                Assert.IsEmpty(parser.Flush());
            }
        }

        [TestMethod]
        public void Empfangspause_gibt_Pakete_hinter_falschen_Anfaengen_frei()
        {
            var parser = new PacketParser();
            byte[] falseStarts = [0x5A, 0x86, 0x53, 0x5A, 0x50, 1];
            Assert.IsEmpty(parser.Push([.. falseStarts, .. Ok, .. Ok, 0x5A, 0x20, 1]));
            Assert.IsTrue(parser.HasPendingBytes);

            Assert.AreEqual("FF:47 FF:47", Describe(parser.Flush()));

            Assert.IsFalse(parser.HasPendingBytes);

            // Ein einzelnes Sync macht aus dem nächsten die Länge 90
            Assert.IsEmpty(parser.Push([0x5A, .. Ok]));
            Assert.AreEqual("FF:47", Describe(parser.Flush()));
            Assert.AreEqual("FF:47", Describe(parser.Push(Ok)));
        }

        [TestMethod]
        public void OK_ohne_CRC_wird_bei_jeder_Teilung_gezaehlt()
        {
            byte[] stream = [0x5A, 0x03, 0x03, 0x05, 0x01, .. LegacyOk, .. Ok]; // davor ein Ereignis im alten Format
            for (int i = 0; i <= stream.Length; i++)
            {
                var parser = new PacketParser();
                Assert.AreEqual("FF:47", Describe([.. parser.Push(stream[..i]), .. parser.Push(stream[i..])]));
                Assert.AreEqual(1, parser.LegacyOkCount);
            }
        }

        [TestMethod]
        public void OK_ohne_CRC_zaehlt_nicht_in_gueltigen_Paketen()
        {
            var parser = new PacketParser();
            Assert.HasCount(1, parser.Push(new Packet(0x53, LegacyOk).ToBytes()));
            Assert.AreEqual(0, parser.LegacyOkCount);
        }
    }
}
