using System.IO;

namespace SmaHo_C_IDE.Services
{
    /// <summary>Sicherung eines abgestürzten Fensters mit Änderungen, die nicht in der Projektdatei stehen.</summary>
    public sealed class CrashedSession
    {
        internal SessionMarker Marker { get; }

        internal CrashedSession(SessionMarker marker, string backupPath)
        {
            Marker = marker;
            BackupPath = backupPath;
            Time = File.GetLastWriteTime(backupPath);
            IsProjectNewer = marker.Info.ProjectPath is { } project && File.Exists(project) && File.GetLastWriteTime(project) > Time;
        }

        public string BackupPath { get; }

        /// <summary>Zeitpunkt der Sicherung.</summary>
        public DateTime Time { get; }

        public string ProjectName => Marker.Info.ProjectName;

        /// <summary>Vorschlag zum Speichern; null, wenn das Projekt nie gespeichert wurde.</summary>
        public string? TargetPath => Marker.Info.ProjectPath ?? Marker.Info.TargetPath;

        /// <summary>Die Sicherung liegt im Benutzerprofil und wird beim Ablehnen gelöscht.</summary>
        public bool IsInUserFolder => Marker.Info.ProjectPath == null;

        /// <summary>Die Projektdatei wurde nach der Sicherung noch gespeichert, z. B. in einem anderen Fenster.</summary>
        public bool IsProjectNewer { get; }
    }

    /// <summary>
    /// Sicherungen eines Fensters und die Merkdatei dazu. Arbeitet nur mit Dateien und ohne Oberfläche; Aufrufe dürfen aus
    /// beliebigen Threads kommen, aber nur nacheinander. Nur <see cref="App"/> verwendet <see cref="UserFolder"/>;
    /// Tests geben einen eigenen Ordner an.
    /// </summary>
    public sealed class BackupSession(string folder) : IDisposable
    {
        // Nicht im servergespeicherten Teil des Profils: Merkdateien gelten nur auf diesem Rechner
        public static string UserFolder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SmaHo-C IDE");

        private string SessionFolder => Path.Combine(folder, "Sessions");
        private string BackupFolder => Path.Combine(folder, "Backups");

        private SessionInfo _info = new();
        private SessionMarker? _marker;
        private string? _ownState;

        /// <summary>Hier geöffnete Absturzsicherung, bis eine eigene sie ablöst oder das Projekt gespeichert oder verworfen ist.</summary>
        private CrashedSession? _recovered;

        private BackupFiles Files => _info.ProjectPath is { } path
            ? BackupFiles.ForProject(path)
            : new BackupFiles(Path.Combine(GetFolder(_info.Folder!.Value), _info.ProjectName));

        /// <summary>Liegt der Pfad bei den Sicherungen im Benutzerprofil?</summary>
        public bool IsInUserFolder(string path) => IsInside(path, BackupFolder);

        /// <summary>
        /// Das Fenster zeigt jetzt ein anderes Projekt; das bisherige ist gespeichert oder bewusst verworfen. Dessen Sicherungen
        /// im Benutzerprofil werden gelöscht, die neben einer Projektdatei bleiben.
        /// </summary>
        /// <param name="projectPath">null = noch nicht gespeichert, die Sicherungen kommen ins Benutzerprofil.</param>
        /// <param name="targetPath">Vorschlag zum Speichern bei einer geöffneten Sicherung.</param>
        /// <param name="openedFrom">Geöffnete Datei. Gehört sie zum bisherigen Projekt, bleiben dessen Sicherungen erhalten.</param>
        public void Open(string projectName, string? projectPath, string? targetPath = null, string? openedFrom = null)
        {
            var folders = OwnFolders(_info).Concat(OwnFolders(_recovered?.Marker.Info)).ToList();
            bool isContinued = openedFrom != null && folders.Any(f => IsInside(openedFrom, GetFolder(f)));

            _ownState = null;
            _info = new SessionInfo
            {
                ProjectName = projectName,
                ProjectPath = projectPath,
                TargetPath = targetPath,
                Folder = projectPath == null ? Guid.NewGuid() : null,
                OlderFolders = isContinued ? folders : []
            };

            // Scheitert die Merkdatei, meldet das die nächste Sicherung
            TryUpdateMarker();
            if (!isContinued)
                DeleteFolders(folders);

            _recovered?.Marker.Delete();
            _recovered = null;
        }

        /// <summary>
        /// Sichert den Stand, wenn er von der neuesten Sicherung abweicht. Ein neues Projekt ohne Änderungen wird nicht gesichert.
        /// </summary>
        /// <param name="isUnsaved">Der Stand weicht von der Projektdatei ab.</param>
        /// <exception cref="IOException">Nicht möglich, z. B. Datei gesperrt.</exception>
        /// <exception cref="UnauthorizedAccessException">Kein Schreibrecht.</exception>
        public void BackUp(string text, bool isUnsaved)
        {
            bool isInUserFolder = _info.ProjectPath == null;
            if (isInUserFolder)
            {
                if (!isUnsaved && Files.Existing.Count == 0)
                    return;
                Directory.CreateDirectory(GetFolder(_info.Folder!.Value));
            }

            _ownState = Files.Add(text, _ownState);
            _info = _info with
            {
                UnsavedState = isUnsaved || isInUserFolder ? _ownState : null,
                OlderFolders = _info.OlderFolders.Union(OwnFolders(_recovered?.Marker.Info)).ToList()
            };

            try
            {
                UpdateMarker();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new IOException($"Die Sicherung ist geschrieben, wird nach einem Absturz aber nicht angeboten ({ex.Message})", ex);
            }

            // Erst jetzt wird statt der alten Sicherung die eigene angeboten
            _recovered?.Marker.Delete();
            _recovered = null;
        }

        /// <summary>Das Projekt wurde gespeichert, eventuell unter einem neuen Namen.</summary>
        public void Saved(string projectName, string projectPath)
        {
            if (_info.ProjectPath == null || !IsSamePath(_info.ProjectPath, projectPath))
            {
                Open(projectName, projectPath);
                return;
            }

            _info = _info with { UnsavedState = null };
            TryUpdateMarker();
        }

        /// <summary>Das Fenster wird ordentlich beendet; Ungespeichertes ist bewusst verworfen.</summary>
        public void Close()
        {
            DeleteFolders(OwnFolders(_info).Concat(OwnFolders(_recovered?.Marker.Info)));
            _marker?.Delete();
            _marker = null;
            _recovered?.Marker.Delete();
            _recovered = null;
        }

        /// <summary>
        /// Sicherungen abgestürzter Fenster, die neueste zuerst. Projekte, die ein anderes Fenster noch geöffnet hat, fehlen darin.
        /// Jeder Eintrag ist bis zu <see cref="Recover"/>, <see cref="Decline"/> oder <see cref="Release"/> für andere Fenster gesperrt.
        /// </summary>
        public IReadOnlyList<CrashedSession> FindCrashed()
        {
            if (!Directory.Exists(SessionFolder))
                return [];

            var claimed = new List<SessionMarker>();
            var running = new List<SessionInfo>();
            foreach (string path in Directory.GetFiles(SessionFolder, SessionMarker.SearchPattern))
            {
                if (SessionMarker.TryClaim(path) is { } marker)
                    claimed.Add(marker);
                else if (SessionMarker.Peek(path) is { } info)
                    running.Add(info);
            }

            var crashed = new List<CrashedSession>();
            foreach (var marker in claimed)
            {
                try
                {
                    string? project = marker.Info.ProjectPath;

                    // Ist das Laufwerk gerade nicht erreichbar oder das Projekt noch offen, beim nächsten Start erneut prüfen
                    if (project != null
                        && (running.Any(r => r.ProjectPath != null && IsSamePath(r.ProjectPath, project))
                            || !Directory.Exists(Path.GetDirectoryName(project))))
                    {
                        marker.Dispose();
                    }
                    else if (FindBackup(marker.Info) is { } backup)
                    {
                        crashed.Add(new CrashedSession(marker, backup));
                    }
                    else
                    {
                        DeleteFolders(OwnFolders(marker.Info));
                        marker.Delete();
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    marker.Dispose();
                }
            }

            return crashed.OrderByDescending(c => c.Time).ToList();
        }

        /// <summary>Die Sicherung ist in diesem Fenster geöffnet und gilt als ungespeichertes Projekt.</summary>
        public void Recover(CrashedSession crashed)
        {
            Open(crashed.ProjectName, projectPath: null, crashed.TargetPath);
            _recovered = crashed;
        }

        /// <summary>Nicht mehr anbieten. Sicherungen im Benutzerprofil werden gelöscht, die neben einem Projekt bleiben.</summary>
        public void Decline(CrashedSession crashed)
        {
            DeleteFolders(OwnFolders(crashed.Marker.Info));
            crashed.Marker.Delete();
        }

        /// <summary>Beim nächsten Start erneut anbieten.</summary>
        public void Release(CrashedSession crashed) => crashed.Marker.Dispose();

        /// <summary>Gibt nur die Merkdateien frei; wie nach einem Absturz bleiben sie samt Sicherungen liegen.</summary>
        public void Dispose()
        {
            _marker?.Dispose();
            _recovered?.Marker.Dispose();
        }

        /// <summary>Die Sicherung, die nach einem Absturz anzubieten ist; null, wenn nichts verloren ging.</summary>
        private string? FindBackup(SessionInfo info)
        {
            if (info.ProjectPath is { } project)
            {
                if (info.UnsavedState == null || (File.Exists(project) && BackupFiles.ReadState(project) == info.UnsavedState))
                    return null;

                // Ein anderes Fenster kann nach dem Absturz weitere Stände desselben Projekts gesichert haben
                var existing = BackupFiles.ForProject(project).Existing;
                return existing.FirstOrDefault(p => BackupFiles.ReadState(p) == info.UnsavedState) ?? existing.FirstOrDefault();
            }

            return OwnFolders(info)
                .Select(GetFolder)
                .Where(Directory.Exists)
                .SelectMany(f => Directory.GetFiles(f).Where(BackupFiles.IsBackup))
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .ThenBy(p => p, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }

        private void UpdateMarker()
        {
            if (_marker == null)
                _marker = SessionMarker.Create(SessionFolder, _info);
            else
                _marker.Update(_info);
        }

        private void TryUpdateMarker()
        {
            try
            {
                UpdateMarker();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Nur die Absturzerkennung fehlt, bis es wieder gelingt
            }
        }

        private static IEnumerable<Guid> OwnFolders(SessionInfo? info) =>
            info == null ? [] : info.Folder is { } own ? info.OlderFolders.Prepend(own) : info.OlderFolders;

        private string GetFolder(Guid name) => Path.Combine(BackupFolder, name.ToString("N"));

        /// <summary>Löscht nur Sicherungen; ein Ordner mit fremden Dateien bleibt bestehen.</summary>
        private void DeleteFolders(IEnumerable<Guid> names)
        {
            foreach (string path in names.Select(GetFolder).Where(Directory.Exists))
            {
                try
                {
                    foreach (string file in Directory.GetFiles(path).Where(BackupFiles.IsBackupOrRemainder))
                        File.Delete(file);
                    Directory.Delete(path);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Übrig Gebliebenes wird ohne Merkdatei nicht mehr angeboten
                }
            }
        }

        private static bool IsSamePath(string a, string b) =>
            string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

        private static bool IsInside(string path, string directory) =>
            Path.GetFullPath(path).StartsWith(Path.GetFullPath(directory) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
