using System.Diagnostics;
using System.Net.Sockets;
using System.Threading.Channels;

namespace SmaHo_C_IDE.Protocol
{
    /// <summary>
    /// Verbindung zur Steuerung über ihr Netzwerkmodul (TCP). Es ist immer nur ein Befehl offen, weil Statusantworten nicht
    /// sagen, wozu sie gehören. Ereignisse der Steuerung kommen jederzeit dazwischen und gelten nie als Antwort.
    /// </summary>
    public sealed class ControllerConnection : IAsyncDisposable
    {
        /// <summary>Kleinste Einheit beim Lesen des EEPROM, in Byte.</summary>
        public const int PageSize = 128;

        public const int PageCount = 512;

        private readonly TcpClient _client;
        private readonly NetworkStream _stream;
        private readonly ConnectionOptions _options;
        private readonly Channel<Packet> _received = Channel.CreateUnbounded<Packet>();
        private readonly CancellationTokenSource _closing = new();
        private readonly SemaphoreSlim _openCommand = new(1, 1);
        private readonly PacketParser _parser = new();
        private readonly Task _receiving;

        /// <summary>Ein Befehl blieb ohne Abschluss, seine Antwort kann noch eintreffen.</summary>
        private bool _mayAnswerLate;

        /// <summary>Mindestens ein Paket mit richtiger CRC-16 ist angekommen: Die Firmware beherrscht das Format.</summary>
        private volatile bool _hasReceivedPacket;

        private volatile bool _isFirmwareTooOld;

        private enum AnswerMatch
        {
            /// <summary>Ereignis oder verspätete Antwort auf einen früheren Befehl.</summary>
            Other,
            Valid,
            WrongChecksum,

            /// <summary>Die Steuerung meldet einen Schreibfehler oder liefert anderen Inhalt zurück.</summary>
            WriteFailed
        }

        private ControllerConnection(TcpClient client, ConnectionOptions options)
        {
            _client = client;
            _stream = client.GetStream();
            _options = options;
            _receiving = ReceiveAsync();
        }

        /// <exception cref="ControllerException">Nicht erreichbar.</exception>
        /// <exception cref="OperationCanceledException">Abgebrochen.</exception>
        public static async Task<ControllerConnection> ConnectAsync(
            string address, int port, ConnectionOptions? options = null, CancellationToken cancellationToken = default)
        {
            options ??= new ConnectionOptions();
            var client = new TcpClient { NoDelay = true };
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(options.ConnectTimeout);
            try
            {
                await client.ConnectAsync(address, port, timeout.Token).ConfigureAwait(false);
                return new ControllerConnection(client, options);
            }
            catch (Exception ex)
            {
                client.Dispose();
                cancellationToken.ThrowIfCancellationRequested();
                string? reason = ex switch
                {
                    SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain } =>
                        "Diesen Namen kennt das Netzwerk nicht.",
                    SocketException { SocketErrorCode: SocketError.ConnectionRefused } =>
                        "Das Gerät lehnt die Verbindung ab. Entweder stimmt der Port nicht, oder ein anderes Programm ist schon verbunden, z. B. ioBroker.",
                    SocketException or OperationCanceledException =>
                        "Unter dieser Adresse meldet sich nichts. Bitte Adresse, Netzwerk und Stromversorgung prüfen.",
                    _ => null
                };
                if (reason == null)
                    throw;

                throw new ControllerException(ControllerError.Unreachable, $"Die Steuerung ist unter {address}, Port {port} nicht erreichbar. {reason}", ex);
            }
        }

        /// <summary>
        /// Prüft, ob die Steuerung antwortet und das Paketformat mit CRC-16 beherrscht. Geht auch im Programmiermodus. Muss der
        /// erste Befehl sein: Nur hier wird alte Firmware erkannt.
        /// </summary>
        /// <exception cref="ControllerException">Auch <see cref="ControllerError.FirmwareTooOld"/>.</exception>
        public async Task PingAsync(CancellationToken cancellationToken = default)
        {
            for (int attempt = 1; ; attempt++)
            {
                int legacyOkCount = _parser.LegacyOkCount;
                var (_, error) = await ExecuteOnceAsync(HostCommand.Ping, [], matchAnswer: null, cancellationToken).ConfigureAwait(false);
                if (error == null)
                    return;

                // Die vier Bytes können auch zufällig in beschädigten Daten stehen. Jedes gültige Paket widerlegt alte Firmware
                if (error == ControllerError.NoAnswer && !_hasReceivedPacket && _parser.LegacyOkCount != legacyOkCount)
                {
                    _isFirmwareTooOld = true;
                    throw CreateException(HostCommand.Ping, ControllerError.FirmwareTooOld);
                }

                if (attempt >= _options.Attempts)
                    throw CreateException(HostCommand.Ping, error.Value);
            }
        }

        /// <summary>Im Programmiermodus lehnt die Steuerung das ab (<see cref="ControllerError.Rejected"/>).</summary>
        public async Task<ControllerInfo> ReadInfoAsync(CancellationToken cancellationToken = default)
        {
            var answer = await ExecuteAsync(
                HostCommand.InfoRequest, [], p => p.Is(ControllerPacket.InfoResult) ? AnswerMatch.Valid : AnswerMatch.Other, cancellationToken)
                .ConfigureAwait(false);
            byte[] data = answer!.Data;
            return new ControllerInfo(new Version(data[0], data[1]), new Version(data[2], data[3]));
        }

        /// <summary>Wie <see cref="ReadInfoAsync"/>; null = die Steuerung ist im Programmiermodus und nennt ihre Version nicht.</summary>
        public async Task<ControllerInfo?> TryReadInfoAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                return await ReadInfoAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (ControllerException ex) when (ex.Error == ControllerError.Rejected)
            {
                return null;
            }
        }

        /// <summary>
        /// Schaltet den Programmiermodus ein. Die Logik läuft weiter. Ist er schon an, lehnt die Steuerung den Befehl ab; ob
        /// er gewirkt hat, entscheidet daher im Zweifel die Versionsabfrage, die es nur außerhalb des Programmiermodus gibt.
        /// </summary>
        public async Task EnterConfigModeAsync(CancellationToken cancellationToken = default)
        {
            for (int attempt = 1; ; attempt++)
            {
                var (_, error) = await ExecuteOnceAsync(HostCommand.EnterConfigMode, [], matchAnswer: null, cancellationToken).ConfigureAwait(false);
                if (error == null || await TryReadInfoAsync(cancellationToken).ConfigureAwait(false) == null)
                    return;
                if (attempt >= _options.Attempts)
                    throw CreateException(HostCommand.EnterConfigMode, error.Value);
            }
        }

        /// <summary>
        /// Schreibt eine Seite und vergleicht, was die Steuerung danach aus dem EEPROM zurückliefert. Nur im Programmiermodus,
        /// sonst <see cref="ControllerError.Rejected"/>. Nach einem Fehler ist der Inhalt der Seite unbekannt.
        /// </summary>
        /// <param name="data">Genau <see cref="PageSize"/> Byte.</param>
        public async Task WritePageAsync(int page, byte[] data, CancellationToken cancellationToken = default)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(page);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(page, PageCount);
            if (data.Length != PageSize)
                throw new ArgumentException($"Eine Seite hat {PageSize} Byte, nicht {data.Length}.", nameof(data));

            byte[] address = [(byte)(page >> 8), (byte)page];
            await ExecuteAsync(HostCommand.WriteEeprom, [.. address, .. data, Crc8.Compute(data)], Match, cancellationToken).ConfigureAwait(false);

            AnswerMatch Match(Packet packet)
            {
                // Scheitert auch das Zurücklesen, schickt die Firmware die empfangenen Daten zurück: Der Vergleich allein genügt nicht
                if (packet.Is(ControllerPacket.Text) && packet.Data.AsSpan().SequenceEqual("EEP WERR"u8))
                    return AnswerMatch.WriteFailed;

                var match = MatchPage(packet, address);
                return match == AnswerMatch.Valid && !packet.Data.AsSpan(2, PageSize).SequenceEqual(data) ? AnswerMatch.WriteFailed : match;
            }
        }

        /// <summary>
        /// Beendet den Programmiermodus; wurde etwas geschrieben, startet die Steuerung ihre Logik neu. Ein zweites Commit
        /// würde abgelehnt, auch wenn das erste gewirkt hat. Ob es gewirkt hat, entscheidet daher immer die Versionsabfrage,
        /// und nur wenn der Programmiermodus sicher noch an ist, wird es wiederholt.
        /// </summary>
        /// <exception cref="ControllerException">Der Ausgang ist unbekannt, außer bei <see cref="ControllerError.Rejected"/>.</exception>
        public async Task<CommitResult> CommitAsync(CancellationToken cancellationToken = default)
        {
            for (int attempt = 1; ; attempt++)
            {
                bool isFormatRejected = await SendCommitAsync(cancellationToken).ConfigureAwait(false);
                if (await TryReadInfoAsync(cancellationToken).ConfigureAwait(false) is { } info)
                    return new CommitResult(info, isFormatRejected);
                if (attempt >= _options.Attempts)
                    throw CreateException(HostCommand.Commit, ControllerError.Rejected);
            }
        }

        /// <returns>Die Firmware hat das Format des EEPROM abgelehnt. Das meldet sie nur als Text, abgeschlossen wird trotzdem mit OK.</returns>
        private async Task<bool> SendCommitAsync(CancellationToken cancellationToken)
        {
            await _openCommand.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await DiscardOldPacketsAsync(cancellationToken).ConfigureAwait(false);
                _mayAnswerLate = true;
                await SendAsync(new Packet((byte)HostCommand.Commit, []).ToBytes(), cancellationToken).ConfigureAwait(false);

                var clock = Stopwatch.StartNew();
                var end = _options.CommitStartTimeout;
                bool isFormatRejected = false;
                while (await TryReceiveAsync(end - clock.Elapsed, cancellationToken).ConfigureAwait(false) is { } packet)
                {
                    if (!packet.Is(ControllerPacket.Status))
                    {
                        isFormatRejected |= packet.Is(ControllerPacket.Text) && packet.Data.AsSpan().SequenceEqual("EEP FMT ERR"u8);
                        continue;
                    }

                    switch ((StatusCode)packet.Data[0])
                    {
                        case StatusCode.Restarted:
                            end = clock.Elapsed + _options.CommitTimeout;
                            break;
                        case StatusCode.Ok or StatusCode.InvalidCommand:
                            _mayAnswerLate = false;
                            return isFormatRejected;
                    }
                }

                return isFormatRejected;
            }
            finally
            {
                _openCommand.Release();
            }
        }

        /// <returns>Die <see cref="PageSize"/> Byte der Seite, CRC-8 geprüft.</returns>
        public async Task<byte[]> ReadPageAsync(int page, CancellationToken cancellationToken = default)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(page);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(page, PageCount);
            byte[] address = [(byte)(page >> 8), (byte)page];
            var answer = await ExecuteAsync(HostCommand.ReadEeprom, address, p => MatchPage(p, address), cancellationToken).ConfigureAwait(false);
            return answer!.Data[2..^1];
        }

        private static AnswerMatch MatchPage(Packet packet, byte[] address)
        {
            if (!packet.Is(ControllerPacket.EepromData) || !packet.Data.AsSpan(0, 2).SequenceEqual(address))
                return AnswerMatch.Other;

            return Crc8.Compute(packet.Data.AsSpan(2, PageSize)) == packet.Data[^1] ? AnswerMatch.Valid : AnswerMatch.WrongChecksum;
        }

        /// <summary>Liest das ganze EEPROM. Ein Ergebnis gibt es nur, wenn jede Seite mit richtiger Prüfsumme angekommen ist.</summary>
        /// <param name="progress">Anzahl der gelesenen Seiten.</param>
        public async Task<byte[]> ReadEepromAsync(IProgress<int>? progress = null, CancellationToken cancellationToken = default)
        {
            byte[] image = new byte[PageCount * PageSize];
            for (int page = 0; page < PageCount; page++)
            {
                byte[] data = await ReadPageAsync(page, cancellationToken).ConfigureAwait(false);
                data.CopyTo(image, page * PageSize);
                progress?.Report(page + 1);
            }

            return image;
        }

        /// <summary>
        /// Sendet einen Befehl und wartet auf seine Antwort, bei Bedarf mehrmals. Nur für Befehle, die ein zweites Mal
        /// dasselbe bewirken.
        /// </summary>
        /// <param name="matchAnswer">Erkennt das Datenpaket der Antwort; null = es kommt nur ein Status.</param>
        /// <returns>Das Datenpaket; null, wenn nur ein Status erwartet wird.</returns>
        private async Task<Packet?> ExecuteAsync(
            HostCommand command, byte[] data, Func<Packet, AnswerMatch>? matchAnswer, CancellationToken cancellationToken)
        {
            for (int attempt = 1; ; attempt++)
            {
                var (answer, error) = await ExecuteOnceAsync(command, data, matchAnswer, cancellationToken).ConfigureAwait(false);
                if (error == null)
                    return answer;
                if (attempt >= _options.Attempts)
                    throw CreateException(command, error.Value);
            }
        }

        private async Task<(Packet? Answer, ControllerError? Error)> ExecuteOnceAsync(
            HostCommand command, byte[] data, Func<Packet, AnswerMatch>? matchAnswer, CancellationToken cancellationToken)
        {
            await _openCommand.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await DiscardOldPacketsAsync(cancellationToken).ConfigureAwait(false);
                _mayAnswerLate = true;
                await SendAsync(new Packet((byte)command, data).ToBytes(), cancellationToken).ConfigureAwait(false);

                var result = await ReceiveAnswerAsync(matchAnswer, cancellationToken).ConfigureAwait(false);
                if (result.Error == null)
                    _mayAnswerLate = false;
                return result;
            }
            finally
            {
                _openCommand.Release();
            }
        }

        private static ControllerException CreateException(HostCommand command, ControllerError error) => new(error, error switch
        {
            ControllerError.Rejected when command == HostCommand.WriteEeprom =>
                "Die Steuerung nimmt keine Daten an. Sie ist nicht mehr im Programmiermodus, wahrscheinlich wurde sie neu gestartet.",
            ControllerError.Rejected when command == HostCommand.Commit =>
                "Die Steuerung beendet den Programmiermodus nicht.",
            ControllerError.Rejected when command == HostCommand.EnterConfigMode =>
                "Die Steuerung wechselt nicht in den Programmiermodus.",
            ControllerError.Rejected =>
                "Die Steuerung lehnt den Befehl ab. Wahrscheinlich ist sie noch im Programmiermodus, z. B. nach einer gescheiterten Übertragung. " +
                "Eine vollständige Übertragung beendet ihn, ebenso ein Neustart der Steuerung.",
            ControllerError.WriteFailed =>
                "Eine Seite ließ sich mehrmals nicht richtig schreiben. Vielleicht ist das EEPROM der Steuerung defekt.",
            ControllerError.WrongChecksum =>
                "Die Prüfsumme der EEPROM-Seite war mehrmals falsch, obwohl die Pakete unbeschädigt ankamen. Der Fehler liegt daher " +
                "wahrscheinlich in der Steuerung und nicht an der Leitung.",
            ControllerError.FirmwareTooOld =>
                $"Die Firmware der Steuerung ist zu alt, sie antwortet im früheren Paketformat ohne Prüfsumme. {ControllerInfo.FirmwareHint}",
            _ =>
                "Das Netzwerkmodul ist verbunden, aber die Steuerung antwortet nicht. Oft ist noch ein anderes Programm verbunden, z. B. ioBroker: " +
                "Bitte dort die Verbindung trennen und es erneut versuchen. Auch eine gestörte Leitung zwischen Netzwerkmodul und Steuerung ist " +
                "möglich: Beschädigte Pakete bleiben unbeantwortet."
        });

        private async Task SendAsync(byte[] request, CancellationToken cancellationToken)
        {
            if (_isFirmwareTooOld)
                throw CreateException(HostCommand.Ping, ControllerError.FirmwareTooOld);

            try
            {
                // In einem Stück: Die Firmware verwirft ein Paket, das 200 ms lang stockt
                await _stream.WriteAsync(request, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException)
            {
                throw CreateConnectionLost(ex);
            }
        }

        /// <summary>
        /// Ein OK zählt erst nach den eigenen Daten. Kommt es vorher, gehört es zu einem früheren Befehl, oder die Daten sind
        /// verloren gegangen.
        /// </summary>
        private async Task<(Packet? Answer, ControllerError? Error)> ReceiveAnswerAsync(
            Func<Packet, AnswerMatch>? matchAnswer, CancellationToken cancellationToken)
        {
            var clock = Stopwatch.StartNew();
            Packet? answer = null;
            bool isDamaged = false;
            bool isWriteFailed = false;
            while (await TryReceiveAsync(_options.AnswerTimeout - clock.Elapsed, cancellationToken).ConfigureAwait(false) is { } packet)
            {
                if (!packet.Is(ControllerPacket.Status))
                {
                    switch (matchAnswer?.Invoke(packet))
                    {
                        case AnswerMatch.Valid:
                            answer = packet;
                            break;
                        case AnswerMatch.WrongChecksum:
                            isDamaged = true;
                            break;
                        case AnswerMatch.WriteFailed:
                            isWriteFailed = true;
                            break;
                    }

                    continue;
                }

                switch ((StatusCode)packet.Data[0])
                {
                    case StatusCode.Ok when isWriteFailed:
                        return (null, ControllerError.WriteFailed);
                    case StatusCode.Ok when matchAnswer == null || answer != null:
                        return (answer, null);
                    case StatusCode.Ok when isDamaged:
                        return (null, ControllerError.WrongChecksum);
                    case StatusCode.InvalidParameter when answer == null:
                        return (null, ControllerError.WrongChecksum);
                    case StatusCode.InvalidCommand or StatusCode.MissingData when answer == null:
                        return (null, ControllerError.Rejected);
                }
            }

            return (null, isDamaged ? ControllerError.WrongChecksum : ControllerError.NoAnswer);
        }

        /// <summary>
        /// Was vor dem Senden eintrifft, kann keine Antwort auf den neuen Befehl sein. Nach einem Fehlschlag zusätzlich
        /// warten, bis keine verspäteten Antworten mehr kommen; laufende Ereignisse verlängern das nicht.
        /// </summary>
        private async Task DiscardOldPacketsAsync(CancellationToken cancellationToken)
        {
            if (_mayAnswerLate)
            {
                var total = Stopwatch.StartNew();
                var quiet = Stopwatch.StartNew();
                while (total.Elapsed < _options.AnswerTimeout
                    && await TryReceiveAsync(_options.SettleTime - quiet.Elapsed, cancellationToken).ConfigureAwait(false) is { } packet)
                {
                    if (packet.Is(ControllerPacket.Status) || packet.Is(ControllerPacket.InfoResult) || packet.Is(ControllerPacket.EepromData))
                        quiet.Restart();
                }
            }

            while (_received.Reader.TryRead(out _))
            {
            }
        }

        /// <returns>null = in dieser Zeit kam kein Paket.</returns>
        private async Task<Packet?> TryReceiveAsync(TimeSpan time, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (time <= TimeSpan.Zero)
                return null;
            if (_received.Reader.TryRead(out var available))
                return available;

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(time);
            try
            {
                return await _received.Reader.ReadAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return null;
            }
            catch (ChannelClosedException ex)
            {
                throw CreateConnectionLost(ex.InnerException);
            }
        }

        private static ControllerException CreateConnectionLost(Exception? inner) => new(
            ControllerError.ConnectionLost,
            "Die Verbindung zur Steuerung wurde unterbrochen. Bitte Netzwerk und Stromversorgung prüfen; vielleicht hat sich auch ein anderes " +
            "Programm verbunden, z. B. ioBroker.",
            inner);

        /// <summary>Liest dauernd mit, unabhängig von Befehlen: Ein abgelaufenes Warten kann so kein Paket zerreißen.</summary>
        private async Task ReceiveAsync()
        {
            byte[] buffer = new byte[4096];
            Exception? error = null;
            try
            {
                while (true)
                {
                    var reading = _stream.ReadAsync(buffer, _closing.Token).AsTask();

                    // Ein falscher Anfang darf eine Antwort dahinter nicht aufhalten, bis zufällig wieder Daten kommen
                    if (_parser.HasPendingBytes && !await CompletesWithinAsync(reading, _options.PacketGap).ConfigureAwait(false))
                        Publish(_parser.Flush());

                    int count = await reading.ConfigureAwait(false);
                    if (count == 0)
                        break;
                    Publish(_parser.Push(buffer.AsSpan(0, count)));
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException)
            {
                error = ex;
            }

            _received.Writer.TryComplete(error);

            void Publish(IReadOnlyList<Packet> packets)
            {
                foreach (var packet in packets)
                {
                    _hasReceivedPacket = true;
                    if (HasRequiredData(packet))
                        _received.Writer.TryWrite(packet);
                }
            }
        }

        private static async Task<bool> CompletesWithinAsync(Task task, TimeSpan time)
        {
            using var timeout = new CancellationTokenSource();
            await Task.WhenAny(task, Task.Delay(time, timeout.Token)).ConfigureAwait(false);
            await timeout.CancelAsync().ConfigureAwait(false);
            return task.IsCompleted;
        }

        /// <summary>
        /// Schützt die Auswertung der Antworten vor zu kurzen Daten. Gehört nicht in den Parser: Ein Paket mit richtiger CRC-16
        /// ist echt, und neuere Firmware darf Daten anhängen.
        /// </summary>
        private static bool HasRequiredData(Packet packet) => (ControllerPacket)packet.Command switch
        {
            ControllerPacket.Status => packet.Data.Length >= 1,
            ControllerPacket.InfoResult => packet.Data.Length >= 4,
            ControllerPacket.EepromData => packet.Data.Length == 2 + PageSize + 1,
            _ => true
        };

        public async ValueTask DisposeAsync()
        {
            await _closing.CancelAsync().ConfigureAwait(false);
            _client.Dispose();
            await _receiving.ConfigureAwait(false);
            _closing.Dispose();
        }
    }
}
