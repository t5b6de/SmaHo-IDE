using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Protocol.Tests;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.Views.Controls;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>"Datei > Importieren (EEPROM-Abbild)..." über das Hauptfenster, ohne es anzuzeigen.</summary>
    [STATestClass]
    public sealed class ImportImageTests : IDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("smaho-test-").FullName;
        private readonly SynchronizationContext? _previousContext = SynchronizationContext.Current;
        private readonly BackupSession _session;
        private readonly MainWindow _window;
        private readonly List<string> _questions = [];
        private readonly List<string> _errors = [];
        private readonly List<string> _notices = [];
        private readonly List<(string Name, string? Folder)> _saveSuggestions = [];
        private MessageBoxResult _answer = MessageBoxResult.No;
        private string? _source;
        private string? _saveTarget;

        public ImportImageTests()
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            _source = Path.Combine(_folder, "Haus 1.2.bin");
            _session = new BackupSession(Path.Combine(_folder, "Sicherungen"));
            _window = new MainWindow(null, null, editor => new AutoBackup(editor, _session, false), new RecentProjectsStore(Path.Combine(_folder, "recent.json")))
            {
                ChooseImageToOpen = () => _source,
                ShowError = _errors.Add,
                ShowNotice = _notices.Add,
                Ask = question =>
                {
                    _questions.Add(question);
                    return _answer;
                },
                ChooseFileToSave = (name, folder) =>
                {
                    _saveSuggestions.Add((name, folder));
                    return _saveTarget;
                },
                Confirm = question => throw new AssertFailedException($"Unerwartete Frage: {question}")
            };
        }

        public void Dispose()
        {
            SynchronizationContext.SetSynchronizationContext(_previousContext);
            _session.Dispose();
            Directory.Delete(_folder, recursive: true);
        }

        private SchematicEditor Editor => (SchematicEditor)_window.DataContext;

        private string Text => ProjectSerializer.Serialize(Editor.ExportProject());

        private IReadOnlyList<string> RecentProjects => new RecentProjectsStore(Path.Combine(_folder, "recent.json")).Load();

        private void Import() => Wait(_window.ImportImageAsync());

        private static void Wait(Task task)
        {
            var end = DateTime.UtcNow.AddSeconds(60);
            while (!task.IsCompleted)
            {
                Assert.IsTrue(DateTime.UtcNow < end, "Zeitüberschreitung");
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Thread.Sleep(5);
            }

            task.GetAwaiter().GetResult();
        }

        /// <summary>I0 "Taster" -> Treppenlicht 3 min -> Q0 und Q1.</summary>
        private byte[] WriteImage(Action<byte[]>? change = null)
        {
            var project = new ProjectDocument
            {
                IoNames = [new IoNameDocument { Type = GateType.DIn, Id = 0, Name = "Taster" }],
                Pages =
                [
                    new PageDocument
                    {
                        Title = "Bad",
                        Gates =
                        [
                            new GateDocument { Key = 0, Type = GateType.DIn, Id = 0 },
                            new GateDocument { Key = 1, Type = GateType.DelayStairLight, Id = 0, Time1 = 1800 },
                            new GateDocument { Key = 2, Type = GateType.DOut, Id = 0 },
                            new GateDocument { Key = 3, Type = GateType.DOut, Id = 1 }
                        ],
                        Nets = [Wire((0, 0), (1, 0)), Wire((1, 1), (2, 0), (3, 0))]
                    }
                ]
            };
            byte[] image = EepromCompiler.Compile(project).Image!;
            change?.Invoke(image);
            File.WriteAllBytes(_source!, image);
            return image;
        }

        private static NetDocument Wire(params (int Gate, int Pin)[] pins) => new()
        {
            Junctions = [new JunctionDocument { Key = 0 }],
            Segments = pins.Select(p => new SegmentDocument
            {
                From = new EndpointDocument { Gate = p.Gate, Pin = p.Pin },
                To = new EndpointDocument { Junction = 0 }
            }).ToList()
        };

        private void Modify()
        {
            var header = (PageTabHeader)((TabItem)_window.PagesTabControl.Items[0]!).Header;
            header.BeginEdit();
            header.TitleBox.Text = "geändert";
            header.FinishEdit();
        }

        [TestMethod]
        public void Importiert_als_neues_ungespeichertes_Projekt()
        {
            byte[] image = WriteImage();
            Editor.ApplyAppSettings(Editor.AppSettings with { NewProject = new ProjectSettings { GridStepMillimeters = 5 } });

            Import();

            CollectionAssert.AreEqual(image, EepromCompiler.Compile(Editor.ExportProject()).Image);
            Assert.IsEmpty(_questions);
            Assert.IsEmpty(_errors);
            Assert.IsNull(Editor.ProjectPath);
            Assert.IsNull(Editor.TargetPath);
            Assert.IsTrue(Editor.IsModified);
            Assert.IsFalse(Editor.CanUndo);
            Assert.AreEqual("Haus 1.2* – SmaHo IDE", Editor.WindowTitle);
            Assert.AreEqual(5.0, Editor.ProjectSettings.GridStepMillimeters);
            Assert.IsEmpty(RecentProjects);
            StringAssert.Contains(Editor.StatusText, "Haus 1.2.bin");
            Assert.IsTrue(((UIElement)_window.Content).IsEnabled);

            string notice = _notices.Single();
            foreach (string lost in new[] { "Anordnung", "Texte", "Rahmen", "Signal-Flaggen", "unbenutzte Ein-/Ausgänge" })
                StringAssert.Contains(notice, lost);
            Assert.IsFalse(notice.Contains("weggelassen"));
        }

        [TestMethod]
        public void Speichern_fragt_nach_dem_Ziel_und_laesst_das_Abbild_unberuehrt()
        {
            byte[] image = WriteImage();
            Import();
            var save = _window.FileMenu.Items.OfType<MenuItem>().Single(i => i.Header as string == "Projekt speichern");

            _saveTarget = _source;
            save.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

            Assert.AreEqual(("Haus 1.2", null), _saveSuggestions.Single());
            StringAssert.Contains(_errors.Single(), ".bin");
            CollectionAssert.AreEqual(image, File.ReadAllBytes(_source!));
            Assert.IsTrue(Editor.IsModified);

            _saveTarget = Path.Combine(_folder, "Haus.smaho");
            save.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

            Assert.AreEqual(_saveTarget, Editor.ProjectPath);
            Assert.IsFalse(Editor.IsModified);
            CollectionAssert.AreEqual(new[] { _saveTarget }, RecentProjects.ToList());
            CollectionAssert.AreEqual(image, File.ReadAllBytes(_source!));
        }

        [TestMethod]
        [DataRow(MessageBoxResult.Cancel, false)]
        [DataRow(MessageBoxResult.No, true)]
        [DataRow(MessageBoxResult.Yes, false)] // Speichern-Dialog abgebrochen
        public void Ungespeicherte_Aenderungen_fragen_vorher_nach(MessageBoxResult answer, bool isImported)
        {
            WriteImage();
            Modify();
            string before = Text;
            _answer = answer;
            if (!isImported)
                _window.ChooseImageToOpen = () => throw new AssertFailedException("Unerwartete Frage nach der Datei");

            Import();

            Assert.HasCount(1, _questions);
            Assert.AreEqual(isImported, before != Text);
        }

        [TestMethod]
        public void Abbruch_im_Dateidialog_aendert_nichts()
        {
            _source = null;
            string before = Text;

            Import();

            Assert.AreEqual(before, Text);
            Assert.IsEmpty(_notices);
        }

        [TestMethod]
        public void Fehler_im_Abbild_lassen_das_Projekt_unveraendert_und_nennen_die_Stellen()
        {
            WriteImage(image =>
            {
                for (int id = 0; id < 15; id++)
                    image[0x0300 + (3 * id) + 2] = 99;
            });
            Modify();
            string before = Text;

            Import();

            Assert.AreEqual(before, Text);
            Assert.IsTrue(Editor.CanUndo);
            Assert.IsTrue(((UIElement)_window.Content).IsEnabled);
            Assert.IsEmpty(_notices);
            string error = _errors.Single();
            StringAssert.Contains(error, "Projekt bleibt unverändert");
            StringAssert.Contains(error, "B0:");
            StringAssert.Contains(error, "und weitere");
            StringAssert.Contains(error, "2.2");
        }

        /// <summary>Macht aus einem Abbild eins im Format 2.2, mit den Namen von Q252 bis Q255 in der letzten Seite.</summary>
        private static void MakeLegacy(byte[] image)
        {
            image.AsSpan(0x9F80, 128).CopyTo(image.AsSpan(0xFF80));
            image.AsSpan(0x9F80, 128).Fill(0xFF);
        }

        [TestMethod]
        [DataRow(false, false)]
        [DataRow(true, false)]
        [DataRow(false, true)]
        [DataRow(true, true)]
        public void Format_2_2_wird_nur_nach_Rueckfrage_geoeffnet(bool isConfirmed, bool hasNames)
        {
            byte[] image = WriteImage(i =>
            {
                MakeLegacy(i);
                if (hasNames)
                    "Hof"u8.ToArray().Concat(new byte[29]).ToArray().CopyTo(i, 0xFF80);
            });
            string before = Text;
            var asked = new List<string>();
            _window.Confirm = question =>
            {
                asked.Add(question);
                return isConfirmed;
            };

            Import();

            StringAssert.Contains(asked.Single(), "Format 2.2");
            Assert.IsFalse(asked[0].StartsWith("Achtung"));
            Assert.IsEmpty(_errors);
            Assert.IsTrue(((UIElement)_window.Content).IsEnabled);
            CollectionAssert.AreEqual(image, File.ReadAllBytes(_source!));
            if (!isConfirmed)
            {
                Assert.AreEqual(before, Text);
                Assert.IsEmpty(_notices);
                return;
            }

            StringAssert.Contains(_notices.Single(), "als Format 2.2 gelesen");
            var project = Editor.ExportProject();
            Assert.AreEqual(4, project.Pages.Sum(p => p.Gates.Count));
            Assert.AreEqual(hasNames ? "Hof" : null, project.IoNames.SingleOrDefault(n => n.Type == GateType.DOut && n.Id == 252)?.Name);
            CollectionAssert.AreEqual(EepromFormat.Upgrade(image), EepromCompiler.Compile(project).Image);
        }

        [TestMethod]
        public void Beschaedigte_Formatseite_warnt_und_ergibt_keine_unsinnigen_Namen()
        {
            WriteImage(image => image[0xFF90] = 0x41);
            string? asked = null;
            _window.Confirm = question =>
            {
                asked = question;
                return true;
            };

            Import();

            StringAssert.StartsWith(asked, "Achtung: Die Formatseite ist ungültig");
            StringAssert.Contains(_notices.Single(), "Q252 bis Q255");
            Assert.AreEqual("Taster", Editor.ExportProject().IoNames.Single().Name);
        }

        [TestMethod]
        public void Unbekanntes_Format_wird_nicht_geoeffnet()
        {
            WriteImage(image => FakeController.CreateFormatPage(2, 4).CopyTo(image, 0xFF80));
            string before = Text;

            Import();

            StringAssert.Contains(_errors.Single(), "Format 2.4");
            Assert.AreEqual(before, Text);
        }

        [TestMethod]
        public void Falsche_Groesse_und_fehlende_Datei()
        {
            string before = Text;
            File.WriteAllBytes(_source!, new byte[100]);
            Import();
            StringAssert.Contains(_errors.Single(), "100 Byte");

            File.Delete(_source!);
            Import();

            Assert.HasCount(2, _errors);
            Assert.AreEqual(before, Text);
            Assert.IsTrue(((UIElement)_window.Content).IsEnabled);
        }

        [TestMethod]
        public void Warnungen_stehen_im_Hinweis()
        {
            WriteImage(image => image[0x0301] = 0xFC); // Ziel an einem leeren Platz

            Import();

            Assert.IsEmpty(_errors);
            StringAssert.Contains(_notices.Single(), "weggelassen");
            StringAssert.Contains(_notices[0], "B0");
        }

        [TestMethod]
        public void Leeres_Abbild_ergibt_eine_leere_Zeichnung_mit_Hinweis()
        {
            File.WriteAllBytes(_source!, Enumerable.Repeat((byte)0xFF, 65536).ToArray());

            Import();

            StringAssert.Contains(_notices.Single(), "keine Schaltung");
            Assert.IsEmpty(Editor.ExportProject().Pages.Single().Gates);
        }

        /// <summary>Während des Lesens nimmt das Fenster keine Eingaben an und zeigt, was es tut.</summary>
        [TestMethod]
        public void Fenster_ist_waehrenddessen_gesperrt()
        {
            WriteImage();
            string before = Text;

            var import = _window.ImportImageAsync();

            Assert.IsFalse(import.IsCompleted);
            Assert.IsFalse(((UIElement)_window.Content).IsEnabled);
            StringAssert.Contains(Editor.StatusText, "Haus 1.2.bin");
            Assert.AreEqual(before, Text);
            Wait(_window.ImportImageAsync()); // ein zweiter Aufruf tut nichts
            Wait(import);
            Assert.HasCount(1, _notices);
        }

        [TestMethod]
        public void Schliessen_bricht_den_Import_ab()
        {
            WriteImage();
            string before = Text;
            var import = _window.ImportImageAsync();

            _window.Close();
            Wait(import);

            Assert.AreEqual(before, Text);
            Assert.IsEmpty(_notices);
            Assert.IsEmpty(_errors);
        }

        [TestMethod]
        public void Automatische_Sicherung_gilt_ab_dem_Import_und_beruehrt_das_Abbild_nicht()
        {
            byte[] image = WriteImage();
            Import();

            _window.Backups!.BackUpNow();

            string backup = Directory.GetFiles(Path.Combine(_folder, "Sicherungen"), "*.shc0", SearchOption.AllDirectories).Single();
            Assert.AreEqual("Haus 1.2.shc0", Path.GetFileName(backup));
            CollectionAssert.AreEqual(image, EepromCompiler.Compile(ProjectSerializer.Load(backup)).Image);
            Assert.IsEmpty(Directory.GetFiles(_folder, "*.shc*"));
        }

        [TestMethod]
        public void Exportiertes_Abbild_laesst_sich_wieder_importieren()
        {
            byte[] image = WriteImage();
            Import();
            string export = Path.Combine(_folder, "Export.bin");
            _window.Confirm = _ => true;
            _window.ChooseImageToSave = (_, _) => export;

            _window.ExportImageMenuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

            CollectionAssert.AreEqual(image, File.ReadAllBytes(export));
            string before = Text;
            _source = export;
            Import();
            Assert.AreEqual(before, Text);
        }
    }
}
