using SmaHo_C_IDE.Services;
using System.IO;
using System.Windows.Threading;

namespace SmaHo_C_IDE.Application
{
    /// <summary>
    /// Automatische Sicherung des offenen Projekts. Im Oberflächen-Thread wird nur der letzte Stand aus dem Verlauf
    /// übernommen; alle Dateizugriffe laufen nacheinander im Hintergrund. Laufende Aktionen bleiben unberührt.
    /// </summary>
    public sealed class AutoBackup
    {
        private readonly SchematicEditor _editor;
        private readonly BackupSession _session;
        private readonly bool _runInBackground;
        private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

        private Task _pending = Task.CompletedTask;
        private Task _lastBackup = Task.CompletedTask;
        private BackupSettings? _settings;

        /// <summary>Zeitgeber; Tests rufen stattdessen <see cref="BackUpNow"/> auf.</summary>
        internal DispatcherTimer Timer { get; } = new(DispatcherPriority.Background);

        /// <param name="runInBackground">false = alles sofort ausführen, nur für Tests.</param>
        public AutoBackup(SchematicEditor editor, BackupSession session, bool runInBackground = true)
        {
            _editor = editor;
            _session = session;
            _runInBackground = runInBackground;
            Timer.Tick += (_, _) => BackUpNow();
            ApplySettings(editor.AppSettings.Backup);
            ProjectOpened(openedFrom: null);
        }

        public void ApplySettings(BackupSettings settings)
        {
            if (settings == _settings)
                return;

            _settings = settings;
            Timer.Stop();
            Timer.Interval = TimeSpan.FromMinutes(settings.IntervalMinutes);
            Timer.IsEnabled = settings.IsEnabled;
        }

        /// <summary>Sichert den letzten abgeschlossenen Stand. Fehler erscheinen nur in der Statusleiste.</summary>
        internal void BackUpNow()
        {
            // Ein langsames Laufwerk soll keine Warteschlange aufbauen
            if (!_lastBackup.IsCompleted)
                return;

            var state = _editor.CaptureForBackup();
            _lastBackup = Run(() =>
            {
                try
                {
                    string text = state.ToText();
                    _session.BackUp(text, isUnsaved: text != state.SavedText);
                }
                catch (Exception ex)
                {
                    // Auch Unerwartetes melden, sonst bliebe unbemerkt, dass keine Sicherungen mehr entstehen
                    ShowWarning($"Automatische Sicherung nicht möglich, nächster Versuch in {_settings!.IntervalMinutes} min: {ex.Message}");
                }
            });
        }

        /// <summary>Der Editor zeigt ein anderes Projekt, das bisherige ist gespeichert oder verworfen.</summary>
        public void ProjectOpened(string? openedFrom)
        {
            var (name, path, target) = (_editor.ProjectName, _editor.ProjectPath, _editor.TargetPath);
            Run(() => _session.Open(name, path, target, openedFrom));
            RestartTimer();
        }

        public void ProjectSaved()
        {
            var (name, path) = (_editor.ProjectName, _editor.ProjectPath!);
            Run(() => _session.Saved(name, path));
        }

        /// <summary>Beendet die Sicherung ordentlich und wartet auf laufende Dateizugriffe.</summary>
        public void Close()
        {
            Timer.Stop();
            Run(_session.Close).Wait();
        }

        public bool IsInUserFolder(string path) => _session.IsInUserFolder(path);

        public async Task<IReadOnlyList<CrashedSession>> FindCrashedAsync()
        {
            IReadOnlyList<CrashedSession> crashed = [];
            await Run(() =>
            {
                try
                {
                    crashed = _session.FindCrashed();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    ShowWarning($"Die Suche nach Sicherungen eines früheren Absturzes ist fehlgeschlagen: {ex.Message}");
                }
            });
            return crashed;
        }

        public void Recovered(CrashedSession crashed)
        {
            Run(() => _session.Recover(crashed));
            RestartTimer();
        }

        public void Decline(CrashedSession crashed) => Run(() => _session.Decline(crashed));

        public void Release(CrashedSession crashed) => Run(() => _session.Release(crashed));

        /// <summary>Volle Wartezeit für das neue Projekt.</summary>
        private void RestartTimer()
        {
            if (!Timer.IsEnabled)
                return;

            Timer.Stop();
            Timer.Start();
        }

        private Task Run(Action work)
        {
            if (!_runInBackground)
            {
                work();
                return Task.CompletedTask;
            }

            // Auch nach einem Fehler geht es mit dem nächsten Auftrag weiter
            return _pending = _pending.ContinueWith(_ => work(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }

        private void ShowWarning(string message)
        {
            if (_dispatcher.CheckAccess())
                _editor.ShowWarning(message);
            else
                _dispatcher.BeginInvoke(() => _editor.ShowWarning(message));
        }
    }
}
