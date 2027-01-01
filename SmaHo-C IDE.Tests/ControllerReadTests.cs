using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Protocol;
using SmaHo_C_IDE.Protocol.Tests;
using SmaHo_C_IDE.Services;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>
    /// "Werkzeuge > Schaltplan von Controller lesen" gegen die nachgebildete Steuerung auf dem eigenen Rechner. Nie eine
    /// andere Adresse eintragen: Tests dürfen keine echte Steuerung ansprechen.
    /// </summary>
    [STATestClass]
    public sealed class ControllerReadTests : IDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("smaho-test-").FullName;
        private readonly SynchronizationContext? _previousContext = SynchronizationContext.Current;
        private readonly FakeController _controller = new() { Eeprom = CreateImage() };
        private readonly MainWindow _window;
        private readonly List<string> _questions = [];
        private readonly List<string> _errors = [];
        private readonly List<string> _notices = [];
        private MessageBoxResult _answer = MessageBoxResult.No;

        public ControllerReadTests()
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            _window = new MainWindow
            {
                ShowError = _errors.Add,
                ShowNotice = _notices.Add,
                Ask = question =>
                {
                    _questions.Add(question);
                    return _answer;
                },
                Confirm = question => throw new AssertFailedException($"Unerwartete Frage: {question}"),
                ChooseImageToSave = (_, _) => throw new AssertFailedException("Unerwartete Frage nach der Datei")
            };
            Read.ConnectionOptions = new ConnectionOptions
            {
                AnswerTimeout = TimeSpan.FromMilliseconds(300),
                SettleTime = TimeSpan.FromMilliseconds(50),
                Attempts = 2
            };
            SetAddress(FakeController.Address, _controller.Port);
        }

        public void Dispose()
        {
            Read.Cancel();
            Wait(_controller.DisposeAsync().AsTask());
            SynchronizationContext.SetSynchronizationContext(_previousContext);
            Directory.Delete(_folder, recursive: true);
        }

        private SchematicEditor Editor => (SchematicEditor)_window.DataContext;

        private ViewModels.ControllerReadViewModel Read => _window.ControllerRead;

        private string Text => ProjectSerializer.Serialize(Editor.ExportProject());

        private void SetAddress(string address, int port) =>
            Editor.ApplyAppSettings(Editor.AppSettings with { Controller = new ControllerSettings { Address = address, Port = port } });

        private static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        private static void WaitUntil(Func<bool> condition)
        {
            var end = DateTime.UtcNow.AddSeconds(30);
            while (!condition())
            {
                Assert.IsTrue(DateTime.UtcNow < end, "Zeitüberschreitung");
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Thread.Sleep(2);
            }
        }

        private static void Wait(Task task)
        {
            WaitUntil(() => task.IsCompleted);
            task.GetAwaiter().GetResult();
        }

        private void ReadAll() => Wait(_window.ReadControllerAsync());

        /// <summary>I0 "Taster" -> Q0.</summary>
        private static byte[] CreateImage()
        {
            var project = new ProjectDocument
            {
                IoNames = [new IoNameDocument { Type = GateType.DIn, Id = 0, Name = "Taster" }],
                Pages =
                [
                    new PageDocument
                    {
                        Title = "Bad",
                        Gates = [new GateDocument { Key = 0, Type = GateType.DIn, Id = 0 }, new GateDocument { Key = 1, Type = GateType.DOut, Id = 0, X = 200 }],
                        Nets =
                        [
                            new NetDocument
                            {
                                Segments = [new SegmentDocument { From = new EndpointDocument { Gate = 0, Pin = 0 }, To = new EndpointDocument { Gate = 1, Pin = 0 } }]
                            }
                        ]
                    }
                ]
            };
            return EepromCompiler.Compile(project).Image!;
        }

        [TestMethod]
        public void Bibliothek_und_Abbild_haben_dieselbe_Groesse()
        {
            Assert.AreEqual(EepromLayout.PageSize, ControllerConnection.PageSize);
            Assert.AreEqual(EepromLayout.Size, ControllerConnection.PageSize * ControllerConnection.PageCount);
        }

        /// <summary>Beide Bibliotheken rechnen die CRC-16 selbst, sie kennen einander nicht.</summary>
        [TestMethod]
        [DataRow((byte)0xFF)]
        [DataRow((byte)0x5A)]
        public void Bibliothek_und_Abbild_haben_dieselbe_CRC(byte reserved)
        {
            FakeController.CreateFormatPage(2, 3, reserved).CopyTo(_controller.Eeprom, 0xFF80);
            Assert.AreEqual(EepromFormatKind.Valid, EepromFormat.Read(_controller.Eeprom).Kind);
        }

        [TestMethod]
        public void Gelesenes_Abbild_laesst_sich_speichern_und_oeffnen()
        {
            string before = Text;

            _window.DownloadMenuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.IsTrue(Read.IsReading);
            Assert.IsTrue(Read.IsVisible);
            Assert.IsTrue(((UIElement)_window.Content).IsEnabled, "Der Schaltplan bleibt bedienbar");
            WaitUntil(() => !Read.IsReading);

            Assert.IsFalse(Read.IsError, Read.Text);
            Assert.AreEqual(512, Read.PagesRead);
            StringAssert.Contains(Read.Text, "Firmware 2.3");
            StringAssert.Contains(Read.Text, "Format 2.3");
            Assert.AreEqual(before, Text, "Nur der Benutzer öffnet das Abbild");
            CollectionAssert.AreEquivalent(new byte[] { 0x01, 0x05, 0x0A }, _controller.Requests.Select(r => r.Command).Distinct().ToArray());

            string path = Path.Combine(_folder, "Sicherung.bin");
            _window.ChooseImageToSave = (name, folder) =>
            {
                StringAssert.Matches(name, new(@"^Steuerung \d{4}-\d\d-\d\d \d\d-\d\d\.bin$"));
                Assert.IsNull(folder);
                return path;
            };
            Click(_window.ControllerPanel.SaveButton);
            CollectionAssert.AreEqual(_controller.Eeprom, File.ReadAllBytes(path));
            StringAssert.Contains(Editor.StatusText, "Sicherung.bin");

            Wait(_window.OpenControllerImageAsync());
            Assert.IsEmpty(_errors);
            CollectionAssert.AreEqual(_controller.Eeprom, EepromCompiler.Compile(Editor.ExportProject()).Image);
            StringAssert.StartsWith(Editor.WindowTitle, "Steuerung ");
            Assert.IsNull(Editor.ProjectPath);
            Assert.IsTrue(Editor.IsModified);
            StringAssert.Contains(_notices.Single(), "automatisch neu angeordnet");

            Click(_window.ControllerPanel.CloseButton);
            Assert.IsFalse(Read.IsVisible);
            Assert.IsNull(Read.Image);
            Assert.AreEqual(1, _controller.ConnectionCount);
        }

        [TestMethod]
        [DataRow(MessageBoxResult.Cancel, false)]
        [DataRow(MessageBoxResult.No, true)]
        public void Oeffnen_fragt_nach_ungespeicherten_Aenderungen(MessageBoxResult answer, bool isOpened)
        {
            ReadAll();
            Editor.AddPage();
            string before = Text;
            _answer = answer;

            Wait(_window.OpenControllerImageAsync());

            Assert.HasCount(1, _questions);
            Assert.AreEqual(isOpened, before != Text);
            Assert.IsTrue(Read.HasImage);
        }

        [TestMethod]
        public void Programmstart_und_Einstellungen_stellen_keine_Verbindung_her()
        {
            var store = new AppSettingsStore(Path.Combine(_folder, "settings.json"));
            store.Save(Editor.AppSettings);
            var window = new MainWindow(store);
            window.ShowSettingsDialog = _ => true;
            window.SettingsMenuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Wait(window.StartAsync());
            Wait(Task.Delay(100));

            Assert.AreEqual(0, _controller.ConnectionCount);
            Assert.IsFalse(window.ControllerRead.IsVisible);
        }

        [TestMethod]
        [DataRow(false, false)]
        [DataRow(true, false)]
        [DataRow(true, true)]
        public void Ohne_Adresse_fuehrt_eine_Frage_in_die_Einstellungen(bool opensSettings, bool entersAddress)
        {
            SetAddress(string.Empty, 8234);
            int shown = 0;
            _window.Confirm = question =>
            {
                StringAssert.Contains(question, "Adresse");
                return opensSettings;
            };
            _window.ShowSettingsDialog = dialog =>
            {
                shown++;
                dialog.App.ControllerAddress = FakeController.Address;
                dialog.App.ControllerPort = _controller.Port.ToString();
                return entersAddress;
            };

            ReadAll();

            Assert.AreEqual(opensSettings ? 1 : 0, shown);
            Assert.AreEqual(entersAddress, Read.HasImage);
            Assert.AreEqual(entersAddress, Read.IsVisible);
            Assert.AreEqual(entersAddress ? 1 : 0, _controller.ConnectionCount);
        }

        [TestMethod]
        [DataRow(1, 20)]
        [DataRow(2, 2)]
        public void Alte_Firmware_wird_abgelehnt_ohne_zu_lesen(int major, int minor)
        {
            _controller.Firmware = ((byte)major, (byte)minor);

            ReadAll();

            AssertError($"Firmware {major}.{minor}", "aktuelle Stand der Firmware 2.3", "nichts gelesen");
            Assert.IsFalse(_controller.Requests.Any(r => r.Command == 0x0A));
        }

        /// <summary>Auch frühe Stände von 2.3 benutzen noch das Paketformat ohne CRC-16. Nach dem Ping folgt kein Befehl mehr.</summary>
        [TestMethod]
        public void Firmware_ohne_CRC_wird_am_Ping_erkannt()
        {
            _controller.IsLegacy = true;

            Wait(_window.ReadControllerAsync());

            AssertError("Firmware der Steuerung ist zu alt", "aktuelle Stand der Firmware 2.3");
            Assert.AreEqual((byte)HostCommand.Ping, _controller.Requests.Single().Command);
        }

        private void AssertError(params string[] texts)
        {
            Assert.IsTrue(Read.IsError, Read.Text);
            Assert.IsTrue(Read.IsVisible);
            Assert.IsTrue(Read.CanStart);
            Assert.IsFalse(Read.HasImage);
            foreach (string text in texts)
                StringAssert.Contains(Read.Text, text);
            Assert.IsEmpty(_errors, "Kein Meldungsfenster mitten in der Arbeit");
        }

        [TestMethod]
        public void Programmiermodus_wird_erklaert()
        {
            _controller.IsInConfigMode = true;
            ReadAll();
            AssertError("Programmiermodus");
        }

        [TestMethod]
        public void Fehlende_Antwort_nennt_ioBroker()
        {
            _controller.Handler = (_, _) => Task.CompletedTask;
            ReadAll();
            AssertError("antwortet nicht", "ioBroker");
        }

        [TestMethod]
        public void Nicht_erreichbar_nennt_Adresse_und_Port()
        {
            SetAddress(FakeController.Address, 1); // dort hört auf einem normalen Rechner nichts zu
            Read.ConnectionOptions = Read.ConnectionOptions with { ConnectTimeout = TimeSpan.FromSeconds(20) };
            ReadAll();
            AssertError("nicht erreichbar", FakeController.Address, "Port 1 ");
        }

        [TestMethod]
        public void Getrennte_Verbindung_nennt_die_gelesenen_Seiten()
        {
            _controller.Handler = (request, number) =>
            {
                if (number <= 12) // PING, INFO_REQ und 10 Seiten
                    return _controller.AnswerAsync(request);

                _controller.Disconnect();
                return Task.CompletedTask;
            };

            ReadAll();

            AssertError("10 von 512 Seiten", "unterbrochen");
        }

        [TestMethod]
        [DataRow(false, "antwortet nicht", "gestörte Leitung", DisplayName = "Paket beschädigt")]
        [DataRow(true, "Prüfsumme der EEPROM-Seite", "in der Steuerung", DisplayName = "Nur die CRC-8 der Seite falsch")]
        public void Falsche_Pruefsumme_ergibt_kein_Abbild(bool hasValidPacket, string expected, string expectedCause)
        {
            _controller.Handler = (request, number) =>
            {
                byte[] answer = _controller.CreateAnswer(request);
                if (number > 5)
                {
                    answer[20] ^= 0x10;
                    if (hasValidPacket)
                        answer = [.. new Packet(answer[2], answer[3..134]).ToBytes(), .. answer[136..]];
                }

                return _controller.SendAsync(answer);
            };
            ReadAll();
            AssertError("3 von 512 Seiten", expected, expectedCause);
        }

        [TestMethod]
        public void Abbrechen_beendet_das_Lesen_und_ein_neuer_Versuch_gelingt()
        {
            _controller.Handler = (request, number) => number < 20 ? _controller.AnswerAsync(request) : Task.CompletedTask;
            var reading = _window.ReadControllerAsync();
            WaitUntil(() => Read.PagesRead > 0);
            Wait(_window.ReadControllerAsync()); // ein zweiter Aufruf tut nichts
            Assert.IsTrue(Read.IsReading);

            Click(_window.ControllerPanel.CancelButton);
            Wait(reading);

            Assert.IsFalse(Read.IsError);
            Assert.IsFalse(Read.HasImage);
            StringAssert.Contains(Read.Text, "abgebrochen");
            Assert.AreEqual(1, _controller.ConnectionCount);

            _controller.Handler = null;
            ReadAll();
            Assert.IsTrue(Read.HasImage);
            Assert.AreEqual(512, Read.PagesRead);
        }

        [TestMethod]
        public void Schliessen_des_Fensters_bricht_das_Lesen_ab()
        {
            _controller.Handler = (request, number) => number < 20 ? _controller.AnswerAsync(request) : Task.CompletedTask;
            var reading = _window.ReadControllerAsync();
            WaitUntil(() => Read.PagesRead > 0);

            Editor.AddPage();
            _answer = MessageBoxResult.Cancel;
            _window.Close();
            Assert.IsTrue(Read.IsReading, "Das Fenster blieb offen");

            _answer = MessageBoxResult.No;
            _window.Close();
            Wait(reading);
            Assert.IsFalse(Read.HasImage);
        }

        [TestMethod]
        public void Leeres_EEPROM_ist_gueltig()
        {
            Array.Fill(_controller.Eeprom, (byte)0xFF);

            ReadAll();
            Assert.IsFalse(Read.IsError);
            StringAssert.Contains(Read.Text, "leer");

            Wait(_window.OpenControllerImageAsync());
            Assert.IsEmpty(_errors);
            StringAssert.Contains(_notices.Single(), "keine Schaltung");
        }

        /// <summary>Firmware schon aktualisiert, im EEPROM steht aber noch der Inhalt einer alten Version.</summary>
        [TestMethod]
        public void Alter_Inhalt_wird_erklaert_und_laesst_sich_trotzdem_speichern()
        {
            FakeController.CreateRandomImage().CopyTo(_controller.Eeprom, 0);
            string before = Text;
            _window.Confirm = question => question.StartsWith("Achtung");
            ReadAll();
            Assert.IsFalse(Read.IsError);
            StringAssert.Contains(Read.Text, "Formatseite ist ungültig");

            Wait(_window.OpenControllerImageAsync());

            StringAssert.Contains(_errors.Single(), "Flashen");
            StringAssert.Contains(_errors[0], "vor Version 2.2");
            Assert.AreEqual(before, Text);
            string path = Path.Combine(_folder, "Alt.bin");
            _window.ChooseImageToSave = (_, _) => path;
            Click(_window.ControllerPanel.SaveButton);
            CollectionAssert.AreEqual(_controller.Eeprom, File.ReadAllBytes(path));
        }

        [TestMethod]
        public void Unbekanntes_Format_laesst_sich_speichern_aber_nicht_oeffnen()
        {
            FakeController.CreateFormatPage(3, 0).CopyTo(_controller.Eeprom, 0xFF80);
            string before = Text;
            ReadAll();
            Assert.IsFalse(Read.IsError);
            StringAssert.Contains(Read.Text, "Format 3.0");

            Wait(_window.OpenControllerImageAsync());

            StringAssert.Contains(_errors.Single(), "Format 3.0");
            StringAssert.Contains(_errors[0], "als Sicherung speichern");
            Assert.IsFalse(_errors[0].Contains("Flashen"));
            Assert.AreEqual(before, Text);
            string path = Path.Combine(_folder, "Fremd.bin");
            _window.ChooseImageToSave = (_, _) => path;
            Click(_window.ControllerPanel.SaveButton);
            CollectionAssert.AreEqual(_controller.Eeprom, File.ReadAllBytes(path));
        }

        [TestMethod]
        public void Weggelassene_Teile_weisen_auf_moeglichen_alten_Inhalt_hin()
        {
            _controller.Eeprom[0x0301] = 0xFC; // Ziel an einem leeren Platz

            ReadAll();
            Wait(_window.OpenControllerImageAsync());

            Assert.IsEmpty(_errors);
            StringAssert.Contains(_notices.Single(), "B0");
            StringAssert.Contains(_notices[0], "genau prüfen");
        }

        [TestMethod]
        public void Gescheitertes_Speichern_behaelt_das_Abbild()
        {
            ReadAll();
            _window.ChooseImageToSave = (_, _) => Path.Combine(_folder, "Haus.smaho");

            Click(_window.ControllerPanel.SaveButton);

            Assert.HasCount(1, _errors);
            Assert.IsTrue(Read.HasImage);
            Assert.IsEmpty(Directory.GetFiles(_folder));
        }

        [TestMethod]
        public void Leiste_zeigt_nur_die_passenden_Knoepfe()
        {
            var panel = _window.ControllerPanel;
            GetShown(); // wertet die Bindungen aus
            Assert.AreEqual(Visibility.Collapsed, panel.Visibility);
            _controller.Handler = (request, number) => number < 20 ? _controller.AnswerAsync(request) : Task.CompletedTask;

            var reading = _window.ReadControllerAsync();
            WaitUntil(() => Read.PagesRead > 0);
            CollectionAssert.AreEqual(new[] { "Abbrechen" }, GetShown());
            Assert.IsFalse(_window.DownloadMenuItem.IsEnabled);
            Assert.AreEqual(Read.PagesRead, panel.ReadProgress.Value);
            Assert.AreEqual(512, panel.ReadProgress.Maximum);
            Read.Cancel();
            Wait(reading);
            CollectionAssert.AreEqual(new[] { "Schließen" }, GetShown());
            Assert.IsTrue(_window.DownloadMenuItem.IsEnabled);

            _controller.Handler = null;
            ReadAll();
            CollectionAssert.AreEqual(new[] { "Abbild speichern...", "Als Schaltplan öffnen", "Schließen" }, GetShown());

            string[] GetShown()
            {
                var content = (FrameworkElement)_window.Content;
                content.Measure(new Size(1200, 800));
                content.Arrange(new Rect(0, 0, 1200, 800));
                content.UpdateLayout();
                return new[] { panel.CancelButton, panel.SaveButton, panel.OpenButton, panel.CloseButton }
                    .Where(b => b.ActualWidth > 0 && ((FrameworkElement)b.Parent).Visibility == Visibility.Visible && b.Visibility == Visibility.Visible)
                    .Select(b => (string)b.Content).ToArray();
            }
        }
    }
}
