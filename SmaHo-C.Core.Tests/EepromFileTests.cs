using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Compiler;

namespace SmaHo_C_IDE.Core.Tests
{
    [TestClass]
    public sealed class EepromFileTests : IDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("smaho-test-").FullName;

        private string FilePath => Path.Combine(_folder, "Haus.bin");

        public void Dispose() => Directory.Delete(_folder, recursive: true);

        [TestMethod]
        public void Laedt_was_gespeichert_wurde()
        {
            byte[] image = Enumerable.Range(0, 65536).Select(i => (byte)(i * 7)).ToArray();
            EepromFile.Save(FilePath, image);

            CollectionAssert.AreEqual(image, EepromFile.Load(FilePath));
        }

        [TestMethod]
        [DataRow(0)]
        [DataRow(65535)]
        [DataRow(65537)]
        public void Laedt_nur_vollstaendige_Abbilder(int size)
        {
            File.WriteAllBytes(FilePath, new byte[size]);

            var exception = Assert.ThrowsExactly<InvalidDataException>(() => EepromFile.Load(FilePath));

            StringAssert.Contains(exception.Message, $"{size} Byte");
            StringAssert.Contains(exception.Message, "65536");
        }

        [TestMethod]
        public void Ersetzt_die_vorhandene_Datei_ohne_Reste()
        {
            File.WriteAllText(FilePath, "alt");
            byte[] image = new byte[65536];
            image[^1] = 0x5A;

            EepromFile.Save(FilePath, image);

            CollectionAssert.AreEqual(image, File.ReadAllBytes(FilePath));
            Assert.HasCount(1, Directory.GetFiles(_folder));
        }

        [TestMethod]
        public void Schreibt_nur_vollstaendige_Abbilder()
        {
            File.WriteAllText(FilePath, "alt");

            Assert.ThrowsExactly<ArgumentException>(() => EepromFile.Save(FilePath, new byte[65535]));

            Assert.AreEqual("alt", File.ReadAllText(FilePath));
        }

        [TestMethod]
        public void Fehlschlag_erhaelt_die_vorhandene_Datei_und_raeumt_auf()
        {
            File.WriteAllText(FilePath, "alt");
            using (new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                try
                {
                    EepromFile.Save(FilePath, new byte[65536]);
                    Assert.Fail("Die Datei ist gesperrt");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }

            Assert.AreEqual("alt", File.ReadAllText(FilePath));
            Assert.HasCount(1, Directory.GetFiles(_folder));
        }
    }
}
