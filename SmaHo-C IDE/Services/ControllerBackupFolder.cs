using SmaHo_C_IDE.Compiler;
using System.IO;

namespace SmaHo_C_IDE.Services
{
    /// <summary>
    /// Ordner mit dem vollständigen EEPROM der Steuerung vor jeder Übertragung. Die Dateien werden nie automatisch gelöscht:
    /// Eine davon kann der einzige Stand einer Schaltung sein, und mit 64 KiB je Übertragung fallen sie nicht ins Gewicht.
    /// </summary>
    public sealed class ControllerBackupFolder(string folder)
    {
        /// <summary>
        /// Liegt bei den Dokumenten und nicht bei den Programmdaten, weil der Benutzer die Dateien selbst finden und mitsichern
        /// soll. Nur <see cref="App"/> verwendet ihn.
        /// </summary>
        public static string UserFolder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "SmaHo-C IDE", "Sicherungen der Steuerung");

        public string Folder { get; } = folder;

        /// <summary>Schreibt eine neue Datei und liest sie zur Kontrolle zurück.</summary>
        /// <param name="isIncomplete">
        /// Die Steuerung war schon im Programmiermodus, der Inhalt ist also womöglich der einer gescheiterten Übertragung. Steht im
        /// Dateinamen, damit beim Zurückspielen nicht diese Datei gewählt wird.
        /// </param>
        /// <returns>Pfad der Sicherung.</returns>
        /// <exception cref="IOException">Nicht gesichert.</exception>
        /// <exception cref="UnauthorizedAccessException">Kein Schreibrecht.</exception>
        public string Save(byte[] image, DateTime time, bool isIncomplete)
        {
            // Ohne Dokumente-Ordner wäre der Pfad relativ und die Sicherung nicht auffindbar
            if (!Path.IsPathFullyQualified(Folder))
                throw new IOException("Der Ordner für die Sicherungen wurde nicht gefunden.");

            Directory.CreateDirectory(Folder);
            string name = $"Steuerung {time:yyyy-MM-dd HH-mm-ss}{(isIncomplete ? " (womöglich unvollständig)" : string.Empty)}";
            string path = Path.Combine(Folder, name + EepromFile.FileExtension);
            for (int number = 2; File.Exists(path); number++)
                path = Path.Combine(Folder, $"{name} {number}{EepromFile.FileExtension}");

            EepromFile.Save(path, image);
            if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(image))
                throw new IOException($"Die Datei \"{path}\" enthält nach dem Schreiben andere Daten.");

            return path;
        }
    }
}
