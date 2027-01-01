using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Protocol;
using SmaHo_C_IDE.Protocol.Tests;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>
    /// "Werkzeuge > Schaltplan an Controller übertragen" und das Zurückspielen einer Sicherung gegen die nachgebildete
    /// Steuerung auf dem eigenen Rechner. Nie eine andere Adresse eintragen: Tests dürfen keine echte Steuerung ansprechen.
    /// </summary>
    [STATestClass]
    public sealed class ControllerWriteTests : IDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("smaho-test-").FullName;
        private readonly SynchronizationContext? _previousContext = SynchronizationContext.Current;
        private readonly FakeController _controller = new() { Eeprom = EepromCompiler.Compile(CreateOld()).Image! };
        private readonly byte[] _before;
        private readonly MainWindow _window;
        private readonly List<string> _errors = [];
        private readonly List<string> _notices = [];

        public ControllerWriteTests()
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            _before = [.. _controller.Eeprom];
            _window = new MainWindow
            {
                ShowError = _errors.Add,
                ShowNotice = _notices.Add,
                Ask = _ => MessageBoxResult.No,
                Confirm = question => throw new AssertFailedException($"Unerwartete Frage: {question}"),
                ChooseImageToRestore = () => throw new AssertFailedException("Unerwartete Frage nach der Datei")
            };
            Write.Backups = new ControllerBackupFolder(BackupPath);
            Write.ConnectionOptions = _window.ControllerRead.ConnectionOptions = new ConnectionOptions
            {
                AnswerTimeout = TimeSpan.FromMilliseconds(250),
                SettleTime = TimeSpan.FromMilliseconds(30),
                CommitStartTimeout = TimeSpan.FromMilliseconds(250),
                CommitTimeout = TimeSpan.FromSeconds(5),
                Attempts = 2
            };
            SetPort(_controller.Port);
            Editor.LoadProject(CreateNew());
        }

        public void Dispose()
        {
            Write.Cancel();
            Wait(_controller.DisposeAsync().AsTask());
            SynchronizationContext.SetSynchronizationContext(_previousContext);
            Directory.Delete(_folder, recursive: true);
        }

        private string BackupPath => Path.Combine(_folder, "Sicherungen");

        private SchematicEditor Editor => (SchematicEditor)_window.DataContext;

        private ControllerWriteViewModel Write => _window.ControllerWrite;

        private byte[] Target => EepromCompiler.Compile(Editor.ExportProject()).Image!;

        private string[] Backups => Directory.Exists(BackupPath) ? Directory.GetFiles(BackupPath).Order().ToArray() : [];

        private void SetPort(int port) => Editor.ApplyAppSettings(
            Editor.AppSettings with { Controller = new ControllerSettings { Address = FakeController.Address, Port = port } });

        private int Count(HostCommand command) => _controller.Requests.Count(r => r.Command == (byte)command);

        private static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        private static void Click(MenuItem item) => item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

        private static void WaitUntil(Func<bool> condition)
        {
            var end = DateTime.UtcNow.AddSeconds(30);
            while (!condition())
            {
                Assert.IsTrue(DateTime.UtcNow < end, "Zeitüberschreitung");
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Thread.Sleep(1);
            }
        }

        private static void Wait(Task task)
        {
            WaitUntil(() => task.IsCompleted);
            task.GetAwaiter().GetResult();
        }

        /// <summary>Stimmt der Rückfrage zu und wartet auf das Ergebnis.</summary>
        /// <returns>Text der Rückfrage.</returns>
        private string ConfirmAndFinish(Task writing)
        {
            WaitUntil(() => Write.IsAsking || writing.IsCompleted);
            Assert.IsTrue(Write.IsAsking, Write.Text);
            string question = Write.Text;
            Click(_window.ControllerWritePanel.ConfirmButton);
            Wait(writing);
            return question;
        }

        private string Upload() => ConfirmAndFinish(_window.WriteControllerAsync());

        private static GateDocument Gate(int key, GateType type, int id, ushort? time = null) =>
            new() { Key = key, Type = type, Id = id, X = key * 200, Time1 = time };

        private static NetDocument Wire(int fromGate, int fromPin, int toGate, int toPin) => new()
        {
            Segments =
            [
                new SegmentDocument
                {
                    From = new EndpointDocument { Gate = fromGate, Pin = fromPin },
                    To = new EndpointDocument { Gate = toGate, Pin = toPin }
                }
            ]
        };

        /// <summary>I0 -> NOT -> Q0 mit Namen; B0 und die Namen sollen nach dem Übertragen verschwunden sein.</summary>
        private static ProjectDocument CreateOld() => new()
        {
            IoNames = [new IoNameDocument { Type = GateType.DOut, Id = 9, Name = "Alt" }],
            Pages =
            [
                new PageDocument
                {
                    Title = "Alt",
                    Gates = [Gate(0, GateType.DIn, 0), Gate(1, GateType.Not, 500), Gate(2, GateType.DOut, 0)],
                    Nets = [Wire(0, 0, 1, 0), Wire(1, 1, 2, 0)]
                }
            ]
        };

        /// <summary>I0 -> T-Flipflop -> Q0 und I1 -> Treppenlicht -> Q1, ohne Warnungen.</summary>
        private static ProjectDocument CreateNew() => new()
        {
            IoNames = [new IoNameDocument { Type = GateType.DIn, Id = 0, Name = "Taster" }],
            Pages =
            [
                new PageDocument
                {
                    Title = "Neu",
                    Gates =
                    [
                        Gate(0, GateType.DIn, 0), Gate(1, GateType.TFlipFlop, 0), Gate(2, GateType.DOut, 0),
                        Gate(3, GateType.DIn, 1), Gate(4, GateType.DelayStairLight, 0, 1800), Gate(5, GateType.DOut, 1)
                    ],
                    Nets = [Wire(0, 0, 1, 0), Wire(1, 1, 2, 0), Wire(3, 0, 4, 0), Wire(4, 1, 5, 0)]
                }
            ]
        };

        private void AssertSuccess()
        {
            Assert.IsFalse(Write.IsError, Write.Text);
            StringAssert.Contains(Write.Text, "übertragen und geprüft");
            CollectionAssert.AreEqual(Target, _controller.Eeprom);
            CollectionAssert.AreEqual(Target, _controller.StartedLogic);
            Assert.IsFalse(_controller.IsInConfigMode);
        }

        private void AssertError(params string[] texts)
        {
            Assert.IsTrue(Write.IsError, Write.Text);
            Assert.IsTrue(Write.CanClose);
            Assert.IsFalse(Write.IsWriting);
            foreach (string text in texts)
                StringAssert.Contains(Write.Text, text);
            Assert.IsEmpty(_errors, "Kein Meldungsfenster mitten in der Arbeit");
        }

        private void AssertUntouched()
        {
            CollectionAssert.AreEqual(_before, _controller.Eeprom);
            Assert.AreEqual(0, Count(HostCommand.EnterConfigMode) + Count(HostCommand.WriteEeprom) + Count(HostCommand.Commit));
        }

        [TestMethod]
        public void Uebertraegt_sichert_und_prueft()
        {
            Click(_window.UploadMenuItem);
            Assert.IsTrue(Write.IsRunning);
            Assert.IsTrue(((UIElement)_window.Content).IsEnabled, "Der Schaltplan bleibt bedienbar");
            WaitUntil(() => Write.IsAsking);

            AssertUntouched();
            CollectionAssert.AreEqual(_before, File.ReadAllBytes(Backups.Single()), "Gesichert wird vor der Rückfrage");
            foreach (string text in new[] { FakeController.Address, $"Port {_controller.Port}", "Firmware 2.3", "6 Seiten", "laufende Logik wird ersetzt", Backups[0] })
                StringAssert.Contains(Write.Text, text);

            Click(_window.ControllerWritePanel.ConfirmButton);
            WaitUntil(() => !Write.IsRunning);

            AssertSuccess();
            StringAssert.Contains(Write.Text, Backups[0]);
            StringAssert.Matches(Path.GetFileName(Backups[0]), new(@"^Steuerung \d{4}-\d\d-\d\d \d\d-\d\d-\d\d\.bin$"));
            Assert.AreEqual(1, Count(HostCommand.EnterConfigMode));
            Assert.AreEqual(1, Count(HostCommand.Commit));
            Assert.AreEqual(1, _controller.ConnectionCount);

            Click(_window.ControllerWritePanel.CloseButton);
            Assert.IsFalse(Write.IsVisible);
        }

        /// <summary>Übertragen, lesen und als Schaltplan öffnen ergibt dieselbe Logik.</summary>
        [TestMethod]
        public void Hin_und_Rueckweg_ergeben_dieselbe_Logik()
        {
            byte[] target = Target;
            Upload();
            AssertSuccess();

            Editor.NewProject();
            Wait(_window.ReadControllerAsync());
            Wait(_window.OpenControllerImageAsync());

            Assert.IsEmpty(_errors);
            CollectionAssert.AreEqual(target, Target);
            Assert.AreEqual(6, Editor.ExportProject().Pages.Sum(p => p.Gates.Count));
        }

        [TestMethod]
        public void Bearbeiten_waehrend_der_Uebertragung_aendert_nichts_am_Abbild()
        {
            byte[] target = Target;
            var writing = _window.WriteControllerAsync();
            WaitUntil(() => Write.IsAsking);
            Editor.SelectAll();
            Editor.DeleteSelection();

            ConfirmAndFinish(writing);

            CollectionAssert.AreEqual(target, _controller.Eeprom);
            CollectionAssert.AreNotEqual(target, Target);
        }

        [TestMethod]
        public void Freier_Bereich_bleibt_unangetastet()
        {
            _controller.Eeprom[45 * 128] = 0x12;
            _controller.Eeprom[0x9FFF] = 0x34;

            Upload();

            Assert.IsFalse(Write.IsError, Write.Text);
            Assert.AreEqual(0x12, _controller.Eeprom[45 * 128]);
            Assert.AreEqual(0x34, _controller.Eeprom[0x9FFF]);
        }

        [TestMethod]
        public void Nichts_geaendert_schreibt_und_sichert_nichts()
        {
            Target.CopyTo(_controller.Eeprom, 0);

            Wait(_window.WriteControllerAsync());

            Assert.IsFalse(Write.IsError);
            StringAssert.Contains(Write.Text, "bereits unverändert");
            Assert.AreEqual(0, Count(HostCommand.EnterConfigMode));
            Assert.IsEmpty(Backups);
        }

        [TestMethod]
        public void Fehler_im_Schaltplan_verbindet_nicht()
        {
            Editor.LoadProject(new ProjectDocument
            {
                Pages = [new PageDocument { Title = "Bad", Gates = [Gate(0, GateType.Not, 0)], Nets = [Wire(0, 1, 0, 0)] }]
            });

            Wait(_window.WriteControllerAsync());

            Assert.AreEqual(0, _controller.ConnectionCount);
            Assert.IsFalse(Write.IsVisible);
            Assert.IsTrue(Editor.Check.IsExpanded);
            StringAssert.StartsWith(Editor.StatusText, "Nicht übertragen");
        }

        [TestMethod]
        public void Warnungen_stehen_in_der_Rueckfrage()
        {
            Editor.LoadProject(new ProjectDocument { Pages = [new PageDocument { Title = "Bad", Gates = [Gate(0, GateType.And, 0)] }] });
            StringAssert.Contains(Upload(), "2 Warnungen");
        }

        [TestMethod]
        [DataRow(1, 20)]
        [DataRow(2, 2)]
        public void Alte_Firmware_wird_abgelehnt(int major, int minor)
        {
            _controller.Firmware = ((byte)major, (byte)minor);

            Wait(_window.WriteControllerAsync());

            AssertError($"Firmware {major}.{minor}", "aktuelle Stand der Firmware 2.3", "nichts geschrieben");
            AssertUntouched();
            Assert.AreEqual(0, Count(HostCommand.ReadEeprom));
        }

        /// <summary>Auch frühe Stände von 2.3 benutzen noch das Paketformat ohne CRC-16. Nach dem Ping folgt kein Befehl mehr.</summary>
        [TestMethod]
        public void Firmware_ohne_CRC_wird_am_Ping_erkannt()
        {
            _controller.IsLegacy = true;

            Wait(_window.WriteControllerAsync());

            AssertError("Firmware der Steuerung ist zu alt", "aktuelle Stand der Firmware 2.3", "nichts geschrieben");
            AssertUntouched();
            Assert.IsFalse(Write.CanRetry);
            Assert.AreEqual((byte)HostCommand.Ping, _controller.Requests.Single().Command);
        }

        [TestMethod]
        public void Ohne_Sicherung_wird_nicht_geschrieben()
        {
            File.WriteAllText(BackupPath, "belegt"); // der Ordner lässt sich nicht anlegen
            Wait(_window.WriteControllerAsync());
            AssertError("nicht gesichert", BackupPath, "nichts geschrieben");

            Write.Backups = null;
            Wait(_window.WriteControllerAsync());
            AssertError("nicht gesichert");
            AssertUntouched();

            Write.Backups = new ControllerBackupFolder(Path.Combine(_folder, "Neu"));
            Click(_window.ControllerWritePanel.RetryButton);
            WaitUntil(() => Write.IsAsking);
            Click(_window.ControllerWritePanel.ConfirmButton);
            WaitUntil(() => !Write.IsRunning);
            AssertSuccess();
        }

        [TestMethod]
        public void Abbrechen_bei_der_Rueckfrage_laesst_alles_wie_es_war()
        {
            var writing = _window.WriteControllerAsync();
            WaitUntil(() => Write.IsAsking);
            Click(_window.ControllerWritePanel.CancelButton);
            Wait(writing);

            Assert.IsFalse(Write.IsError);
            StringAssert.Contains(Write.Text, "abgebrochen");
            StringAssert.Contains(Write.Text, "nichts geschrieben");
            AssertUntouched();
        }

        [TestMethod]
        public void Waehrend_des_Schreibens_gibt_es_kein_Abbrechen_und_kein_Schliessen()
        {
            bool isChecked = false;
            _controller.Handler = async (request, _) =>
            {
                if (request.Command == (byte)HostCommand.WriteEeprom && !isChecked)
                {
                    isChecked = true;
                    await _window.Dispatcher.InvokeAsync(() =>
                    {
                        Assert.IsTrue(Write.IsWriting);
                        Assert.IsFalse(Write.CanCancel);
                        Write.Cancel();
                        _window.Close();
                    });
                }

                await _controller.AnswerAsync(request);
            };

            Upload();

            Assert.IsTrue(isChecked);
            StringAssert.Contains(_notices.Single(), "geschrieben");
            AssertSuccess();
        }

        [TestMethod]
        public void Schliessen_vor_dem_Schreiben_bricht_ab()
        {
            var writing = _window.WriteControllerAsync();
            WaitUntil(() => Write.IsAsking);

            _window.Close();
            Wait(writing);

            Assert.IsEmpty(_notices);
            AssertUntouched();
        }

        /// <summary>Nach jeder Stelle, an der es scheitern kann, gelingt ein neuer Versuch, auch im Programmiermodus.</summary>
        [TestMethod]
        [DataRow(1, "bisherige Logik läuft unverändert", DisplayName = "Bei den Namen")]
        [DataRow(4, "Logik in der Steuerung ist unvollständig", DisplayName = "Bei der Logik")]
        public void Verbindungsverlust_beim_Schreiben(int lastWrite, string expected)
        {
            _controller.Handler = (request, _) =>
            {
                if (Count(HostCommand.WriteEeprom) < lastWrite)
                    return _controller.AnswerAsync(request);

                _controller.Disconnect();
                return Task.CompletedTask;
            };

            Upload();

            AssertError("unterbrochen", expected, "noch einmal übertragen", Backups.Single());
            Assert.AreEqual(0, Count(HostCommand.Commit), "Kein Commit mit halbem Inhalt");
            Assert.IsTrue(_controller.IsInConfigMode);

            _controller.Handler = null;
            string question = Retry();
            StringAssert.Contains(question, "noch im Programmiermodus");
            StringAssert.Contains(question, "Firmware 2.3, zuletzt gelesen");
            AssertSuccess();
            Assert.HasCount(2, Backups);
            Assert.AreEqual(1, Backups.Count(b => b.Contains("womöglich unvollständig")));
            CollectionAssert.AreEqual(_before, File.ReadAllBytes(Backups.Single(b => !b.Contains("unvollständig"))));
        }

        private string Retry()
        {
            Assert.IsTrue(Write.CanRetry);
            Click(_window.ControllerWritePanel.RetryButton);
            WaitUntil(() => Write.IsAsking || !Write.IsRunning);
            Assert.IsTrue(Write.IsAsking, Write.Text);
            string question = Write.Text;
            Click(_window.ControllerWritePanel.ConfirmButton);
            WaitUntil(() => !Write.IsRunning);
            return question;
        }

        [TestMethod]
        public void Dauerhafter_Schreibfehler_fuehrt_nicht_zum_Commit()
        {
            _controller.Handler = async (request, _) =>
            {
                if (request.Command == (byte)HostCommand.WriteEeprom && FakeController.GetPage(request) == 6)
                    await _controller.SendAsync(FakeController.Event(ControllerPacket.Text, "EEP WERR"u8.ToArray()));
                await _controller.AnswerAsync(request);
            };

            Upload();

            AssertError("nicht richtig schreiben", "unvollständig", "nicht neu starten");
            Assert.AreEqual(0, Count(HostCommand.Commit));
        }

        [TestMethod]
        public void Neustart_der_Steuerung_mitten_im_Schreiben_wird_fortgesetzt()
        {
            _controller.Handler = (request, _) =>
            {
                if (request.Command == (byte)HostCommand.WriteEeprom && Count(HostCommand.WriteEeprom) == 4)
                    _controller.Restart();
                return _controller.AnswerAsync(request);
            };

            Upload();

            AssertSuccess();
            Assert.AreEqual(2, Count(HostCommand.EnterConfigMode));
        }

        [TestMethod]
        public void Verbindungsverlust_beim_Commit_ist_unklar_und_ein_neuer_Versuch_gelingt()
        {
            _controller.Handler = (request, _) =>
            {
                if (request.Command != (byte)HostCommand.Commit)
                    return _controller.AnswerAsync(request);

                _controller.Disconnect();
                return Task.CompletedTask;
            };

            Upload();

            AssertError("vollständig geschrieben", "unklar");
            CollectionAssert.AreEqual(Target, _controller.Eeprom);
            Assert.IsTrue(_controller.IsInConfigMode);

            // Alles steht schon da, aber der Programmiermodus muss noch enden
            _controller.Handler = null;
            StringAssert.Contains(Retry(), "nur der Programmiermodus");
            AssertSuccess();
            Assert.HasCount(1, Backups);
        }

        [TestMethod]
        [DataRow(HostCommand.EnterConfigMode)]
        [DataRow(HostCommand.Commit)]
        public void Verlorene_Antwort_stoert_nicht(HostCommand command)
        {
            _controller.Handler = (request, _) =>
            {
                byte[] answer = _controller.CreateAnswer(request);
                return request.Command == (byte)command ? Task.CompletedTask : _controller.SendAsync(answer);
            };

            Upload();

            AssertSuccess();
            Assert.AreEqual(1, Count(command));
        }

        [TestMethod]
        public void Im_Programmiermodus_nennt_die_Rueckfrage_die_Mindestversion()
        {
            _controller.IsInConfigMode = true;

            string question = Upload();

            StringAssert.Contains(question, "noch im Programmiermodus");
            StringAssert.Contains(question, "(Firmware 2.3 oder neuer)");
            AssertSuccess();
        }

        [TestMethod]
        public void Nachpruefung_findet_Abweichungen()
        {
            _controller.Handler = (request, _) =>
            {
                byte[] answer = _controller.CreateAnswer(request);
                if (request.Command == (byte)HostCommand.Commit)
                    _controller.Eeprom[0x0300] ^= 0x01;
                return _controller.SendAsync(answer);
            };

            Upload();

            AssertError("Nachprüfung", "1 Seite weicht");
            Assert.IsTrue(Write.CanRetry);
        }

        [TestMethod]
        public void Abbrechen_der_Nachpruefung_sagt_dass_die_neue_Logik_laeuft()
        {
            _controller.Handler = (request, _) =>
                _controller.StartedLogic != null && request.Command == (byte)HostCommand.ReadEeprom ? Task.CompletedTask : _controller.AnswerAsync(request);
            var writing = _window.WriteControllerAsync();
            WaitUntil(() => Write.IsAsking);
            Write.Confirm();
            WaitUntil(() => _controller.StartedLogic != null && Write.CanCancel);

            Write.Cancel();
            Wait(writing);

            Assert.IsFalse(Write.IsError);
            StringAssert.Contains(Write.Text, "die neue Logik läuft");
        }

        [TestMethod]
        public void Lesen_und_Uebertragen_schliessen_sich_aus()
        {
            var writing = _window.WriteControllerAsync();
            WaitUntil(() => Write.IsAsking);
            foreach (var item in new[] { _window.UploadMenuItem, _window.DownloadMenuItem, _window.RestoreMenuItem })
                Assert.IsFalse(item.IsEnabled);
            Wait(_window.ReadControllerAsync());
            Wait(_window.RestoreControllerAsync());
            Assert.AreEqual(1, _controller.ConnectionCount);

            Write.Cancel();
            Wait(writing);
            foreach (var item in new[] { _window.UploadMenuItem, _window.DownloadMenuItem, _window.RestoreMenuItem })
                Assert.IsTrue(item.IsEnabled);

            var reading = _window.ReadControllerAsync();
            Assert.IsFalse(_window.UploadMenuItem.IsEnabled);
            Wait(_window.WriteControllerAsync());
            Assert.IsFalse(Write.IsRunning);
            Wait(reading);
        }

        [TestMethod]
        public void Sicherung_laesst_sich_zurueckspielen()
        {
            Upload();
            string backup = Backups.Single();
            _window.ChooseImageToRestore = () => backup;

            string question = ConfirmAndFinish(_window.RestoreControllerAsync());

            StringAssert.Contains(question, Path.GetFileName(backup));
            Assert.IsFalse(Write.IsError, Write.Text);
            CollectionAssert.AreEqual(_before, _controller.Eeprom);
            CollectionAssert.AreEqual(_before, _controller.StartedLogic);
            Assert.HasCount(2, Backups, "Auch der ersetzte Stand ist gesichert");
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void Alter_Inhalt_wird_nur_nach_Warnung_zurueckgespielt(bool isConfirmed)
        {
            byte[] old = FakeController.CreateRandomImage();
            string path = Path.Combine(_folder, "Alt.bin");
            File.WriteAllBytes(path, old);
            _window.ChooseImageToRestore = () => path;
            var questions = new List<string>();
            _window.Confirm = question =>
            {
                questions.Add(question);
                return isConfirmed;
            };

            var writing = _window.RestoreControllerAsync();
            if (!isConfirmed)
            {
                Wait(writing);
                Assert.AreEqual(0, _controller.ConnectionCount);
            }
            else
            {
                string question = ConfirmAndFinish(writing);
                StringAssert.Contains(question, "Achtung");
                StringAssert.Contains(question, "außerhalb der Bereiche");
                CollectionAssert.AreEqual(old[..(45 * 128)], _controller.Eeprom[..(45 * 128)]);
                CollectionAssert.AreEqual(old[0xA000..], _controller.Eeprom[0xA000..]);
                CollectionAssert.AreEqual(_before[(45 * 128)..0xA000], _controller.Eeprom[(45 * 128)..0xA000]);
            }

            StringAssert.Contains(questions.Single(), "älteren Firmware");
            StringAssert.Contains(questions[0], "unerwartet schalten");
        }

        /// <summary>Der Dekoder nimmt die Schleife an, in der Steuerung blockiert sie die Logik.</summary>
        [TestMethod]
        public void Schwingende_Schleife_in_der_Sicherung_wird_gemeldet()
        {
            byte[] image = Enumerable.Repeat((byte)0xFF, EepromLayout.Size).ToArray();
            new byte[] { 0x00, 0x00, 0x02 }.CopyTo(image, 0x0300); // B0 = NOT auf sich selbst
            string path = Path.Combine(_folder, "Schleife.bin");
            File.WriteAllBytes(path, image);
            _window.ChooseImageToRestore = () => path;
            string? question = null;
            _window.Confirm = q =>
            {
                question = q;
                return false;
            };

            Wait(_window.RestoreControllerAsync());

            StringAssert.Contains(question, "blockieren");
            Assert.AreEqual(0, _controller.ConnectionCount);
        }

        [TestMethod]
        public void Falsche_Datei_wird_nicht_zurueckgespielt()
        {
            string path = Path.Combine(_folder, "Kurz.bin");
            File.WriteAllBytes(path, new byte[100]);
            _window.ChooseImageToRestore = () => path;

            Wait(_window.RestoreControllerAsync());

            Assert.HasCount(1, _errors);
            Assert.AreEqual(0, _controller.ConnectionCount);
        }

        [TestMethod]
        public void Sicherungen_ueberschreiben_sich_nie()
        {
            var folder = new ControllerBackupFolder(BackupPath);
            var time = new DateTime(2027, 1, 2, 3, 4, 5);

            string first = folder.Save(_before, time, isIncomplete: false);
            string second = folder.Save(Target, time, isIncomplete: false);

            Assert.AreNotEqual(first, second);
            CollectionAssert.AreEqual(_before, File.ReadAllBytes(first));
            CollectionAssert.AreEqual(Target, File.ReadAllBytes(second));
            Assert.ThrowsExactly<IOException>(() => new ControllerBackupFolder("relativ").Save(_before, time, false));
        }

        [TestMethod]
        public void Leiste_zeigt_nur_die_passenden_Knoepfe()
        {
            var panel = _window.ControllerWritePanel;
            GetShown(); // wertet die Bindungen aus
            Assert.AreEqual(Visibility.Collapsed, panel.Visibility);

            var writing = _window.WriteControllerAsync();
            CollectionAssert.AreEqual(new[] { "Abbrechen" }, GetShown());
            Assert.AreEqual(Visibility.Visible, panel.WriteProgress.Visibility);
            WaitUntil(() => Write.IsAsking);
            CollectionAssert.AreEqual(new[] { "Jetzt übertragen", "Abbrechen" }, GetShown());
            Assert.AreEqual(Visibility.Collapsed, panel.WriteProgress.Visibility);

            _controller.Handler = (_, _) =>
            {
                _controller.Disconnect();
                return Task.CompletedTask;
            };
            ConfirmAndFinish(writing);
            CollectionAssert.AreEqual(new[] { "Erneut versuchen", "Schließen" }, GetShown());

            _controller.Handler = null;
            Retry();
            AssertSuccess();
            CollectionAssert.AreEqual(new[] { "Schließen" }, GetShown());

            string[] GetShown()
            {
                var content = (FrameworkElement)_window.Content;
                content.Measure(new Size(1200, 800));
                content.Arrange(new Rect(0, 0, 1200, 800));
                content.UpdateLayout();
                return new[] { panel.ConfirmButton, panel.CancelButton, panel.RetryButton, panel.CloseButton }
                    .Where(b => b.ActualWidth > 0 && b.Visibility == Visibility.Visible)
                    .Select(b => (string)b.Content).ToArray();
            }
        }
    }
}
