using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Services;
using System.IO;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Reihe der Sicherungen .shc0 bis .shc9, nur in einem eigenen temporären Ordner.</summary>
    [TestClass]
    public sealed class BackupFilesTests : IDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("smaho-test-").FullName;
        private BackupFiles Files => BackupFiles.ForProject(Path.Combine(_folder, "Haus v1.2.smaho"));

        public void Dispose() => Directory.Delete(_folder, recursive: true);

        /// <summary>Inhalte nach Nummer, "-" für eine Lücke.</summary>
        private string Content => string.Join(" ", Enumerable.Range(0, BackupFiles.Count)
            .Select(i => File.Exists(Files.GetPath(i)) ? File.ReadAllText(Files.GetPath(i)) : "-"));

        private void Fill(int count)
        {
            for (int i = 0; i < count; i++)
                Files.Add($"s{i}");
        }

        [TestMethod]
        public void Neueste_hat_Nummer_0_und_nur_die_aelteste_faellt_weg()
        {
            Fill(3);
            Assert.AreEqual("s2 s1 s0 - - - - - - -", Content);
            Assert.AreEqual(Path.Combine(_folder, "Haus v1.2.shc0"), Files.Existing[0]);

            for (int i = 3; i < 12; i++)
                Files.Add($"s{i}");

            Assert.AreEqual("s11 s10 s9 s8 s7 s6 s5 s4 s3 s2", Content);
            Assert.HasCount(BackupFiles.Count, Directory.GetFiles(_folder));
        }

        [TestMethod]
        public void Unveraenderter_Stand_wird_nicht_erneut_gesichert()
        {
            Fill(2);
            Files.Add("s1");
            Assert.AreEqual("s1 s0 - - - - - - - -", Content);

            // Ein früherer Stand ist eine Änderung gegenüber der neuesten Sicherung
            Files.Add("s0");
            Assert.AreEqual("s0 s1 s0 - - - - - - -", Content);
        }

        [TestMethod]
        [DataRow(0)]
        [DataRow(1)]
        [DataRow(4)]
        [DataRow(8)]
        [DataRow(9)]
        public void Abbruch_an_jeder_Stelle_verliert_hoechstens_die_aelteste(int lockedNumber)
        {
            Fill(10);
            for (int attempt = 0; attempt < 3; attempt++)
            {
                // Eine gesperrte Datei hält das Weiterschieben genau dort an, wo sonst ein Absturz wäre
                using var locked = new FileStream(Files.GetPath(lockedNumber), FileMode.Open, FileAccess.Read, FileShare.Read);
                Assert.Throws<Exception>(() => Files.Add("neu"));
            }

            var remaining = Content.Split(' ');
            for (int i = 1; i < 10; i++)
                CollectionAssert.Contains(remaining, $"s{i}");
            CollectionAssert.DoesNotContain(remaining, "neu");

            Files.Add("neu");
            Assert.AreEqual("neu s9 s8 s7 s6 s5 s4 s3 s2 s1", Content);
            Assert.HasCount(BackupFiles.Count, Directory.GetFiles(_folder));
        }

        [TestMethod]
        public void Absturz_vor_dem_letzten_Schritt_laesst_die_bisher_neueste_auffindbar()
        {
            Fill(3);
            File.Move(Files.GetPath(2), Files.GetPath(3));
            File.Move(Files.GetPath(1), Files.GetPath(2));
            File.Move(Files.GetPath(0), Files.GetPath(1));
            File.WriteAllText(Path.Combine(_folder, "Haus v1.2.shc.tmp"), "halb");

            Assert.AreEqual(Files.GetPath(1), Files.Existing[0]);
            Files.Add("s2");
            Assert.AreEqual("- s2 s1 s0 - - - - - -", Content);

            Files.Add("s3");
            Assert.AreEqual("s3 s2 s1 s0 - - - - - -", Content);
        }

        [TestMethod]
        public void Zwei_Fenster_verdraengen_sich_nicht_mit_unveraenderten_Staenden()
        {
            Fill(1);
            string a = Files.Add("A");
            string b = Files.Add("B");
            for (int i = 0; i < 20; i++)
            {
                a = Files.Add("A", a);
                b = Files.Add("B", b);
            }

            Assert.AreEqual("B A s0 - - - - - - -", Content);
        }

        [TestMethod]
        public void Gleichzeitiges_Sichern_beschaedigt_nichts()
        {
            // Verlierer eines Zusammenstoßes melden einen Fehler und versuchen es später erneut
            var written = new System.Collections.Concurrent.ConcurrentQueue<string>();
            Parallel.For(0, 200, i =>
            {
                string text = $"Stand{i:000}" + new string('x', 5000);
                try
                {
                    Files.Add(text);
                    written.Enqueue(text);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            });

            // Jeder gemeldete Erfolg steht vollständig da, soweit er unter die letzten zehn fällt
            var contents = Files.Existing.Select(File.ReadAllText).ToList();
            Assert.HasCount(Math.Min(BackupFiles.Count, written.Count), contents);
            Assert.HasCount(contents.Count, contents.Distinct().ToList());
            CollectionAssert.IsSubsetOf(contents, written.ToList());
        }

        [TestMethod]
        [DataRow("a.shc0", true)]
        [DataRow("a.SHC9", true)]
        [DataRow("a.shc", false)]
        [DataRow("a.shc10", false)]
        [DataRow("a.shcx", false)]
        [DataRow("a.smaho", false)]
        public void Sicherungen_sind_an_der_Endung_erkennbar(string name, bool expected)
        {
            Assert.AreEqual(expected, BackupFiles.IsBackup(name));
        }

        [TestMethod]
        public void Sicherung_fuehrt_zum_urspruenglichen_Projekt()
        {
            Assert.AreEqual(Path.Combine(_folder, "Haus v1.2.smaho"), BackupFiles.GetProjectPath(Files.GetPath(3)));
        }
    }
}
