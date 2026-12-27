using SmaHo_C_IDE.Models.Project;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace SmaHo_C_IDE.Services
{
    /// <summary>
    /// Die Sicherungen eines Projekts: <c>Name.shc0</c> (neueste) bis <c>Name.shc9</c> (älteste), jeweils vollständige
    /// Projektdateien. Mehrere Fenster dürfen gleichzeitig in dieselbe Reihe schreiben.
    /// </summary>
    /// <param name="basePath">Pfad ohne die Endung <c>.shc#</c>.</param>
    public sealed class BackupFiles(string basePath)
    {
        public const int Count = 10;

        private const string cExtension = ".shc";
        private const string cTemporaryExtension = cExtension + ".tmp";
        private const string cLockExtension = cExtension + ".lock";

        /// <summary>Sicherungen neben der Projektdatei.</summary>
        public static BackupFiles ForProject(string projectPath) => new(
            projectPath.EndsWith(ProjectSerializer.FileExtension, StringComparison.OrdinalIgnoreCase)
                ? projectPath[..^ProjectSerializer.FileExtension.Length]
                : projectPath);

        public static bool IsBackup(string path)
        {
            string extension = Path.GetExtension(path);
            return extension.Length == cExtension.Length + 1
                && extension.StartsWith(cExtension, StringComparison.OrdinalIgnoreCase)
                && char.IsAsciiDigit(extension[^1]);
        }

        /// <summary>Sicherung oder Hilfsdatei, die ein Absturz beim Schreiben übrig lassen kann.</summary>
        public static bool IsBackupOrRemainder(string path) =>
            IsBackup(path)
            || path.EndsWith(cTemporaryExtension, StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(cLockExtension, StringComparison.OrdinalIgnoreCase);

        /// <summary>Muster aller Sicherungen für Dateidialoge.</summary>
        public static string DialogPattern => string.Join(";", Enumerable.Range(0, Count).Select(i => $"*{cExtension}{i}"));

        /// <summary>Projektdatei, zu der die Sicherung gehört.</summary>
        public static string GetProjectPath(string backupPath) =>
            Path.Combine(Path.GetDirectoryName(backupPath) ?? string.Empty, Path.GetFileNameWithoutExtension(backupPath) + ProjectSerializer.FileExtension);

        /// <summary>Kennung eines Standes, um ihn ohne Kopie seines Inhalts wiederzuerkennen.</summary>
        public static string GetState(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

        /// <summary>Kennung des Standes in einer Datei.</summary>
        public static string ReadState(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Convert.ToHexString(SHA256.HashData(stream));
        }

        public string GetPath(int number) => $"{basePath}{cExtension}{number}";

        /// <summary>Vorhandene Sicherungen, die neueste zuerst. Nach einem Abbruch können Nummern fehlen.</summary>
        public IReadOnlyList<string> Existing => Enumerable.Range(0, Count).Select(GetPath).Where(File.Exists).ToList();

        /// <summary>Nimmt einen Stand als neueste Sicherung auf, sofern er sich von der bisher neuesten unterscheidet.</summary>
        /// <param name="ownState">
        /// Zuletzt von diesem Fenster gesicherter Stand. Ist er unverändert und noch vorhanden, wird nichts geschrieben:
        /// Zwei Fenster mit verschiedenen Ständen würden sonst abwechselnd dieselben sichern und die älteren verdrängen.
        /// </param>
        /// <returns>Kennung des Standes, unabhängig davon, ob geschrieben wurde.</returns>
        /// <exception cref="IOException">Nicht möglich, z. B. gesperrt; außer der ältesten bleibt jede Sicherung erhalten.</exception>
        /// <exception cref="UnauthorizedAccessException">Kein Schreibrecht.</exception>
        public string Add(string text, string? ownState = null)
        {
            string state = GetState(text);
            using var otherWindows = new FileStream(
                basePath + cLockExtension, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);

            var existing = Existing;
            if (existing.Count > 0
                && (ReadState(existing[0]) == state || (state == ownState && existing.Skip(1).Any(p => ReadState(p) == state))))
                return state;

            string temporaryPath = basePath + cTemporaryExtension;
            try
            {
                // Erst vollständig schreiben, dann Platz schaffen: Bis dahin ist keine vorhandene Sicherung berührt
                using (var stream = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.Write(Encoding.UTF8.GetBytes(text));
                    stream.Flush(flushToDisk: true);
                }

                MakeRoom();
                File.Move(temporaryPath, GetPath(0));
            }
            catch
            {
                TryDelete(temporaryPath);
                throw;
            }

            return state;
        }

        /// <summary>
        /// Schiebt die Sicherungen bis zur ersten Lücke weiter, von hinten nach vorn. Jeder Schritt benennt nur um; nach einem
        /// Abbruch bleibt eine Lücke, die der nächste Versuch auffüllt, statt noch eine Sicherung zu verdrängen.
        /// </summary>
        private void MakeRoom()
        {
            int gap = 0;
            while (gap < Count && File.Exists(GetPath(gap)))
                gap++;

            const int oldest = Count - 1;
            bool isFull = gap > oldest;

            // Ersetzt wird allein die älteste, und nur, wenn kein Platz frei ist
            for (int i = Math.Min(gap, oldest); i > 0; i--)
                File.Move(GetPath(i - 1), GetPath(i), overwrite: isFull && i == oldest);
        }

        internal static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Eine übrig gebliebene Datei schadet nicht
            }
        }
    }
}
