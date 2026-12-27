using System.IO;
using System.Text;
using System.Text.Json;

namespace SmaHo_C_IDE.Services
{
    /// <summary>Inhalt einer Merkdatei: wo die Sicherungen eines Fensters liegen, aber keine Projektdaten.</summary>
    public sealed record SessionInfo
    {
        public string ProjectName { get; init; } = string.Empty;

        /// <summary>null, solange das Projekt nicht gespeichert ist.</summary>
        public string? ProjectPath { get; init; }

        /// <summary>Vorschlag zum Speichern bei einer geöffneten Sicherung.</summary>
        public string? TargetPath { get; init; }

        /// <summary>Ordner der Sicherungen im Benutzerprofil, nur ohne <see cref="ProjectPath"/>.</summary>
        public Guid? Folder { get; init; }

        /// <summary>Ordner früherer Fenster, deren Projekt hier fortgesetzt wird.</summary>
        public IReadOnlyList<Guid> OlderFolders { get; init; } = [];

        /// <summary>Zuletzt gesicherter Stand (<see cref="BackupFiles.GetState"/>); null, wenn alles in der Projektdatei steht.</summary>
        public string? UnsavedState { get; init; }
    }

    /// <summary>
    /// Merkdatei eines laufenden Fensters. Sie bleibt geöffnet, solange das Fenster lebt; nach einem Absturz gibt Windows
    /// sie frei, sie bleibt aber liegen. Eine Prozessnummer wäre unsicher, weil Windows sie neu vergibt.
    /// </summary>
    internal sealed class SessionMarker : IDisposable
    {
        public const string SearchPattern = "*.json";

        private readonly string _path;
        private readonly FileStream _stream;

        public SessionInfo Info { get; private set; }

        private SessionMarker(string path, FileStream stream, SessionInfo info)
        {
            _path = path;
            _stream = stream;
            Info = info;
        }

        public static SessionMarker Create(string folder, SessionInfo info)
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, $"{Guid.NewGuid():N}.json");
            var marker = new SessionMarker(path, Open(path, FileMode.CreateNew), info);
            try
            {
                marker.Update(info);
                return marker;
            }
            catch
            {
                marker.Dispose();
                BackupFiles.TryDelete(path);
                throw;
            }
        }

        /// <summary>Übernimmt die Merkdatei eines nicht mehr laufenden Fensters; null, wenn es noch läuft.</summary>
        public static SessionMarker? TryClaim(string path)
        {
            FileStream stream;
            try
            {
                stream = Open(path, FileMode.Open);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }

            // Unlesbares ergibt leere Angaben und wird damit wie ein Fenster ohne Sicherungen behandelt
            return new SessionMarker(path, stream, Read(stream) ?? new SessionInfo());
        }

        /// <summary>Angaben eines noch laufenden Fensters.</summary>
        public static SessionInfo? Peek(string path)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                return Read(stream);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        // Lesen bleibt für andere Fenster möglich, Übernehmen nicht
        private static FileStream Open(string path, FileMode mode) => new(path, mode, FileAccess.ReadWrite, FileShare.Read, bufferSize: 0);

        private static SessionInfo? Read(FileStream stream)
        {
            try
            {
                var info = JsonSerializer.Deserialize<SessionInfo>(stream);
                return info is { ProjectName: not null, OlderFolders: not null } ? info : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        public void Update(SessionInfo info)
        {
            // In einem Zug schreiben und Reste mit Leerzeichen überdecken, damit der Inhalt nie halb dasteht
            byte[] content = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(info));
            byte[] padded = new byte[Math.Max(content.Length, _stream.Length)];
            Array.Fill(padded, (byte)' ');
            content.CopyTo(padded, 0);

            _stream.Position = 0;
            _stream.Write(padded);
            _stream.Flush(flushToDisk: true);
            Info = info;
        }

        /// <summary>Das Fenster ist ordentlich beendet oder seine Sicherung erledigt.</summary>
        public void Delete()
        {
            try
            {
                // Falls das Löschen scheitert, bietet die Datei wenigstens nichts mehr an
                Update(new SessionInfo());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Löschen trotzdem versuchen
            }

            Dispose();
            BackupFiles.TryDelete(_path);
        }

        /// <summary>Gibt die Merkdatei frei, ohne sie zu löschen; danach gilt das Fenster als abgestürzt.</summary>
        public void Dispose() => _stream.Dispose();
    }
}
