using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Net;
using System.Net.Sockets;

namespace SmaHo_C_IDE.Protocol.Tests
{
    /// <summary>Befehle gegen eine nachgebildete Steuerung, mit allen Störungen, die auf der echten Strecke vorkommen.</summary>
    [TestClass]
    public sealed class ControllerConnectionTests
    {
        private static readonly ConnectionOptions Fast = new()
        {
            AnswerTimeout = TimeSpan.FromMilliseconds(400),
            SettleTime = TimeSpan.FromMilliseconds(100),
            PacketGap = TimeSpan.FromMilliseconds(150),
            Attempts = 3
        };

        public TestContext TestContext { get; set; } = null!;

        private CancellationToken Token => TestContext.CancellationTokenSource.Token;

        private Task<ControllerConnection> ConnectAsync(FakeController controller, ConnectionOptions? options = null) =>
            ControllerConnection.ConnectAsync(FakeController.Address, controller.Port, options ?? Fast, Token);

        private static byte[] GetPage(FakeController controller, int page) =>
            controller.Eeprom[(page * ControllerConnection.PageSize)..((page + 1) * ControllerConnection.PageSize)];

        private static async Task<ControllerError> GetErrorAsync(Func<Task> action) =>
            (await Assert.ThrowsExactlyAsync<ControllerException>(action)).Error;

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Liest_Version_und_ganzes_EEPROM()
        {
            await using var controller = new FakeController();
            await using var connection = await ConnectAsync(controller);
            var pages = new List<int>();

            await connection.PingAsync(Token);
            var info = await connection.ReadInfoAsync(Token);
            byte[] image = await connection.ReadEepromAsync(new DirectProgress(pages.Add), Token);

            Assert.AreEqual(new ControllerInfo(new Version(2, 1), new Version(2, 3)), info);
            CollectionAssert.AreEqual(controller.Eeprom, image);
            CollectionAssert.AreEqual(Enumerable.Range(1, 512).ToList(), pages);
            CollectionAssert.AreEqual(
                Enumerable.Range(0, 512).ToList(),
                controller.Requests.Where(r => r.Command == 0x0A).Select(FakeController.GetPage).ToList());
            Assert.HasCount(514, controller.Requests);
        }

        private sealed class DirectProgress(Action<int> report) : IProgress<int>
        {
            public void Report(int value) => report(value);
        }

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Ereignisse_gelten_nie_als_Antwort()
        {
            await using var controller = new FakeController();
            byte[] events =
            [
                .. FakeController.Event(ControllerPacket.InputChanged, 5, 1),
                .. FakeController.Event(ControllerPacket.OutputChanged, 7, 0),
                .. FakeController.Event(ControllerPacket.VirtualOutputChanged, 1, 1),
                .. FakeController.Event(ControllerPacket.Text, "EEP"u8.ToArray()),
                .. FakeController.Event(ControllerPacket.SmartMeterData, 0, 0, 0, 2, 0x5A, 0x5A),
                .. FakeController.Status(StatusCode.Restarted),
                .. FakeController.Status(StatusCode.ExpanderFailure),
                .. FakeController.Event(ControllerPacket.ExpanderState, 9, 2, 0, 0)
            ];
            controller.Handler = async (request, _) =>
            {
                await controller.SendAsync(events);
                byte[] answer = controller.CreateAnswer(request);
                await controller.SendAsync(answer[..^4]); // Daten
                await controller.SendAsync(events);
                await controller.SendAsync(answer[^4..]); // Status
                await controller.SendAsync(events);
            };
            await using var connection = await ConnectAsync(controller);

            await connection.PingAsync(Token);
            Assert.AreEqual(new Version(2, 3), (await connection.ReadInfoAsync(Token)).Firmware);
            for (int page = 0; page < 20; page++)
                CollectionAssert.AreEqual(GetPage(controller, page), await connection.ReadPageAsync(page, Token));

            Assert.HasCount(22, controller.Requests, "Kein Befehl musste wiederholt werden");
        }

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Nur_Ereignisse_ergeben_keine_Antwort()
        {
            await using var controller = new FakeController();
            controller.Handler = (_, _) => controller.SendAsync(
                [.. FakeController.Status(StatusCode.Restarted), .. FakeController.Status(StatusCode.ExpanderFailure), .. FakeController.Event(ControllerPacket.InputChanged, 1, 1)]);
            await using var connection = await ConnectAsync(controller);

            Assert.AreEqual(ControllerError.NoAnswer, await GetErrorAsync(() => connection.PingAsync(Token)));
            Assert.HasCount(3, controller.Requests);
        }

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Zerstueckelte_Antworten_werden_zusammengesetzt()
        {
            await using var controller = new FakeController();
            controller.Handler = async (request, _) =>
            {
                foreach (byte[] chunk in controller.CreateAnswer(request).Chunk(7))
                {
                    await controller.SendAsync(chunk);
                    await Task.Delay(1);
                }
            };
            await using var connection = await ConnectAsync(controller, Fast with { AnswerTimeout = TimeSpan.FromSeconds(5) });

            for (int page = 300; page < 305; page++)
                CollectionAssert.AreEqual(GetPage(controller, page), await connection.ReadPageAsync(page, Token));

            Assert.HasCount(5, controller.Requests);
        }

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        [DataRow(0, 138, DisplayName = "Ganze Antwort")]
        [DataRow(0, 1, DisplayName = "Anfang")]
        [DataRow(60, 1, DisplayName = "Ein Datenbyte")]
        [DataRow(134, 4, DisplayName = "Nur der Status")]
        [DataRow(0, 134, DisplayName = "Nur die Daten")]
        public async Task Verlorene_Bytes_fuehren_zur_Wiederholung(int start, int count)
        {
            await using var controller = new FakeController();
            controller.Handler = (request, number) =>
            {
                byte[] answer = controller.CreateAnswer(request);
                return controller.SendAsync(number == 1 ? [.. answer[..start], .. answer[(start + count)..]] : answer);
            };
            await using var connection = await ConnectAsync(controller);

            CollectionAssert.AreEqual(GetPage(controller, 3), await connection.ReadPageAsync(3, Token));
            CollectionAssert.AreEqual(GetPage(controller, 4), await connection.ReadPageAsync(4, Token));

            CollectionAssert.AreEqual(new[] { 3, 3, 4 }, controller.Requests.Select(FakeController.GetPage).ToArray());
        }

        /// <summary>Die Antwort kommt erst nach der Zeitüberschreitung, während der nächste Versuch vorbereitet wird.</summary>
        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Verspaetete_Statusantwort_gilt_nicht_fuer_den_naechsten_Versuch()
        {
            await using var controller = new FakeController();
            controller.Handler = async (request, number) =>
            {
                if (number == 1)
                {
                    await Task.Delay(Fast.AnswerTimeout + TimeSpan.FromMilliseconds(40));
                    await controller.SendAsync(FakeController.Status(StatusCode.Ok));
                }
            };
            await using var connection = await ConnectAsync(controller);

            Assert.AreEqual(ControllerError.NoAnswer, await GetErrorAsync(() => connection.PingAsync(Token)));
        }

        /// <summary>Antwort und Wiederholung kommen beide an, die zweite also während der nächsten Seite.</summary>
        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Doppelte_und_fremde_Seiten_werden_uebergangen()
        {
            await using var controller = new FakeController();
            controller.Handler = async (request, _) =>
            {
                int page = FakeController.GetPage(request);
                if (page > 0)
                    await controller.SendAsync([.. controller.EepromData(page - 1), .. FakeController.Status(StatusCode.Ok)]);
                await controller.AnswerAsync(request);
            };
            await using var connection = await ConnectAsync(controller);

            for (int page = 0; page < 10; page++)
                CollectionAssert.AreEqual(GetPage(controller, page), await connection.ReadPageAsync(page, Token));

            Assert.HasCount(10, controller.Requests);
        }

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Falsche_Pruefsumme_wird_wiederholt_und_nach_allen_Versuchen_gemeldet()
        {
            await using var controller = new FakeController();
            int damaged = 1;
            controller.Handler = (request, number) =>
            {
                byte[] answer = controller.CreateAnswer(request);
                if (number <= damaged)
                    answer[50] ^= 0x01;
                return controller.SendAsync(answer);
            };
            await using var connection = await ConnectAsync(controller);

            CollectionAssert.AreEqual(GetPage(controller, 511), await connection.ReadPageAsync(511, Token));
            Assert.HasCount(2, controller.Requests);

            damaged = int.MaxValue;
            Assert.AreEqual(ControllerError.WrongChecksum, await GetErrorAsync(() => connection.ReadPageAsync(0, Token)));
            Assert.HasCount(5, controller.Requests);
        }

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Programmiermodus_lehnt_die_Versionsabfrage_ab()
        {
            await using var controller = new FakeController { IsInConfigMode = true };
            await using var connection = await ConnectAsync(controller);

            await connection.PingAsync(Token);
            Assert.AreEqual(ControllerError.Rejected, await GetErrorAsync(() => connection.ReadInfoAsync(Token)));
            CollectionAssert.AreEqual(GetPage(controller, 0), await connection.ReadPageAsync(0, Token));
        }

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Gleichzeitige_Aufrufe_werden_nacheinander_gesendet()
        {
            await using var controller = new FakeController();
            int open = 0;
            bool isOverlapping = false;
            controller.Handler = async (request, _) =>
            {
                isOverlapping |= Interlocked.Increment(ref open) > 1;
                await Task.Delay(5);
                isOverlapping |= controller.Requests.Count != controller.Requests.ToList().IndexOf(request) + 1;
                Interlocked.Decrement(ref open);
                await controller.AnswerAsync(request);
            };
            await using var connection = await ConnectAsync(controller);

            var pages = await Task.WhenAll(Enumerable.Range(0, 10).Select(page => connection.ReadPageAsync(page, Token)));

            for (int page = 0; page < 10; page++)
                CollectionAssert.AreEqual(GetPage(controller, page), pages[page]);
            Assert.IsFalse(isOverlapping);
        }

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Beendete_Verbindung_wird_sofort_gemeldet()
        {
            await using var controller = new FakeController();
            controller.Handler = async (request, number) =>
            {
                if (number == 3)
                    controller.Disconnect();
                else
                    await controller.AnswerAsync(request);
            };
            await using var connection = await ConnectAsync(controller, Fast with { AnswerTimeout = TimeSpan.FromSeconds(30) });

            Assert.AreEqual(ControllerError.ConnectionLost, await GetErrorAsync(() => connection.ReadEepromAsync(null, Token)));
            Assert.AreEqual(ControllerError.ConnectionLost, await GetErrorAsync(() => connection.PingAsync(Token)));
        }

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Abbrechen_beendet_das_Lesen_sofort_und_die_Verbindung_bleibt_benutzbar()
        {
            await using var controller = new FakeController();
            using var cancellation = new CancellationTokenSource();
            controller.Handler = async (request, number) =>
            {
                if (number == 3)
                    await cancellation.CancelAsync();
                else
                    await controller.AnswerAsync(request);
            };
            await using var connection = await ConnectAsync(controller);

            await Assert.ThrowsAsync<OperationCanceledException>(() => connection.ReadEepromAsync(null, cancellation.Token));

            CollectionAssert.AreEqual(GetPage(controller, 9), await connection.ReadPageAsync(9, Token));
        }

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Geschlossener_Port_ist_nicht_erreichbar()
        {
            // Kurz belegen und wieder freigeben: Danach hört dort niemand zu
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();

            var error = await Assert.ThrowsExactlyAsync<ControllerException>(
                () => ControllerConnection.ConnectAsync(FakeController.Address, port, Fast with { ConnectTimeout = TimeSpan.FromSeconds(20) }, Token));

            Assert.AreEqual(ControllerError.Unreachable, error.Error);
            StringAssert.Contains(error.Message, $"Port {port}");
        }

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Seiten_ausserhalb_des_EEPROM_werden_nicht_gesendet()
        {
            await using var controller = new FakeController();
            await using var connection = await ConnectAsync(controller);

            await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => connection.ReadPageAsync(512, Token));
            await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => connection.ReadPageAsync(-1, Token));

            Assert.IsEmpty(controller.Requests);
        }
    }
}
