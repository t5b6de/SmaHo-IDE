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
            SettleTime = TimeSpan.FromMilliseconds(200),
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
                await controller.SendAsync(answer[..^6]); // Daten
                await controller.SendAsync(events);
                await controller.SendAsync(answer[^6..]); // Status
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
        [DataRow(0, 142, DisplayName = "Ganze Antwort")]
        [DataRow(0, 1, DisplayName = "Anfang")]
        [DataRow(60, 1, DisplayName = "Ein Datenbyte")]
        [DataRow(136, 6, DisplayName = "Nur der Status")]
        [DataRow(0, 136, DisplayName = "Nur die Daten")]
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
        [DataRow(false, ControllerError.NoAnswer, DisplayName = "Paket beschädigt")]
        [DataRow(true, ControllerError.WrongChecksum, DisplayName = "Nur die CRC-8 der Seite falsch")]
        public async Task Falsche_Pruefsumme_wird_wiederholt_und_nach_allen_Versuchen_gemeldet(bool hasValidPacket, ControllerError expected)
        {
            await using var controller = new FakeController();
            int damaged = 1;
            controller.Handler = (request, number) =>
            {
                byte[] answer = controller.CreateAnswer(request);
                if (number <= damaged)
                {
                    answer[50] ^= 0x01;
                    if (hasValidPacket)
                        answer = [.. new Packet(answer[2], answer[3..134]).ToBytes(), .. answer[136..]];
                }

                return controller.SendAsync(answer);
            };
            await using var connection = await ConnectAsync(controller);

            CollectionAssert.AreEqual(GetPage(controller, 511), await connection.ReadPageAsync(511, Token));
            Assert.HasCount(2, controller.Requests);

            damaged = int.MaxValue;
            Assert.AreEqual(expected, await GetErrorAsync(() => connection.ReadPageAsync(0, Token)));
            Assert.HasCount(5, controller.Requests);
        }

        /// <summary>Die Firmware verwirft das Paket still, nur die Wiederholung hilft.</summary>
        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        [DataRow(0, DisplayName = "Sync")]
        [DataRow(1, DisplayName = "Länge")]
        [DataRow(2, DisplayName = "Befehl")]
        [DataRow(4, DisplayName = "Seitennummer")]
        [DataRow(6, DisplayName = "CRC")]
        public async Task Beschaedigter_Befehl_wird_wiederholt(int index)
        {
            await using var controller = new FakeController();
            controller.DamageCommand = (bytes, number) =>
            {
                if (number == 1)
                    bytes[index] ^= 0x01;
                return bytes;
            };
            await using var connection = await ConnectAsync(controller);

            CollectionAssert.AreEqual(GetPage(controller, 6), await connection.ReadPageAsync(6, Token));

            Assert.AreEqual(2, controller.ReceivedCount);
            Assert.AreEqual(6, FakeController.GetPage(controller.Requests.Single()));
        }

        /// <summary>Nach der Antwort kommt nichts mehr: Nur die Empfangspause kann sie freigeben.</summary>
        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Falscher_Anfang_haelt_die_Antwort_nicht_bis_zum_Timeout_auf()
        {
            await using var controller = new FakeController();
            controller.Handler = (request, _) => controller.SendAsync([0x5A, 0x86, 0x53, .. controller.CreateAnswer(request)]);
            await using var connection = await ConnectAsync(controller, Fast with { AnswerTimeout = TimeSpan.FromSeconds(20) });

            var clock = System.Diagnostics.Stopwatch.StartNew();
            await connection.PingAsync(Token);
            Assert.AreEqual(new Version(2, 3), (await connection.ReadInfoAsync(Token)).Firmware);

            Assert.IsLessThan(TimeSpan.FromSeconds(10), clock.Elapsed);
            Assert.HasCount(2, controller.Requests);
        }

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        [DataRow(false)]
        [DataRow(true)]
        public async Task Alte_Firmware_wird_am_Ping_erkannt_und_bekommt_keinen_weiteren_Befehl(bool isSplit)
        {
            await using var controller = new FakeController { IsLegacy = true };
            if (isSplit)
            {
                controller.Handler = async (_, _) =>
                {
                    // Davor ein Ereignis im alten Format, dessen Länge die Antwort mit einschließt
                    foreach (byte value in new byte[] { 0x5A, 0x40, 0x53, 0x01, 0x5A, 0x02, 0xFF, 0x47 })
                    {
                        await controller.SendAsync(value);
                        await Task.Delay(1);
                    }
                };
            }

            await using var connection = await ConnectAsync(controller, Fast with { AnswerTimeout = TimeSpan.FromSeconds(1) });

            var error = await Assert.ThrowsExactlyAsync<ControllerException>(() => connection.PingAsync(Token));
            Assert.AreEqual(ControllerError.FirmwareTooOld, error.Error);
            StringAssert.Contains(error.Message, "zu alt");
            StringAssert.Contains(error.Message, "aktuelle Stand der Firmware 2.3");

            Assert.AreEqual(ControllerError.FirmwareTooOld, await GetErrorAsync(() => connection.PingAsync(Token)));
            Assert.AreEqual(ControllerError.FirmwareTooOld, await GetErrorAsync(() => connection.ReadPageAsync(0, Token)));
            Assert.AreEqual(ControllerError.FirmwareTooOld, await GetErrorAsync(() => connection.EnterConfigModeAsync(Token)));
            Assert.AreEqual(ControllerError.FirmwareTooOld, await GetErrorAsync(() => connection.CommitAsync(Token)));
            Assert.AreEqual(0x01, controller.Requests.Single().Command);
            Assert.AreEqual(1, controller.ReceivedCount);
        }

        /// <summary>Die Bytefolge des alten OK steht zufällig im Datenstrom.</summary>
        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Gueltige_Pakete_widerlegen_alte_Firmware()
        {
            await using var controller = new FakeController();
            byte[] legacyOk = [0x5A, 0x02, 0xFF, 0x47];
            controller.Handler = (request, _) => controller.SendAsync([.. legacyOk, .. controller.CreateAnswer(request), .. legacyOk]);
            await using var connection = await ConnectAsync(controller);
            await connection.PingAsync(Token);
            CollectionAssert.AreEqual(GetPage(controller, 1), await connection.ReadPageAsync(1, Token));

            controller.Handler = (_, _) => controller.SendAsync(legacyOk);
            Assert.AreEqual(ControllerError.NoAnswer, await GetErrorAsync(() => connection.PingAsync(Token)));

            controller.Handler = null;
            await connection.PingAsync(Token);
        }

        /// <summary>Echte Pakete mit zu wenig Daten dürfen die Auswertung nicht zum Absturz bringen.</summary>
        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Gueltige_Pakete_mit_unerwarteter_Laenge_stoeren_nicht()
        {
            await using var controller = new FakeController();
            controller.Handler = (request, _) => controller.SendAsync(
            [
                .. FakeController.Event(ControllerPacket.Status),
                .. FakeController.Event(ControllerPacket.InfoResult, 2),
                .. FakeController.Event(ControllerPacket.EepromData, 0),
                .. controller.CreateAnswer(request)
            ]);
            await using var connection = await ConnectAsync(controller);

            await connection.PingAsync(Token);
            Assert.AreEqual(new Version(2, 3), (await connection.ReadInfoAsync(Token)).Firmware);
            CollectionAssert.AreEqual(GetPage(controller, 0), await connection.ReadPageAsync(0, Token));
            Assert.HasCount(3, controller.Requests);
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
