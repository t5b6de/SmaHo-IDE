using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Models;
using System.Text;

namespace SmaHo_C_IDE.Core.Tests
{
    /// <summary>Formatseite laut eeprom-speicherlayout.md §4.8. Adressen und Bytes stehen bewusst als Zahlen hier.</summary>
    [TestClass]
    public sealed class EepromFormatTests
    {
        private static byte[] CreateImage(params (int Address, byte[] Bytes)[] content)
        {
            byte[] image = Enumerable.Repeat((byte)0xFF, 65536).ToArray();
            foreach (var (address, bytes) in content)
                bytes.CopyTo(image, address);
            return image;
        }

        /// <summary>I0 -> Q0</summary>
        private static readonly (int, byte[]) Logic = (0x0000, [0x00, 0xFC]);

        private static (int, byte[])[] Page(byte major, byte minor, ushort crc) =>
            [(0xFF80, [major, minor]), (0xFFFE, [(byte)crc, (byte)(crc >> 8)])];

        private static byte[] Name(string name) => Encoding.UTF8.GetBytes(name.PadRight(32 - Encoding.UTF8.GetByteCount(name) + name.Length, '\0'));

        private static EepromFormatKind GetKind(params (int, byte[])[] content) => EepromFormat.Read(CreateImage(content)).Kind;

        [TestMethod]
        public void Formatseite_aus_der_Firmware_Doku()
        {
            byte[] image = EepromFormat.Upgrade(CreateImage());

            CollectionAssert.AreEqual(CreateImage(Page(2, 3, 0x53A7)), image);
            Assert.AreEqual(new EepromFormat(EepromFormatKind.Valid, new Version(2, 3)), EepromFormat.Read(image));
        }

        /// <summary>Prüfsummen unabhängig berechnet.</summary>
        [TestMethod]
        [DataRow((byte)2, (byte)4, 0x6BC1)]
        [DataRow((byte)3, (byte)0, 0xDD21)]
        public void Andere_Version_mit_richtiger_Pruefsumme_ist_unbekannt(byte major, byte minor, int crc)
        {
            byte[] image = CreateImage([Logic, .. Page(major, minor, (ushort)crc)]);
            var format = EepromFormat.Read(image);

            Assert.AreEqual(new EepromFormat(EepromFormatKind.UnknownVersion, new Version(major, minor)), format);
            Assert.IsFalse(format.CanUpgrade);
            StringAssert.Contains(format.Description, $"Format {major}.{minor}");
            Assert.ThrowsExactly<InvalidOperationException>(() => EepromFormat.Upgrade(image));
            Assert.AreEqual(DecodeMessageCode.InvalidFormat, EepromDecoder.Decode(image).Messages.Single().Code);
        }

        [TestMethod]
        public void Fehlende_Seite_ist_nur_mit_Inhalt_auffaellig()
        {
            Assert.AreEqual(EepromFormatKind.Empty, GetKind());
            Assert.AreEqual(EepromFormatKind.Empty, GetKind((0x1674, [0x00]), (0x9F7F, [0x00])), "Der freie Bereich zählt nicht");
            Assert.AreEqual(EepromFormatKind.Missing, GetKind(Logic));
            Assert.AreEqual(EepromFormatKind.Missing, GetKind((0x1673, [0x00])));
            Assert.AreEqual(EepromFormatKind.Missing, GetKind((0x9F80, Name("Q252"))));
        }

        [TestMethod]
        [DataRow(0xFF80, (byte)0x03)]
        [DataRow(0xFF81, (byte)0xFF)]
        [DataRow(0xFFC0, (byte)0x00)]
        [DataRow(0xFFFF, (byte)0xFF)]
        public void Beschaedigte_Seite_gilt_nicht_als_Name(int address, byte value)
        {
            byte[] image = CreateImage([Logic, .. Page(2, 3, 0x53A7), (address, [value])]);
            Assert.AreEqual(EepromFormatKind.Damaged, EepromFormat.Read(image).Kind);

            byte[] upgraded = EepromFormat.Upgrade(image);

            CollectionAssert.AreEqual(CreateImage([Logic, .. Page(2, 3, 0x53A7)]), upgraded);
        }

        [TestMethod]
        public void Nur_teilweise_lesbare_Namen_werden_nicht_uebernommen()
        {
            byte[] image = CreateImage(Logic, (0xFF80, Name("Licht")), (0xFFA0, [0x41, 0x00, 0x42]));

            Assert.AreEqual(EepromFormatKind.Damaged, EepromFormat.Read(image).Kind);
            Assert.IsEmpty(EepromDecoder.Decode(EepromFormat.Upgrade(image)).Project!.IoNames);
        }

        /// <summary>Q251 bleibt, Q252 bis Q255 ziehen um. Der letzte Name darf alle 32 Byte belegen.</summary>
        [TestMethod]
        public void Umstellung_von_2_2_verschiebt_die_Namen()
        {
            string full = new('ä', 16);
            byte[] old = CreateImage(Logic, (0xFF60, Name("Q251")), (0xFF80, Name("Tür")), (0xFFE0, Name(full)));
            byte[] before = [.. old];
            Assert.AreEqual(EepromFormatKind.LegacyNames, EepromFormat.Read(old).Kind);

            byte[] upgraded = EepromFormat.Upgrade(old);

            CollectionAssert.AreEqual(before, old, "Das Original bleibt unverändert");
            CollectionAssert.AreEqual(
                CreateImage([Logic, (0xFF60, Name("Q251")), (0x9F80, Name("Tür")), (0x9FE0, Name(full)), .. Page(2, 3, 0x53A7)]), upgraded);
            var decoded = EepromDecoder.Decode(upgraded);
            Assert.IsEmpty(decoded.Messages);
            Assert.AreEqual(
                $"{GateType.DOut}251 Q251, {GateType.DOut}252 Tür, {GateType.DOut}255 {full}",
                string.Join(", ", decoded.Project!.IoNames.Select(n => $"{n.Type}{n.Id} {n.Name}")));
            CollectionAssert.AreEqual(upgraded, EepromCompiler.Compile(decoded.Project).Image);
        }

        /// <summary>Abgebrochene Übertragung im neuen Format: Die Seite ist leer, die Namen stehen schon an der neuen Adresse.</summary>
        [TestMethod]
        public void Umstellung_behaelt_schon_verschobene_Namen()
        {
            byte[] upgraded = EepromFormat.Upgrade(CreateImage(Logic, (0x9F80, Name("Neu"))));

            CollectionAssert.AreEqual(CreateImage([Logic, (0x9F80, Name("Neu")), .. Page(2, 3, 0x53A7)]), upgraded);
        }

        [TestMethod]
        public void Reservierte_Bytes_der_Steuerung_bleiben_erhalten()
        {
            // Unabhängig berechnet: 02 03 12, Rest 0xFF
            byte[] current = CreateImage([.. Page(2, 3, 0x275B), (0xFF82, [0x12])]);
            byte[] target = CreateImage([Logic, .. Page(2, 3, 0x53A7)]);
            Assert.AreEqual(EepromFormatKind.Valid, EepromFormat.Read(current).Kind);

            byte[] merged = EepromFormat.KeepReserved(current, target);

            CollectionAssert.AreEqual(CreateImage([Logic, .. Page(2, 3, 0x275B), (0xFF82, [0x12])]), merged);
            Assert.AreSame(target, EepromFormat.KeepReserved(CreateImage(Logic), target), "Ohne gültige Seite gibt es nichts zu übernehmen");
            Assert.AreSame(target, EepromFormat.KeepReserved(CreateImage([(0xFF82, [0x12]), .. Page(2, 3, 0x53A7)]), target), "Beschädigt");
        }
    }
}
