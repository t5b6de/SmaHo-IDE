using SmaHo_C_IDE.Models.Project;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace SmaHo_C_IDE.Services
{
    /// <summary>
    /// Zuletzt geöffnete Projekte eines Benutzers, das neueste zuerst. Eine eigene Datei neben den Einstellungen, damit
    /// Fenster, die ihre Einstellungen speichern, die Liste nicht mit einem alten Stand überschreiben. Prüft nie, ob ein
    /// Projekt noch vorhanden ist. Nur <see cref="App"/> verwendet <see cref="UserFilePath"/>; Tests geben einen eigenen
    /// Pfad an.
    /// </summary>
    public sealed class RecentProjectsStore(string path)
    {
        public const int MaxCount = 10;

        private const int cAttempts = 20;
        private const int cAttemptDelayMilliseconds = 25;

        public static string UserFilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SmaHo-C IDE", "recent.json");

        // Umlaute und & im Pfad lesbar lassen
        private static readonly JsonSerializerOptions Options = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        /// <summary>Liest die Liste. Ungültige Einträge fehlen darin; eine fehlende oder unbrauchbare Datei ergibt eine leere.</summary>
        /// <exception cref="IOException">Vorhandene Datei nicht lesbar, z. B. gesperrt.</exception>
        /// <exception cref="UnauthorizedAccessException">Kein Leserecht.</exception>
        public IReadOnlyList<string> Load()
        {
            string text;
            try
            {
                // Lesen darf ein anderes Fenster nicht am Ersetzen der Datei hindern
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                text = reader.ReadToEnd();
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return [];
            }

            try
            {
                using var document = JsonDocument.Parse(text);
                if (document.RootElement.ValueKind != JsonValueKind.Object
                    || !document.RootElement.TryGetProperty("projects", out var projects)
                    || projects.ValueKind != JsonValueKind.Array)
                    return [];

                return Normalize(projects.EnumerateArray().Select(ReadPath).OfType<string>());
            }
            catch (JsonException)
            {
                return [];
            }
        }

        /// <summary>Setzt ein Projekt an die erste Stelle. Sicherungen werden nicht aufgenommen.</summary>
        /// <exception cref="IOException">Liste nicht lesbar oder nicht beschreibbar.</exception>
        /// <exception cref="UnauthorizedAccessException">Kein Zugriffsrecht.</exception>
        public void Add(string projectPath)
        {
            string fullPath = Path.GetFullPath(projectPath);
            if (IsValid(fullPath))
                Update(projects => projects.Prepend(fullPath));
        }

        /// <inheritdoc cref="Add"/>
        public void Remove(string projectPath) => Update(projects => projects.Where(p => !IsSamePath(p, projectPath)));

        /// <inheritdoc cref="Add"/>
        public void Clear() => Update(_ => []);

        /// <summary>Ändert den aktuellen Stand der Datei; andere Fenster warten so lange und verlieren keine Einträge.</summary>
        private void Update(Func<IReadOnlyList<string>, IEnumerable<string>> change)
        {
            if (Path.GetDirectoryName(path) is { Length: > 0 } directory)
                Directory.CreateDirectory(directory);

            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    using var otherWindows = new FileStream(
                        path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
                    var projects = Normalize(change(Load()));
                    ProjectSerializer.Save(path, JsonSerializer.Serialize(new { projects }, Options));
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < cAttempts)
                {
                    Thread.Sleep(cAttemptDelayMilliseconds);
                }
            }
        }

        private static List<string> Normalize(IEnumerable<string> projects) =>
            projects.Where(IsValid).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxCount).ToList();

        private static string? ReadPath(JsonElement element)
        {
            try
            {
                return element.ValueKind == JsonValueKind.String ? element.GetString() : null;
            }
            catch (InvalidOperationException)
            {
                // Kein gültiger Text, z. B. ein halbes Unicode-Zeichen
                return null;
            }
        }

        // Path.GetFullPath kann bei Kurznamen (~) auf das Laufwerk zugreifen und gehört deshalb nicht hierher
        private static bool IsValid(string project) =>
            Path.IsPathFullyQualified(project)
            && project.IndexOfAny(Path.GetInvalidPathChars()) < 0
            && Path.GetFileName(project) is { Length: > 0 } name
            && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
            && !BackupFiles.IsBackup(project);

        private static bool IsSamePath(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
