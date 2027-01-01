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
        private readonly Task _receiving;

        /// <summary>Ein Befehl blieb ohne Abschluss, seine Antwort kann noch eintreffen.</summary>
        private bool _mayAnswerLate;

        private enum AnswerMatch
        {
            /// <summary>Ereignis oder verspätete Antwort auf einen früheren Befehl.</summary>
            Other,
            Valid,
            WrongChecksum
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

        /// <summary>Prüft, ob die Steuerung antwortet. Geht auch im Programmiermodus.</summary>
        public Task PingAsync(CancellationToken cancellationToken = default) =>
            ExecuteAsync(HostCommand.Ping, [], matchAnswer: null, cancellationToken);

        /// <summary>Im Programmiermodus lehnt die Steuerung das ab (<see cref="ControllerError.Rejected"/>).</summary>
        public async Task<ControllerInfo> ReadInfoAsync(CancellationToken cancellationToken = default)
        {
            var answer = await ExecuteAsync(
                HostCommand.InfoRequest, [], p => p.Is(ControllerPacket.InfoResult) ? AnswerMatch.Valid : AnswerMatch.Other, cancellationToken)
                .ConfigureAwait(false);
            byte[] data = answer!.Data;
            return new ControllerInfo(new Version(data[0], data[1]), new Version(data[2], data[3]));
        }

        /// <returns>Die <see cref="PageSize"/> Byte der Seite, Prüfsumme geprüft.</returns>
        public async Task<byte[]> ReadPageAsync(int page, CancellationToken cancellationToken = default)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(page);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(page, PageCount);
            byte[] address = [(byte)(page >> 8), (byte)page];
            var answer = await ExecuteAsync(HostCommand.ReadEeprom, address, Match, cancellationToken).ConfigureAwait(false);
            return answer!.Data[2..^1];

            AnswerMatch Match(Packet packet)
            {
                if (!packet.Is(ControllerPacket.EepromData) || !packet.Data.AsSpan(0, 2).SequenceEqual(address))
                    return AnswerMatch.Other;

                return Crc8.Compute(packet.Data.AsSpan(2, PageSize)) == packet.Data[^1] ? AnswerMatch.Valid : AnswerMatch.WrongChecksum;
            }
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
            byte[] request = new Packet((byte)command, data).ToBytes();
            await _openCommand.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                for (int attempt = 1; ; attempt++)
                {
                    await DiscardOldPacketsAsync(cancellationToken).ConfigureAwait(false);
                    _mayAnswerLate = true;
                    await SendAsync(request, cancellationToken).ConfigureAwait(false);

                    var (answer, error) = await ReceiveAnswerAsync(matchAnswer, cancellationToken).ConfigureAwait(false);
                    if (error == null)
                    {
                        _mayAnswerLate = false;
                        return answer;
                    }

                    if (attempt >= _options.Attempts)
                        throw CreateException(error.Value);
                }
            }
            finally
            {
                _openCommand.Release();
            }
        }

        private static ControllerException CreateException(ControllerError error) => new(error, error switch
        {
            ControllerError.Rejected =>
                "Die Steuerung lehnt den Befehl ab. Wahrscheinlich ist sie noch im Programmiermodus; ein Neustart der Steuerung beendet ihn.",
            ControllerError.WrongChecksum =>
                "Die Daten kamen mehrmals mit falscher Prüfsumme an. Die Verbindung zwischen Netzwerkmodul und Steuerung ist gestört.",
            _ =>
                "Das Netzwerkmodul ist verbunden, aber die Steuerung antwortet nicht. Oft ist noch ein anderes Programm verbunden, z. B. ioBroker: " +
                "Bitte dort die Verbindung trennen und es erneut versuchen."
        });

        private async Task SendAsync(byte[] request, CancellationToken cancellationToken)
        {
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
                    }

                    continue;
                }

                switch ((StatusCode)packet.Data[0])
                {
                    case StatusCode.Ok when matchAnswer == null || answer != null:
                        return (answer, null);
                    case StatusCode.Ok when isDamaged:
                        return (null, ControllerError.WrongChecksum);
                    case StatusCode.InvalidCommand or StatusCode.MissingData or StatusCode.InvalidParameter when answer == null:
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
            var parser = new PacketParser();
            byte[] buffer = new byte[4096];
            Exception? error = null;
            try
            {
                var lastData = Stopwatch.StartNew();
                while (await _stream.ReadAsync(buffer, _closing.Token).ConfigureAwait(false) is > 0 and int count)
                {
                    if (lastData.Elapsed > _options.PacketGap)
                        parser.Reset();
                    lastData.Restart();

                    foreach (var packet in parser.Push(buffer.AsSpan(0, count)))
                        _received.Writer.TryWrite(packet);
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException)
            {
                error = ex;
            }

            _received.Writer.TryComplete(error);
        }

        public async ValueTask DisposeAsync()
        {
            await _closing.CancelAsync().ConfigureAwait(false);
            _client.Dispose();
            await _receiving.ConfigureAwait(false);
            _closing.Dispose();
        }
    }
}
