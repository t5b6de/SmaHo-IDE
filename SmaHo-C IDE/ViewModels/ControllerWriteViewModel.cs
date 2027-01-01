using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Protocol;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels.Settings;
using System.IO;

namespace SmaHo_C_IDE.ViewModels
{
    /// <summary>Was in die Steuerung soll. Steht von Anfang an fest, Bearbeiten währenddessen ändert nichts mehr daran.</summary>
    /// <param name="Name">Bezeichnung in der Rückfrage.</param>
    /// <param name="Hint">Zusatz in der Rückfrage, z. B. zu Warnungen; leer = keiner.</param>
    public sealed record ControllerWriteRequest(byte[] Image, string Name, string Hint = "");

    /// <summary>
    /// Überträgt ein Abbild in das EEPROM der Steuerung: lesen, sichern, nachfragen, schreiben, neu starten, nachprüfen. Der
    /// Schaltplan bleibt dabei bearbeitbar, daher stehen Rückfrage, Fortschritt und Ergebnis in der Leiste. Die Reihenfolge
    /// beim Schreiben bestimmt <see cref="EepromUpdate"/>.
    /// </summary>
    public sealed class ControllerWriteViewModel : SettingsViewModelBase
    {
        /// <summary>So oft wird nach einem Neustart der Steuerung mitten im Schreiben der Programmiermodus wieder eingeschaltet.</summary>
        private const int MaxReentries = 3;

        /// <summary>
        /// Im Programmiermodus nennt die Steuerung ihre Version nicht. Für einen neuen Versuch nach einem Fehler gilt daher die
        /// zuletzt unter dieser Adresse gelesene. Ohne sie steht durch das Paketformat nur die Mindestversion fest.
        /// </summary>
        private readonly Dictionary<ControllerSettings, Version> _knownFirmware = [];

        /// <summary>
        /// Steuerungen, die das Format zuletzt abgelehnt haben. Am Inhalt ist das nicht zu erkennen; damit ein neuer Versuch nicht
        /// "unverändert" meldet, wird die Formatseite dann noch einmal geschrieben und so erneut geprüft.
        /// </summary>
        private readonly HashSet<ControllerSettings> _rejectedFormat = [];

        private CancellationTokenSource? _cancellation;
        private TaskCompletionSource? _confirmation;
        private bool _isVisible;
        private bool _isRunning;
        private bool _isWriting;
        private bool _isError;
        private bool _canRetry;
        private string _text = string.Empty;
        private int _progress;
        private int _progressMaximum = 1;
        private int _progressPhase;

        /// <summary>Wie weit die Übertragung gekommen ist; davon hängt ab, was ein Fehler für die Steuerung bedeutet.</summary>
        private enum Stage
        {
            /// <summary>Noch nichts geschrieben.</summary>
            Preparing,

            /// <summary>Noch nichts geschrieben, aber vielleicht schon im Programmiermodus.</summary>
            Entering,

            /// <summary>Die Logik ist noch die alte.</summary>
            WritingNames,

            WritingLogic,

            /// <summary>Die Logik ist vollständig, aber noch nicht sicher als gültig gekennzeichnet.</summary>
            WritingFormat,

            /// <summary>Alles geschrieben, aber noch nicht sicher in Betrieb.</summary>
            Committing,

            Verifying
        }

        /// <summary>Wartezeiten der Verbindung. In Tests kürzer.</summary>
        internal ConnectionOptions ConnectionOptions { get; set; } = new();

        /// <summary>Ablage der Sicherungen; null = nicht möglich, dann wird auch nichts geschrieben.</summary>
        internal ControllerBackupFolder? Backups { get; set; }

        /// <summary>Zuletzt begonnene Übertragung, für einen neuen Versuch.</summary>
        internal ControllerWriteRequest? LastRequest { get; private set; }

        public bool IsVisible
        {
            get => _isVisible;
            private set => SetField(ref _isVisible, value);
        }

        /// <summary>Vom Verbinden bis zum Ergebnis, auch während der Rückfrage.</summary>
        public bool IsRunning
        {
            get => _isRunning;
            private set
            {
                if (!SetField(ref _isRunning, value))
                    return;

                OnPropertyChanged(nameof(CanClose));
                OnPropertyChanged(nameof(CanCancel));
                OnPropertyChanged(nameof(HasProgress));
            }
        }

        public bool CanClose => !IsRunning;

        /// <summary>Die Steuerung ist gerade zwischen altem und neuem Stand. Abbrechen und Beenden sind solange nicht möglich.</summary>
        public bool IsWriting
        {
            get => _isWriting;
            private set
            {
                if (SetField(ref _isWriting, value))
                    OnPropertyChanged(nameof(CanCancel));
            }
        }

        public bool CanCancel => IsRunning && !IsWriting;

        /// <summary>Wartet auf <see cref="Confirm"/> oder <see cref="Cancel"/>.</summary>
        public bool IsAsking => _confirmation != null;

        public bool HasProgress => IsRunning && !IsAsking;

        public bool IsError
        {
            get => _isError;
            private set => SetField(ref _isError, value);
        }

        public bool CanRetry
        {
            get => _canRetry;
            private set => SetField(ref _canRetry, value);
        }

        public string Text
        {
            get => _text;
            private set => SetField(ref _text, value);
        }

        public int Progress
        {
            get => _progress;
            private set => SetField(ref _progress, value);
        }

        public int ProgressMaximum
        {
            get => _progressMaximum;
            private set => SetField(ref _progressMaximum, value);
        }

        /// <summary>Führt die ganze Übertragung aus. Wirft keine Fehler der Verbindung, sondern zeigt sie.</summary>
        public async Task WriteAsync(ControllerSettings controller, ControllerWriteRequest request)
        {
            if (IsRunning)
                return;

            using var cancellation = new CancellationTokenSource();
            _cancellation = cancellation;
            LastRequest = request;
            IsError = false;
            CanRetry = false;
            StartProgress(1);
            Text = $"Verbindung zur Steuerung wird aufgebaut ({controller.Address}, Port {controller.Port})…";
            IsRunning = true;
            IsVisible = true;
            var run = new Run { IsForOldFirmware = EepromFormat.Read(request.Image).Kind != EepromFormatKind.Valid };
            try
            {
                await WriteAsync(controller, request, run, cancellation.Token);
            }
            catch (OperationCanceledException)
            {
                Text = run.Stage == Stage.Verifying && !run.IsFormatRejected
                    ? $"Die Übertragung ist abgeschlossen, die neue Logik läuft. Die Nachprüfung wurde abgebrochen.{run.BackupText}"
                    : $"Die Übertragung wurde abgebrochen. {DescribeState(run)}";
            }
            catch (ControllerException ex)
            {
                IsError = true;
                CanRetry = ex.Error != ControllerError.FirmwareTooOld;
                Text = $"{ex.Message}\n{DescribeState(run)}";
            }
            finally
            {
                _cancellation = null;
                IsWriting = false;
                IsRunning = false;
            }
        }

        /// <summary>Stand einer Übertragung, soweit ihn Meldungen brauchen.</summary>
        private sealed class Run
        {
            public Stage Stage { get; set; }

            /// <summary>Schon beim Verbinden im Programmiermodus, meist nach einer gescheiterten Übertragung.</summary>
            public bool WasInConfigMode { get; set; }

            public string? BackupPath { get; set; }

            /// <summary>
            /// Das gewünschte Abbild hat absichtlich keine gültige Formatseite, weil es zu einer alten Firmware gehört.
            /// </summary>
            public bool IsForOldFirmware { get; init; }

            /// <summary>Die Firmware hat das Format nach dem Commit abgelehnt, die Logik läuft leer.</summary>
            public bool IsFormatRejected { get; set; }

            public string BackupText => BackupPath == null ? string.Empty : $"\nSicherung des vorherigen Inhalts: {BackupPath}";
        }

        private async Task WriteAsync(ControllerSettings controller, ControllerWriteRequest request, Run run, CancellationToken cancellationToken)
        {
            await using var connection = await ControllerConnection.ConnectAsync(
                controller.Address, controller.Port, ConnectionOptions, cancellationToken);
            Text = "Die Steuerung wird abgefragt…";
            await connection.PingAsync(cancellationToken);
            var info = await connection.TryReadInfoAsync(cancellationToken);
            run.WasInConfigMode = info == null;
            if (info != null)
                _knownFirmware[controller] = info.Firmware;

            var firmware = _knownFirmware.GetValueOrDefault(controller);
            if (firmware != null && firmware < ControllerInfo.MinFirmware)
            {
                IsError = true;
                Text = $"Die Steuerung hat Firmware {firmware}. {ControllerInfo.FirmwareHint} Es wurde nichts geschrieben.";
                return;
            }

            byte[] current = new byte[EepromLayout.Size];
            Text = "Der bisherige Inhalt der Steuerung wird gelesen…";
            await ReadPagesAsync(connection, Enumerable.Range(0, ControllerConnection.PageCount).ToArray(), current, cancellationToken);

            // Auch für einen neuen Versuch merken: Nach einem Abbruch steht die alte Formatseite nicht mehr in der Steuerung
            request = request with { Image = EepromFormat.KeepReserved(current, request.Image) };
            LastRequest = request;

            var update = EepromUpdate.Create(current, request.Image);
            if (_rejectedFormat.Contains(controller) && !update.Writes.Any(w => w.Kind == EepromWriteKind.Format))
            {
                byte[] withoutFormat = [.. current];
                withoutFormat.AsSpan(EepromLayout.FormatPageStart).Fill(EepromLayout.Unused);
                update = EepromUpdate.Create(withoutFormat, request.Image);
            }

            if (update.ChangedPages.Count == 0 && !run.WasInConfigMode)
            {
                Text = $"Die Steuerung enthält {request.Name} bereits unverändert. Es wurde nichts geschrieben.";
                return;
            }

            if (update.Writes.Count > 0 && !TrySaveBackup(current, run))
                return;

            await AskAsync(GetQuestion(controller, request, run, firmware, current, update), cancellationToken);

            // Ab hier gibt es kein Zurück: Ein Abbruch ließe die Steuerung mit halber Logik stehen
            IsWriting = true;
            Text = "Die Daten werden in die Steuerung geschrieben. Bitte weder die Steuerung noch das Netzwerk trennen…";
            var progress = StartProgress(Math.Max(1, update.Writes.Count));
            await Task.Run(() => ApplyAsync(connection, update, run, progress), CancellationToken.None);
            run.Stage = Stage.Committing;
            Text = "Alles geschrieben. Die Steuerung startet die neue Logik…";
            (info, run.IsFormatRejected) = await connection.CommitAsync(CancellationToken.None);
            _knownFirmware[controller] = info.Firmware;
            if (run.IsFormatRejected)
                _rejectedFormat.Add(controller);
            else
                _rejectedFormat.Remove(controller);
            run.Stage = Stage.Verifying;
            IsWriting = false;

            await VerifyAsync(connection, request, update, info, run, cancellationToken);
        }

        /// <summary>Läuft im Hintergrund, damit eine beschäftigte Oberfläche die Übertragung nicht bei jeder Seite aufhält.</summary>
        private async Task ReadPagesAsync(
            ControllerConnection connection, IReadOnlyList<int> pages, byte[] image, CancellationToken cancellationToken)
        {
            var progress = StartProgress(pages.Count);
            await Task.Run(
                async () =>
                {
                    for (int i = 0; i < pages.Count; i++)
                    {
                        (await connection.ReadPageAsync(pages[i], cancellationToken)).CopyTo(image, pages[i] * EepromLayout.PageSize);
                        progress.Report(i + 1);
                    }
                },
                cancellationToken);
        }

        private bool TrySaveBackup(byte[] current, Run run)
        {
            string reason;
            try
            {
                if (Backups != null)
                {
                    run.BackupPath = Backups.Save(current, DateTime.Now, run.WasInConfigMode);
                    return true;
                }

                reason = "Es ist kein Ordner dafür festgelegt.";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                reason = $"{ex.Message} (Ordner: {Backups!.Folder})";
            }

            IsError = true;
            CanRetry = true;
            Text = $"Der bisherige Inhalt der Steuerung konnte nicht gesichert werden. {reason}\n{DescribeState(run)}";
            return false;
        }

        private static string GetQuestion(
            ControllerSettings controller, ControllerWriteRequest request, Run run, Version? firmware, byte[] current, EepromUpdate update)
        {
            var lines = new List<string>
            {
                $"{request.Name} an die Steuerung {controller.Address}, Port {controller.Port} übertragen? " + (firmware == null
                    ? $"(Firmware {ControllerInfo.MinFirmware} oder neuer)" // mehr sagt das Paketformat nicht, aber das genügt für das Abbild
                    : $"(Firmware {firmware}{(run.WasInConfigMode ? ", zuletzt gelesen" : string.Empty)})"),
                update.ChangedPages.Count switch
                {
                    0 => "Alle Daten stehen schon in der Steuerung, nur der Programmiermodus muss noch beendet werden.",
                    1 => "1 Seite wird geändert.",
                    int count => $"{count} Seiten werden geändert."
                } + " Die laufende Logik wird ersetzt und neu gestartet: Flipflops, laufende Zeiten und Modus-Schalter beginnen von vorn, " +
                    "Ausgänge können dabei schalten."
            };
            var format = EepromFormat.Read(current);
            if (format.Kind == EepromFormatKind.UnknownVersion)
            {
                lines.Insert(0, $"Achtung: Der bisherige Inhalt der Steuerung hat das unbekannte Format {format.Version}. Wahrscheinlich erwartet ihre Firmware " +
                    $"dieses Format und nicht {EepromFormat.Current}. Dann läuft die Logik nach der Übertragung leer, und alle Ausgänge sind aus. Besser die " +
                    "passende Version dieser IDE verwenden.");
            }
            else if (format.CanUpgrade && format.Kind != EepromFormatKind.Empty && !run.IsForOldFirmware)
            {
                lines.Add($"Der bisherige Inhalt der Steuerung hat noch kein gültiges Format {EepromFormat.Current}. Er wird umgestellt.");
            }

            if (run.WasInConfigMode)
                lines.Add("Die Steuerung ist noch im Programmiermodus, wahrscheinlich nach einer gescheiterten Übertragung.");
            if (HasOtherDataInFreeArea(current, request.Image))
                lines.Add("Die Datei enthält auch Daten außerhalb der Bereiche für Logik und Namen. Diese werden nicht übertragen.");
            if (request.Hint.Length > 0)
                lines.Add(request.Hint);
            if (run.BackupPath != null)
                lines.Add($"Der bisherige Inhalt ist gesichert: {run.BackupPath}");
            return string.Join("\n", lines);
        }

        private static bool HasOtherDataInFreeArea(byte[] current, byte[] target) =>
            Enumerable.Range(0, ControllerConnection.PageCount).Except(EepromUpdate.ManagedPages).Any(p =>
                EepromUpdate.GetPageData(target, p).ContainsAnyExcept(EepromLayout.Unused)
                && !EepromUpdate.GetPageData(target, p).SequenceEqual(EepromUpdate.GetPageData(current, p)));

        private async Task AskAsync(string question, CancellationToken cancellationToken)
        {
            _confirmation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Text = question;
            NotifyAsking();
            try
            {
                await _confirmation.Task.WaitAsync(cancellationToken);
            }
            finally
            {
                _confirmation = null;
                NotifyAsking();
            }

            // Abbrechen kann noch nach der Zustimmung gedrückt worden sein
            cancellationToken.ThrowIfCancellationRequested();

            void NotifyAsking()
            {
                OnPropertyChanged(nameof(IsAsking));
                OnPropertyChanged(nameof(HasProgress));
            }
        }

        private static async Task ApplyAsync(ControllerConnection connection, EepromUpdate update, Run run, IProgress<int> progress)
        {
            if (!run.WasInConfigMode)
            {
                run.Stage = Stage.Entering;
                await connection.EnterConfigModeAsync(CancellationToken.None);
            }

            int reentries = 0;
            int written = 0;
            foreach (var write in update.Writes)
            {
                // Schon der Versuch kann die Seite verändern. In einem unbekannten Format folgen Namen erst nach dem Ungültigmachen
                run.Stage = write.Kind switch
                {
                    EepromWriteKind.Format => Stage.WritingFormat,
                    EepromWriteKind.Names when run.Stage != Stage.WritingLogic => Stage.WritingNames,
                    _ => Stage.WritingLogic
                };
                while (true)
                {
                    try
                    {
                        await connection.WritePageAsync(write.Page, write.Data, CancellationToken.None);
                        break;
                    }
                    catch (ControllerException ex) when (ex.Error == ControllerError.Rejected && reentries < MaxReentries)
                    {
                        // Neu gestartet, z. B. nach kurzem Stromausfall: Ihre Logik läuft jetzt leer, am besten hilft Weiterschreiben
                        reentries++;
                        await connection.EnterConfigModeAsync(CancellationToken.None);
                    }
                }

                progress.Report(++written);
            }
        }

        private async Task VerifyAsync(
            ControllerConnection connection, ControllerWriteRequest request, EepromUpdate update, ControllerInfo info, Run run,
            CancellationToken cancellationToken)
        {
            Text = $"{(run.IsFormatRejected ? "Die Logik der Steuerung läuft leer." : "Die neue Logik läuft.")} Der Inhalt der Steuerung wird zur Kontrolle noch einmal gelesen…";
            byte[] written = new byte[EepromLayout.Size];
            await ReadPagesAsync(connection, EepromUpdate.ManagedPages, written, cancellationToken);

            int differences = EepromUpdate.Create(written, request.Image).ChangedPages.Count;
            if (differences > 0)
            {
                IsError = true;
                CanRetry = true;
                Text = $"Die Nachprüfung ist gescheitert: {(differences == 1 ? "1 Seite weicht" : $"{differences} Seiten weichen")} vom gewünschten Inhalt ab. " +
                    (run.IsFormatRejected
                        ? "Die Logik der Steuerung läuft deshalb leer, und alle Ausgänge sind aus."
                        : "Die Steuerung läuft mit dieser fehlerhaften Logik.") +
                    $" Bitte noch einmal übertragen.{run.BackupText}";
                return;
            }

            if (run.IsForOldFirmware)
            {
                Text = $"{request.Name} unverändert geschrieben und geprüft. " + (run.IsFormatRejected
                    ? "Die Logik der Steuerung läuft wie angekündigt leer, und alle Ausgänge sind aus, bis die alte Firmware aufgespielt ist."
                    : "Achtung: Die Firmware der Steuerung hat das Format nicht beanstandet und führt den Inhalt vielleicht als falsche Logik aus.") +
                    run.BackupText;
                IsError = !run.IsFormatRejected;
                return;
            }

            if (run.IsFormatRejected)
            {
                IsError = true;
                CanRetry = true;
                Text = $"Alle Daten sind richtig geschrieben, aber die Firmware {info.Firmware} der Steuerung erwartet ein anderes Format des EEPROM als " +
                    $"{EepromFormat.Current}. Ihre Logik läuft deshalb leer, und alle Ausgänge sind aus. Bitte Firmware und IDE auf zueinander passende " +
                    $"Versionen bringen und dann noch einmal übertragen.{run.BackupText}";
                return;
            }

            Text = $"{request.Name} übertragen und geprüft ({(update.ChangedPages.Count == 1 ? "1 Seite" : $"{update.ChangedPages.Count} Seiten")} geändert, " +
                $"Firmware {info.Firmware}). Die neue Logik läuft.{run.BackupText}";
        }

        /// <summary>Was ein Abbruch oder Fehler an dieser Stelle für die Steuerung bedeutet und was zu tun ist.</summary>
        private static string DescribeState(Run run) => run.Stage switch
        {
            Stage.Preparing when run.WasInConfigMode =>
                "Diesmal wurde nichts geschrieben. Die Steuerung ist aber noch im Programmiermodus, und ihre Logik kann von einer früheren " +
                "Übertragung unvollständig sein. Bitte noch einmal übertragen.",
            Stage.Preparing => "Es wurde nichts geschrieben, die Steuerung arbeitet mit ihrer bisherigen Logik weiter.",
            Stage.Entering =>
                "Es wurde nichts geschrieben, die bisherige Logik läuft weiter. Vielleicht ist die Steuerung aber schon im Programmiermodus und nimmt " +
                "keine Schaltbefehle an, z. B. von ioBroker. Eine neue Übertragung oder ein Neustart der Steuerung beendet ihn.",
            Stage.WritingNames when !run.WasInConfigMode =>
                "Die bisherige Logik läuft unverändert weiter, nur die Namen der Ein-/Ausgänge sind unvollständig übertragen. Die Steuerung ist " +
                $"noch im Programmiermodus und nimmt solange keine Schaltbefehle an, z. B. von ioBroker. Bitte noch einmal übertragen.{run.BackupText}",
            Stage.WritingNames or Stage.WritingLogic =>
                "Achtung: Die Logik in der Steuerung ist unvollständig. Eingänge und Zeiten können wirkungslos sein, Ausgänge bleiben eingeschaltet. " +
                "Bitte möglichst bald noch einmal übertragen; das geht auch im Programmiermodus, in dem sie jetzt noch ist. Nach einem Neustart " +
                $"der Steuerung läuft ihre Logik leer, und alle Ausgänge sind aus, bis eine Übertragung gelingt.{run.BackupText}",
            Stage.WritingFormat or Stage.Committing when run.IsForOldFirmware =>
                "Der Inhalt ist geschrieben, aber die Steuerung ist vielleicht noch im Programmiermodus. Nach einem Neustart läuft ihre Logik leer, " +
                $"bis die alte Firmware aufgespielt ist.{run.BackupText}",
            Stage.WritingFormat =>
                "Die neue Logik ist vollständig geschrieben, aber vielleicht noch nicht als gültig gekennzeichnet. Bitte noch einmal übertragen; das " +
                "geht auch im Programmiermodus, in dem die Steuerung jetzt noch ist. Nach einem Neustart läuft ihre Logik sonst womöglich leer, " +
                $"und alle Ausgänge sind aus.{run.BackupText}",
            Stage.Committing =>
                "Alle Daten sind vollständig geschrieben, aber es ist unklar, ob die Steuerung die neue Logik schon gestartet hat. Bitte noch einmal " +
                $"übertragen; auch ein Neustart der Steuerung startet die neue Logik.{run.BackupText}",
            Stage.Verifying when run.IsFormatRejected =>
                "Die Daten sind geschrieben, aber die Firmware der Steuerung lehnt ihr Format ab: Die Logik läuft leer, und alle Ausgänge sind aus. " +
                $"Die Nachprüfung ist nicht abgeschlossen.{run.BackupText}",
            _ => $"Die Übertragung ist abgeschlossen, die neue Logik läuft. Nur die Nachprüfung ist gescheitert.{run.BackupText}"
        };

        private IProgress<int> StartProgress(int maximum)
        {
            Progress = 0;
            ProgressMaximum = maximum;
            int phase = ++_progressPhase;

            // Meldungen treffen verzögert ein und dürfen den nächsten Abschnitt nicht verstellen
            return new Progress<int>(value =>
            {
                if (phase == _progressPhase)
                    Progress = value;
            });
        }

        /// <summary>Antwortet auf die Rückfrage mit Ja.</summary>
        public void Confirm() => _confirmation?.TrySetResult();

        /// <summary>Bricht ab, solange das für die Steuerung folgenlos ist, sonst ohne Wirkung.</summary>
        public void Cancel()
        {
            if (!IsWriting)
                _cancellation?.Cancel();
        }

        public void Close()
        {
            if (IsRunning)
                return;

            IsVisible = false;
            CanRetry = false;
            LastRequest = null;
        }
    }
}
