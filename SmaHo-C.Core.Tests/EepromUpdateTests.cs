using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Compiler;

namespace SmaHo_C_IDE.Core.Tests
{
    /// <summary>Welche Seiten geschrieben werden und in welcher Reihenfolge. Seitennummern als Zahlen laut Firmware-Doku.</summary>
    [TestClass]
    public sealed class EepromUpdateTests
    {
        private static readonly int[] InputPages = [0, 1, 2, 3, 4, 5]; // 0x0000-0x02FF
        private static readonly int[] DelayPages = [29, 30, 31]; // 0x0EB8-0x0FF2

        private static byte[] CreateEmpty() => Enumerable.Repeat((byte)0xFF, 65536).ToArray();

        private static byte[] CreateRandom(int seed)
        {
            byte[] image = new byte[65536];
            new Random(seed).NextBytes(image);
            return image;
        }

        private static byte[] Change(byte[] image, params int[] addresses)
        {
            byte[] changed = [.. image];
            foreach (int address in addresses)
                changed[address] ^= 0x01;
            return changed;
        }

        private static bool IsEqual(byte[] a, byte[] b, int page) =>
            EepromUpdate.GetPageData(a, page).SequenceEqual(EepromUpdate.GetPageData(b, page));

        private static bool IsEmpty(byte[] image, int page) => !EepromUpdate.GetPageData(image, page).ContainsAnyExcept((byte)0xFF);

        private static void Apply(byte[] image, EepromWrite write) => write.Data.CopyTo(image, write.Page * 128);

        private static string Describe(EepromUpdate update) => string.Join(" ", update.Writes.Select(w => $"{w.Kind.ToString()[0]}{w.Page}"));

        [TestMethod]
        public void Verwaltet_werden_Logik_und_Namen() =>
            CollectionAssert.AreEqual(Enumerable.Range(0, 45).Concat(Enumerable.Range(320, 192)).ToArray(), EepromUpdate.ManagedPages.ToArray());

        [TestMethod]
        public void Gleicher_Inhalt_schreibt_nichts()
        {
            byte[] image = CreateRandom(1);
            byte[] other = Change(image, 45 * 128, 0x9FFF);

            var update = EepromUpdate.Create(image, other);

            Assert.IsEmpty(update.ChangedPages);
            Assert.IsEmpty(update.Writes);
        }

        /// <summary>
        /// Jeder Zwischenstand ist ungefährlich: Solange Gatter aus altem und neuem Stand gemischt sind, sind alle Eingänge und
        /// Verzögerungen leer, und die Eingänge kommen erst zurück, wenn der Rest fertig ist.
        /// </summary>
        [TestMethod]
        [DataRow(1, 2)]
        [DataRow(1, 0)]
        [DataRow(0, 2)]
        public void Zwischenstaende_werden_nie_von_aussen_angestossen(int currentSeed, int targetSeed)
        {
            byte[] start = currentSeed == 0 ? CreateEmpty() : CreateRandom(currentSeed);
            byte[] target = targetSeed == 0 ? CreateEmpty() : CreateRandom(targetSeed);
            byte[] image = [.. start];
            int[] gatePages = Enumerable.Range(6, 39).Except(DelayPages).ToArray();

            foreach (var write in EepromUpdate.Create(start, target).Writes)
            {
                Apply(image, write);

                bool isOldLogic = gatePages.All(p => IsEqual(image, start, p));
                bool isNewLogic = gatePages.Concat(DelayPages).All(p => IsEqual(image, target, p));
                if (!isOldLogic && !isNewLogic)
                    Assert.IsTrue(InputPages.All(p => IsEmpty(image, p)), $"Eingänge nach Seite {write.Page}");
                if (!isOldLogic && !gatePages.All(p => IsEqual(image, target, p)))
                    Assert.IsTrue(DelayPages.All(p => IsEmpty(image, p)), $"Verzögerungen nach Seite {write.Page}");
            }

            for (int page = 0; page < 512; page++)
                Assert.IsTrue(IsEqual(image, page is >= 45 and < 320 ? start : target, page), $"Seite {page}");
        }

        [TestMethod]
        public void Geleerte_Seiten_werden_auch_unveraendert_wiederhergestellt()
        {
            byte[] current = CreateEmpty();
            current[0x0000] = 0; // I0
            current[0x0200] = 4; // VI0
            current[0x0EC0] = 1; // Verzögerung

            var update = EepromUpdate.Create(current, Change(current, 0x0300, 0x10A7, 0xC000));

            CollectionAssert.AreEqual(new[] { 6, 33, 384 }, update.ChangedPages.ToArray());
            Assert.AreEqual("N384 S0 S4 S29 L6 L33 L29 L0 L4", Describe(update));
        }

        [TestMethod]
        [DataRow(new[] { 0x0300 }, "L6", DisplayName = "Nur eine Seite")]
        [DataRow(new[] { 0x0000, 0x0100, 0x0200 }, "L0 L2 L4", DisplayName = "Nur Eingänge")]
        [DataRow(new[] { 0xA000, 0xFFFF }, "N320 N511", DisplayName = "Nur Namen")]
        public void Ohne_gefaehrlichen_Mischzustand_entfaellt_das_Leeren(int[] addresses, string expected)
        {
            byte[] current = CreateRandom(3);
            Assert.AreEqual(expected, Describe(EepromUpdate.Create(current, Change(current, addresses))));
        }

        [TestMethod]
        public void Unvollstaendiges_Abbild_wird_abgelehnt()
        {
            Assert.ThrowsExactly<ArgumentException>(() => EepromUpdate.Create(CreateEmpty(), new byte[100]));
            Assert.ThrowsExactly<ArgumentException>(() => EepromUpdate.Create(new byte[100], CreateEmpty()));
        }
    }
}
