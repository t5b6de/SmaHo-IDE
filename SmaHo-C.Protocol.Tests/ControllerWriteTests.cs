using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SmaHo_C_IDE.Protocol.Tests
{
    /// <summary>Programmiermodus, Schreiben und Commit gegen eine nachgebildete Steuerung, mit verlorenen Befehlen und Antworten.</summary>
    [TestClass]
    public sealed class ControllerWriteTests
    {
        private static readonly ConnectionOptions Fast = new()
        {
            AnswerTimeout = TimeSpan.FromMilliseconds(300),
            SettleTime = TimeSpan.FromMilliseconds(150),
            PacketGap = TimeSpan.FromMilliseconds(100),
            CommitStartTimeout = TimeSpan.FromMilliseconds(400),
            CommitTimeout = TimeSpan.FromSeconds(20),
            Attempts = 3
        };

        private static readonly byte[] Data = Enumerable.Range(0, 128).Select(i => (byte)(i * 7)).ToArray();

        public TestContext TestContext { get; set; } = null!;

        private CancellationToken Token => TestContext.CancellationTokenSource.Token;

        private Task<ControllerConnection> ConnectAsync(FakeController controller) =>
            ControllerConnection.ConnectAsync(FakeController.Address, controller.Port, Fast, Token);

        private static byte[] GetPage(FakeController controller, int page) => controller.Eeprom.AsSpan(page * 128, 128).ToArray();

        private static int Count(FakeController controller, HostCommand command) => controller.Requests.Count(r => r.Command == (byte)command);

        private static async Task<ControllerError> GetErrorAsync(Func<Task> action) =>
            (await Assert.ThrowsExactlyAsync<ControllerException>(action)).Error;

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Schreibt_Seiten_und_startet_die_Logik_neu()
        {
            await using var controller = new FakeController();
            await using var connection = await ConnectAsync(controller);

            await connection.EnterConfigModeAsync(Token);
            await connection.WritePageAsync(0, Data, Token);
            byte[] format = FakeController.CreateFormatPage(2, 3);
            await connection.WritePageAsync(511, format, Token);
            Assert.IsNull(controller.StartedLogic);
            var result = await connection.CommitAsync(Token);

            Assert.AreEqual(new Version(2, 3), result.Info.Firmware);
            Assert.IsFalse(result.IsFormatRejected);
            CollectionAssert.AreEqual(Data, GetPage(controller, 0));
            CollectionAssert.AreEqual(format, GetPage(controller, 511));
            CollectionAssert.AreEqual(controller.Eeprom, controller.StartedLogic);
            Assert.AreEqual("CC BA BA 0F 05", string.Join(" ", controller.Requests.Select(r => $"{r.Command:X2}")));
            CollectionAssert.AreEqual((byte[])[0x01, 0xFF, .. format, 0x4D], controller.Requests[2].Data);
        }

        /// <summary>Die Ablehnung steht nur in einem Text, abgeschlossen wird trotzdem mit OK.</summary>
        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Abgelehntes_Format_wird_beim_Commit_erkannt()
        {
            await using var controller = new FakeController { IsInConfigMode = true };
            await using var connection = await ConnectAsync(controller);
            await connection.WritePageAsync(511, FakeController.CreateFormatPage(2, 4), Token);

            Assert.IsTrue((await connection.CommitAsync(Token)).IsFormatRejected);
            Assert.IsTrue(controller.StartedLogic!.All(b => b == 0xFF));
        }

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Commit_ohne_Aenderung_beendet_nur_den_Programmiermodus()
        {
            await using var controller = new FakeController();
            await using var connection = await ConnectAsync(controller);

            await connection.EnterConfigModeAsync(Token);
            await connection.CommitAsync(Token);

            Assert.IsFalse(controller.IsInConfigMode);
            Assert.IsNull(controller.StartedLogic);
        }

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Programmiermodus_kann_schon_an_sein()
        {
            await using var controller = new FakeController { IsInConfigMode = true };
            await using var connection = await ConnectAsync(controller);

            Assert.IsNull(await connection.TryReadInfoAsync(Token));
            await connection.EnterConfigModeAsync(Token);

            Assert.IsTrue(controller.IsInConfigMode);
            Assert.AreEqual(1, Count(controller, HostCommand.EnterConfigMode));
        }

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        [DataRow(true, 1, DisplayName = "Antwort verloren")]
        [DataRow(false, 2, DisplayName = "Befehl verloren")]
        public async Task Verlorenes_ENTER_CFG_wird_erkannt(bool isExecuted, int expectedCommands)
        {
            await using var controller = new FakeController();
            controller.Handler = (request, number) =>
            {
                if (number > 1)
                    return controller.AnswerAsync(request);
                if (isExecuted)
                    controller.CreateAnswer(request);
                return Task.CompletedTask;
            };
            await using var connection = await ConnectAsync(controller);

            await connection.EnterConfigModeAsync(Token);

            Assert.IsTrue(controller.IsInConfigMode);
            Assert.AreEqual(expectedCommands, Count(controller, HostCommand.EnterConfigMode));
            await connection.WritePageAsync(3, Data, Token);
        }

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Abgelehntes_ENTER_CFG_ausserhalb_des_Programmiermodus_ist_ein_Fehler()
        {
            await using var controller = new FakeController();
            controller.Handler = (request, _) => request.Command == (byte)HostCommand.EnterConfigMode
                ? controller.SendAsync(FakeController.Status(StatusCode.InvalidCommand))
                : controller.AnswerAsync(request);
            await using var connection = await ConnectAsync(controller);

            Assert.AreEqual(ControllerError.Rejected, await GetErrorAsync(() => connection.EnterConfigModeAsync(Token)));
        }

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Schreiben_ausserhalb_des_Programmiermodus_wird_abgelehnt()
        {
            await using var controller = new FakeController();
            byte[] before = [.. controller.Eeprom];
            await using var connection = await ConnectAsync(controller);

            Assert.AreEqual(ControllerError.Rejected, await GetErrorAsync(() => connection.WritePageAsync(0, Data, Token)));

            CollectionAssert.AreEqual(before, controller.Eeprom);
        }

        public enum Fault
        {
            WrongEcho,
            WriteErrorWithMatchingEcho,
            DamagedBeforePacking,
            DamagedOnTheWay,
            DamagedEcho,
            LostAnswer
        }

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        [DataRow(Fault.WrongEcho, ControllerError.WriteFailed)]
        [DataRow(Fault.WriteErrorWithMatchingEcho, ControllerError.WriteFailed)]
        [DataRow(Fault.DamagedBeforePacking, ControllerError.WrongChecksum)]
        [DataRow(Fault.DamagedOnTheWay, ControllerError.NoAnswer)]
        [DataRow(Fault.DamagedEcho, ControllerError.NoAnswer)]
        [DataRow(Fault.LostAnswer, ControllerError.NoAnswer)]
        public async Task Fehler_beim_Schreiben_werden_wiederholt_und_dann_gemeldet(Fault fault, ControllerError expected)
        {
            await using var controller = new FakeController { IsInConfigMode = true };
            int faults = 1;
            if (fault == Fault.DamagedOnTheWay)
            {
                controller.DamageCommand = (bytes, number) =>
                {
                    if (number <= faults)
                        bytes[50] ^= 0x10;
                    return bytes;
                };
            }

            controller.Handler = (request, number) =>
            {
                if (number > faults || fault == Fault.DamagedOnTheWay)
                    return controller.AnswerAsync(request);

                switch (fault)
                {
                    case Fault.WrongEcho:
                        controller.CreateAnswer(request);
                        controller.Eeprom[3 * 128] ^= 0x01;
                        return controller.SendAsync([.. controller.EepromData(3), .. FakeController.Status(StatusCode.Ok)]);
                    case Fault.WriteErrorWithMatchingEcho:
                        return controller.SendAsync(
                            [.. FakeController.Event(ControllerPacket.Text, "EEP WERR"u8.ToArray()), .. controller.CreateAnswer(request)]);
                    case Fault.DamagedBeforePacking:
                        byte[] data = [.. request.Data];
                        data[50] ^= 0x10;
                        return controller.SendAsync(controller.CreateAnswer(new Packet(request.Command, data)));
                    case Fault.DamagedEcho:
                        byte[] answer = controller.CreateAnswer(request);
                        answer[50] ^= 0x10;
                        return controller.SendAsync(answer);
                    default:
                        return Task.CompletedTask;
                }
            };
            await using var connection = await ConnectAsync(controller);

            await connection.WritePageAsync(3, Data, Token);
            CollectionAssert.AreEqual(Data, GetPage(controller, 3));
            Assert.AreEqual(2, controller.ReceivedCount);

            faults = int.MaxValue;
            Assert.AreEqual(expected, await GetErrorAsync(() => connection.WritePageAsync(3, Data, Token)));
            Assert.AreEqual(5, controller.ReceivedCount);
        }

        /// <summary>Nur die Antwort ist beschädigt: Der Befehl hat schon gewirkt und darf nicht noch einmal gesendet werden.</summary>
        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Beschaedigte_Antwort_auf_ENTER_CFG_und_CFG_COMMIT_fuehrt_nicht_zur_Wiederholung()
        {
            await using var controller = new FakeController();
            controller.Handler = (request, _) =>
            {
                byte[] answer = controller.CreateAnswer(request);
                if (request.Command is (byte)HostCommand.EnterConfigMode or (byte)HostCommand.Commit)
                    answer[^1] ^= 0x01;
                return controller.SendAsync(answer);
            };
            await using var connection = await ConnectAsync(controller);

            await connection.EnterConfigModeAsync(Token);
            await connection.WritePageAsync(0, Data, Token);
            await connection.CommitAsync(Token);

            Assert.AreEqual(1, Count(controller, HostCommand.EnterConfigMode));
            Assert.AreEqual(1, Count(controller, HostCommand.Commit));
            Assert.IsNotNull(controller.StartedLogic);
        }

        /// <summary>Die Firmware antwortet während des Neustarts der Logik nicht, aber sie meldet dessen Beginn.</summary>
        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Langes_Commit_wird_abgewartet()
        {
            await using var controller = new FakeController { IsInConfigMode = true };
            await using var connection = await ConnectAsync(controller);
            await connection.WritePageAsync(0, Data, Token);
            controller.Handler = async (request, _) =>
            {
                byte[] answer = controller.CreateAnswer(request);
                await controller.SendAsync(answer[..^6]);
                if (request.Command == (byte)HostCommand.Commit)
                    await Task.Delay(1500);
                await controller.SendAsync(answer[^6..]);
            };

            await connection.CommitAsync(Token);

            Assert.AreEqual(1, Count(controller, HostCommand.Commit));
            Assert.AreEqual(1, Count(controller, HostCommand.InfoRequest));
        }

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        [DataRow(true, 1, DisplayName = "Antwort verloren: nicht wiederholen")]
        [DataRow(false, 2, DisplayName = "Befehl verloren: wiederholen")]
        public async Task Verlorenes_CFG_COMMIT_wird_erkannt(bool isExecuted, int expectedCommands)
        {
            await using var controller = new FakeController { IsInConfigMode = true };
            await using var connection = await ConnectAsync(controller);
            await connection.WritePageAsync(0, Data, Token);
            controller.Handler = (request, _) =>
            {
                if (request.Command != (byte)HostCommand.Commit || Count(controller, HostCommand.Commit) > 1)
                    return controller.AnswerAsync(request);
                if (isExecuted)
                    controller.CreateAnswer(request);
                return Task.CompletedTask;
            };

            await connection.CommitAsync(Token);

            Assert.AreEqual(expectedCommands, Count(controller, HostCommand.Commit));
            Assert.IsNotNull(controller.StartedLogic);
            Assert.IsFalse(controller.IsInConfigMode);
        }

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Getrennte_Verbindung_beim_Commit_wird_gemeldet_ohne_es_zu_wiederholen()
        {
            await using var controller = new FakeController { IsInConfigMode = true };
            controller.Handler = (_, _) =>
            {
                controller.Disconnect();
                return Task.CompletedTask;
            };
            await using var connection = await ConnectAsync(controller);

            Assert.AreEqual(ControllerError.ConnectionLost, await GetErrorAsync(() => connection.CommitAsync(Token)));
            Assert.HasCount(1, controller.Requests);
        }

        [TestMethod]
        [Timeout(60000, CooperativeCancellation = true)]
        public async Task Falsche_Seiten_und_Groessen_werden_nicht_gesendet()
        {
            await using var controller = new FakeController { IsInConfigMode = true };
            await using var connection = await ConnectAsync(controller);

            await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => connection.WritePageAsync(512, Data, Token));
            await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => connection.WritePageAsync(-1, Data, Token));
            await Assert.ThrowsExactlyAsync<ArgumentException>(() => connection.WritePageAsync(0, new byte[127], Token));

            Assert.IsEmpty(controller.Requests);
        }
    }
}
