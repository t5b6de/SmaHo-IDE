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

        public FakeController()
        {
            _listener.Start();
            _running = RunAsync();
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public byte[] Eeprom { get; init; } = CreateRandomImage();

        public (byte Major, byte Minor) Firmware { get; set; } = (2, 3);

        public bool IsInConfigMode { get; set; }

        /// <summary>Im Programmiermodus wurde etwas geschrieben, das Commit startet die Logik neu.</summary>
        public bool HasChanges { get; private set; }

        /// <summary>Inhalt des EEPROM beim letzten Neustart der Logik; null = noch keiner.</summary>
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
            StartedLogic = [.. Eeprom];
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

        public Task AnswerAsync(Packet request) => SendAsync(CreateAnswer(request));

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
                foreach (var request in parser.Push(buffer.AsSpan(0, count)))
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
