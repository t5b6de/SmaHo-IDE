using System.IO;
using System.Net;
using System.Net.Sockets;

namespace SmaHo_C_IDE.Protocol.Tests
{
    /// <summary>
    /// Nachgebildete Steuerung auf dem eigenen Rechner (Loopback, freier Port). Antwortet wie die Firmware laut
    /// <c>uart-protokoll.md</c>; mit <see cref="Handler"/> lassen sich Störungen einbauen. Auch in den Tests der IDE benutzt.
    /// </summary>
    internal sealed class FakeController : IAsyncDisposable
    {
        public const string Address = "127.0.0.1";

        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _closing = new();
        private readonly List<Packet> _requests = [];
        private readonly Task _running;
        private TcpClient? _client;
        private int _connections;
        private int _chunks;

        public FakeController()
        {
            _listener.Start();
            _running = RunAsync();
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public byte[] Eeprom { get; init; } = CreateRandomImage();

        public (byte Major, byte Minor) Firmware { get; set; } = (2, 3);

        /// <summary>
        /// Firmware bis 2.2 oder ein früher Stand von 2.3: Pakete ohne CRC-16. Die des Befehls gilt ihr als überzählige Daten.
        /// </summary>
        public bool IsLegacy { get; set; }

        /// <summary>Stört die Leitung zur Steuerung: empfangene Bytes und ihre laufende Nummer ab 1. Ein Befehl kommt am Stück an.</summary>
        public Func<byte[], int, byte[]>? DamageCommand { get; set; }

        public bool IsInConfigMode { get; set; }

        /// <summary>Im Programmiermodus wurde etwas geschrieben, das Commit startet die Logik neu.</summary>
        public bool HasChanges { get; private set; }

        /// <summary>
        /// Format, das die Firmware beim Start der Logik verlangt, unabhängig von <see cref="Firmware"/>; null = ein früher Stand
        /// ohne diese Prüfung.
        /// </summary>
        public (byte Major, byte Minor)? ExpectedFormat { get; set; } = (2, 3);

        /// <summary>Die Logik ist zuletzt ohne gültige Formatseite gestartet und läuft leer.</summary>
        public bool IsFormatRejected { get; private set; }

        /// <summary>
        /// Was die Logik seit ihrem letzten Neustart ausführt: der damalige Inhalt des EEPROM, ohne gültige Formatseite nur 0xFF;
        /// null = noch kein Neustart.
        /// </summary>
        public byte[]? StartedLogic { get; private set; }

        /// <summary>Wird nach jeder geschriebenen Seite aufgerufen, um Zwischenstände zu prüfen.</summary>
        public Action? PageWritten { get; set; }

        /// <summary>Ersetzt die normale Antwort: Befehl und seine laufende Nummer ab 1.</summary>
        public Func<Packet, int, Task>? Handler { get; set; }

        /// <summary>Alle empfangenen Befehle in ihrer Reihenfolge.</summary>
        public IReadOnlyList<Packet> Requests
        {
            get
            {
                lock (_requests)
                    return _requests.ToList();
            }
        }

        public int ConnectionCount => Volatile.Read(ref _connections);

        /// <summary>Anzahl der gesendeten Befehle, auch der beschädigten.</summary>
        public int ReceivedCount => Volatile.Read(ref _chunks);

        /// <summary>Zufällig, aber immer gleich; enthält damit auch viele 0x5A.</summary>
        public static byte[] CreateRandomImage()
        {
            byte[] image = new byte[ControllerConnection.PageCount * ControllerConnection.PageSize];
            new Random(1).NextBytes(image);
            return image;
        }

        public static byte[] Status(StatusCode code) => new Packet((byte)ControllerPacket.Status, [(byte)code]).ToBytes();

        public static byte[] Event(ControllerPacket kind, params byte[] data) => new Packet((byte)kind, data).ToBytes();

        public byte[] EepromData(int page)
        {
            byte[] data = Eeprom.AsSpan(page * ControllerConnection.PageSize, ControllerConnection.PageSize).ToArray();
            return Event(ControllerPacket.EepromData, [(byte)(page >> 8), (byte)page, .. data, Crc8.Compute(data)]);
        }

        public static int GetPage(Packet request) => (request.Data[0] << 8) | request.Data[1];

        /// <summary>Wie Strom aus und wieder an.</summary>
        public void Restart()
        {
            IsInConfigMode = false;
            HasChanges = false;
            IsFormatRejected = ExpectedFormat is { } format && !HasFormat(format.Major, format.Minor);
            StartedLogic = IsFormatRejected ? Enumerable.Repeat((byte)0xFF, Eeprom.Length).ToArray() : [.. Eeprom];
        }

        private bool HasFormat(byte major, byte minor)
        {
            var page = Eeprom.AsSpan(^ControllerConnection.PageSize..);
            ushort crc = Crc16.Compute(page[..^2]);
            return page[0] == major && page[1] == minor && page[^2] == (byte)crc && page[^1] == (byte)(crc >> 8);
        }

        /// <summary>Gültige Formatseite, CRC-16 in Little Endian (<c>eeprom-speicherlayout.md</c>, §4.8).</summary>
        /// <param name="reserved">Füllt die reservierten Bytes.</param>
        public static byte[] CreateFormatPage(byte major, byte minor, byte reserved = 0xFF)
        {
            byte[] page = Enumerable.Repeat(reserved, ControllerConnection.PageSize).ToArray();
            page[0] = major;
            page[1] = minor;
            ushort crc = Crc16.Compute(page.AsSpan(..^2));
            page[^2] = (byte)crc;
            page[^1] = (byte)(crc >> 8);
            return page;
        }

        /// <summary>Führt den Befehl aus und liefert die Antwort der Firmware.</summary>
        public byte[] CreateAnswer(Packet request)
        {
            switch ((HostCommand)request.Command)
            {
                case HostCommand.Ping:
                    return Status(StatusCode.Ok);
                case HostCommand.InfoRequest when !IsInConfigMode:
                    return [.. Event(ControllerPacket.InfoResult, 2, 1, Firmware.Major, Firmware.Minor), .. Status(StatusCode.Ok)];
                case HostCommand.ReadEeprom:
                    return [.. EepromData(GetPage(request)), .. Status(StatusCode.Ok)];
                case HostCommand.EnterConfigMode when !IsInConfigMode:
                    IsInConfigMode = true;
                    return Status(StatusCode.Ok);
                case HostCommand.WriteEeprom when IsInConfigMode:
                    return Write(request);
                case HostCommand.Commit when IsInConfigMode:
                    if (!HasChanges)
                    {
                        IsInConfigMode = false;
                        return Status(StatusCode.Ok);
                    }

                    Restart();
                    return
                    [
                        .. Status(StatusCode.Restarted),
                        .. Event(ControllerPacket.InfoResult, 2, 1, Firmware.Major, Firmware.Minor),
                        .. IsFormatRejected ? Event(ControllerPacket.Text, "EEP FMT ERR"u8.ToArray()) : [],
                        .. Status(StatusCode.Ok)
                    ];
                default:
                    return Status(StatusCode.InvalidCommand);
            }
        }

        private byte[] Write(Packet request)
        {
            if (Crc8.Compute(request.Data.AsSpan(2)) != 0)
                return [.. Event(ControllerPacket.Text, "EEP CRC ERR"u8.ToArray()), .. Status(StatusCode.InvalidParameter)];

            int page = GetPage(request);
            request.Data.AsSpan(2, ControllerConnection.PageSize).CopyTo(Eeprom.AsSpan(page * ControllerConnection.PageSize));
            HasChanges = true;
            PageWritten?.Invoke();
            return [.. EepromData(page), .. Status(StatusCode.Ok)];
        }

        public Task AnswerAsync(Packet request)
        {
            byte[] answer = CreateAnswer(request);
            return SendAsync(IsLegacy ? new PacketParser().Push(answer).SelectMany(ToLegacyBytes).ToArray() : answer);
        }

        /// <summary>Früheres Format: Die Länge zählt nur Befehl und Daten, es gibt keine CRC-16.</summary>
        public static byte[] ToLegacyBytes(Packet packet) => [Packet.Sync, (byte)(1 + packet.Data.Length), packet.Command, .. packet.Data];

        /// <summary>Prüft wie die alte Firmware nur Sync und Länge. Nur für Befehle, die am Stück ankommen.</summary>
        private static List<Packet> ParseLegacy(ReadOnlySpan<byte> bytes)
        {
            var packets = new List<Packet>();
            while (bytes.Length >= 3 && bytes[0] == Packet.Sync && bytes.Length >= 2 + bytes[1])
            {
                packets.Add(new Packet(bytes[2], bytes[3..(2 + bytes[1])].ToArray()));
                bytes = bytes[(2 + bytes[1])..];
            }

            return packets;
        }

        public async Task SendAsync(params byte[] bytes) => await _client!.GetStream().WriteAsync(bytes, _closing.Token);

        public void Disconnect() => _client!.Close();

        private async Task RunAsync()
        {
            try
            {
                while (true)
                {
                    using var client = await _listener.AcceptTcpClientAsync(_closing.Token);
                    client.NoDelay = true;
                    _client = client;
                    Interlocked.Increment(ref _connections);
                    try
                    {
                        await ServeAsync(client);
                    }
                    catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
                    {
                        // Die Gegenseite oder der Test hat die Verbindung beendet
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Testende
            }
        }

        private async Task ServeAsync(TcpClient client)
        {
            var stream = client.GetStream();
            var parser = new PacketParser();
            byte[] buffer = new byte[1024];
            while (await stream.ReadAsync(buffer, _closing.Token) is > 0 and int count)
            {
                byte[] bytes = buffer[..count];
                int chunk = Interlocked.Increment(ref _chunks);
                bytes = DamageCommand?.Invoke(bytes, chunk) ?? bytes;
                foreach (var request in IsLegacy ? ParseLegacy(bytes) : parser.Push(bytes))
                {
                    int number;
                    lock (_requests)
                    {
                        _requests.Add(request);
                        number = _requests.Count;
                    }

                    await (Handler?.Invoke(request, number) ?? AnswerAsync(request));
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _closing.CancelAsync();
            await _running;
            _listener.Stop();
            _closing.Dispose();
        }
    }
}
