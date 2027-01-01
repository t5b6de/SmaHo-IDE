using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Text;

namespace SmaHo_C_IDE.Protocol.Tests
{
    /// <summary>Paketformat, Prüfsumme und Suche im Datenstrom, mit den Zahlen aus <c>uart-protokoll.md</c>.</summary>
    [TestClass]
    public sealed class PacketTests
    {
        private static readonly byte[] Ok = [0x5A, 0x02, 0xFF, 0x47];

        private static string Describe(IEnumerable<Packet> packets) =>
            string.Join(" ", packets.Select(p => $"{p.Command:X2}:{Convert.ToHexString(p.Data)}"));

        private static string Parse(params byte[][] chunks)
        {
            var parser = new PacketParser();
            return Describe(chunks.SelectMany(c => parser.Push(c)).ToList());
        }

        [TestMethod]
        public void Pruefsumme_entspricht_dem_Pruefwert()
        {
            Assert.AreEqual(0xA1, Crc8.Compute(Encoding.ASCII.GetBytes("123456789")));
            Assert.AreEqual(0, Crc8.Compute([.. Encoding.ASCII.GetBytes("123456789"), 0xA1]));
        }

        [TestMethod]
        public void Befehle_sind_wie_dokumentiert_aufgebaut()
        {
            CollectionAssert.AreEqual(new byte[] { 0x5A, 0x01, 0x01 }, new Packet((byte)HostCommand.Ping, []).ToBytes());
            CollectionAssert.AreEqual(new byte[] { 0x5A, 0x03, 0x0A, 0x01, 0xFF }, new Packet((byte)HostCommand.ReadEeprom, [0x01, 0xFF]).ToBytes());
            Assert.HasCount(151, new Packet(1, new byte[148]).ToBytes());
            Assert.ThrowsExactly<ArgumentException>(() => new Packet(1, new byte[149]));
        }

        /// <summary>Lesen und Übertragen, aber nichts, was direkt schaltet: kein OUT (02), VINP_SET (0D) oder LED_CTR (0E).</summary>
        [TestMethod]
        public void Es_gibt_keine_schaltenden_Befehle() =>
            CollectionAssert.AreEquivalent(new byte[] { 0x01, 0x05, 0x0A, 0x0F, 0xBA, 0xCC }, Enum.GetValues<HostCommand>().Select(c => (byte)c).ToArray());

        [TestMethod]
        public void Parser_findet_Pakete_bei_jeder_Teilung()
        {
            byte[] stream = [.. Ok, 0x5A, 0x03, 0x03, 0x5A, 0x01, .. Ok];
            const string expected = "FF:47 03:5A01 FF:47";

            Assert.AreEqual(expected, Parse(stream));
            Assert.AreEqual(expected, Parse(stream.Select(b => new[] { b }).ToArray()));
            for (int i = 0; i <= stream.Length; i++)
                Assert.AreEqual(expected, Parse(stream[..i], stream[i..]));
        }

        [TestMethod]
        [DataRow(new byte[] { 0x00, 0x47, 0xFF }, DisplayName = "Fremde Bytes")]
        [DataRow(new byte[] { 0x5A, 0x00 }, DisplayName = "Länge 0")]
        [DataRow(new byte[] { 0x5A, 0x96 }, DisplayName = "Länge 150")]
        [DataRow(new byte[] { 0x5A, 0x09, 0xFF }, DisplayName = "Falsche Länge für den Befehl")]
        public void Parser_findet_nach_Stoerungen_wieder_an(byte[] garbage) => Assert.AreEqual("FF:47", Parse([.. garbage, .. Ok]));

        [TestMethod]
        public void Parser_nimmt_Laengen_von_1_bis_149_an()
        {
            Assert.AreEqual("10:", Parse([0x5A, 0x01, 0x10]));
            Assert.AreEqual($"10:{new string('0', 296)}", Parse([0x5A, 149, 0x10, .. new byte[148]]));
        }

        [TestMethod]
        public void Reset_verwirft_ein_angefangenes_Paket()
        {
            var parser = new PacketParser();
            Assert.IsEmpty(parser.Push([0x5A, 0x20, 0x53, 1, 2, 3]));

            parser.Reset();

            Assert.AreEqual("FF:47", Describe(parser.Push(Ok)));
        }
    }
}
