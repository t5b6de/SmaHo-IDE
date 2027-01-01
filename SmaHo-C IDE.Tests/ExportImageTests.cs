using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Views.Controls;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>"Datei > Exportieren (EEPROM-Abbild)..." über das Hauptfenster, ohne es anzuzeigen.</summary>
    [STATestClass]
    public sealed class ExportImageTests : IDisposable
    {
        private readonly string _folder = Directory.CreateTempSubdirectory("smaho-test-").FullName;
        private readonly MainWindow _window;
        private readonly List<string> _questions = [];
        private readonly List<string> _errors = [];
        private readonly List<(string Name, string? Folder)> _suggestions = [];
        private bool _answer = true;
        private string? _target;

        public ExportImageTests()
        {
            _target = Path.Combine(_folder, "Abbild.bin");
            _window = new MainWindow
            {
                Confirm = question =>
                {
                    _questions.Add(question);
                    return _answer;
                },
                ChooseImageToSave = (name, folder) =>
                {
                    _suggestions.Add((name, folder));
                    return _target;
                },
                ShowError = _errors.Add,
                Ask = _ => throw new AssertFailedException("Unerwartete Frage"),
                ChooseFileToSave = (_, _) => throw new AssertFailedException("Unerwartete Frage nach dem Projekt")
            };
        }

        public void Dispose() => Directory.Delete(_folder, recursive: true);

        private SchematicEditor Editor => (SchematicEditor)_window.DataContext;

        private string Text => ProjectSerializer.Serialize(Editor.ExportProject());

        private void Export() => _window.ExportImageMenuItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

        /// <summary>I0 -> Q0, ohne Fehler und Warnungen.</summary>
        private static ProjectDocument CreateClean() => Create([Gate(0, GateType.DIn, 0), Gate(1, GateType.DOut, 0)], Wire(0, 0, 1, 0));

        /// <summary>B0 ohne Verbindung: zwei Warnungen.</summary>
        private static ProjectDocument CreateWithWarnings() => Create([Gate(0, GateType.And, 0)]);

        /// <summary>B0 auf sich selbst: ein Fehler.</summary>
        private static ProjectDocument CreateWithError() => Create([Gate(0, GateType.Not, 0)], Wire(0, 1, 0, 0));

        private static ProjectDocument Create(List<GateDocument> gates, params NetDocument[] nets) =>
            new() { Pages = [new PageDocument { Title = "Bad", Gates = gates, Nets = [.. nets] }] };

        private static GateDocument Gate(int key, GateType type, int id) => new() { Key = key, Type = type, Id = id, X = key * 200 };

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

        [TestMethod]
        public void Exportiert_das_vollstaendige_Abbild_und_nennt_die_Firmware()
        {
            Editor.LoadProject(CreateClean());

            Export();

            byte[] image = File.ReadAllBytes(_target!);
            Assert.HasCount(65536, image);
            CollectionAssert.AreEqual(EepromCompiler.Compile(Editor.ExportProject()).Image, image);
            Assert.AreEqual(0xFC00, BitConverter.ToUInt16(image, 0));
            Assert.HasCount(1, _questions);
            StringAssert.Contains(_questions[0], "Format 2.3");
            StringAssert.Contains(_questions[0], "aktuellen Stand der Firmware 2.3");
            CollectionAssert.AreEqual(new byte[] { 0x02, 0x03, 0xA7, 0x53 }, new[] { image[0xFF80], image[0xFF81], image[0xFFFE], image[0xFFFF] });
            Assert.IsFalse(_questions[0].Contains("Warnung"));
            StringAssert.Contains(Editor.StatusText, "Abbild.bin");
            Assert.IsFalse(Editor.Check.IsExpanded, "Ohne Meldungen bleibt die Liste zu");
            CollectionAssert.AreEqual(new[] { _target }, Directory.GetFiles(_folder), "Keine Reste neben der Datei");
        }

        [TestMethod]
        public void Ungespeicherter_Stand_wird_uebersetzt_und_bleibt_ungespeichert()
        {
            string project = Path.Combine(_folder, "Haus 1.2.smaho");
            ProjectSerializer.Save(project, ProjectSerializer.Serialize(CreateClean()));
            Editor.OpenProject(project);
            string saved = File.ReadAllText(project);
            Editor.AddPage();
            Editor.AddPage();
            Editor.Undo();
            string before = Text;

            Export();

            Assert.AreEqual(("Haus 1.2.bin", _folder), _suggestions.Single());
            Assert.AreEqual(before, Text);
            Assert.IsTrue(Editor.IsModified);
            Assert.IsTrue(Editor.CanUndo);
            Assert.IsTrue(Editor.CanRedo);
            Assert.AreEqual(project, Editor.ProjectPath);
            Assert.AreEqual(saved, File.ReadAllText(project));
        }

        [TestMethod]
        public void Geaenderter_Schaltplan_steht_ohne_Speichern_im_Abbild()
        {
            string project = Path.Combine(_folder, "Haus.smaho");
            ProjectSerializer.Save(project, ProjectSerializer.Serialize(CreateClean()));
            Editor.OpenProject(project);
            Editor.SelectAll();
            Editor.DeleteSelection();

            Export();

            Assert.IsTrue(File.ReadAllBytes(_target!).Take(0xFF80).All(b => b == 0xFF));
            Assert.IsTrue(Editor.IsModified);
        }

        [TestMethod]
        public void Neues_Projekt_schlaegt_seinen_Anzeigenamen_ohne_Ordner_vor()
        {
            Export();

            Assert.AreEqual(("Unbenannt.bin", null), _suggestions.Single());
            Assert.IsFalse(Editor.IsModified);
            Assert.IsFalse(Editor.CanUndo);
        }

        [TestMethod]
        public void Fehler_zeigen_das_Pruefergebnis_und_schreiben_nichts()
        {
            Editor.LoadProject(CreateWithError());

            Export();

            Assert.IsEmpty(_questions);
            Assert.IsEmpty(_suggestions);
            Assert.IsEmpty(Directory.GetFiles(_folder));
            Assert.AreEqual(1, Editor.Check.ErrorCount);
            Assert.IsTrue(Editor.Check.IsExpanded);
            Assert.AreEqual(StatusSeverity.Error, Editor.StatusSeverity);
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Warnungen_fragen_nach(bool answer)
        {
            Editor.LoadProject(CreateWithWarnings());
            _answer = answer;

            Export();

            StringAssert.Contains(_questions.Single(), "2 Warnungen");
            StringAssert.Contains(_questions[0], "2.3");
            Assert.IsTrue(Editor.Check.IsExpanded);
            Assert.AreEqual(answer, File.Exists(_target));
            Assert.HasCount(answer ? 1 : 0, _suggestions);
        }

        [TestMethod]
        public void Abbruch_im_Dateidialog_schreibt_nichts()
        {
            _target = null;

            Export();

            Assert.IsEmpty(Directory.GetFiles(_folder));
            Assert.IsEmpty(_errors);
        }

        [TestMethod]
        public void Gesperrte_Datei_bleibt_erhalten()
        {
            File.WriteAllText(_target!, "alt");
            using (new FileStream(_target!, FileMode.Open, FileAccess.Read, FileShare.Read))
                Export();

            StringAssert.Contains(_errors.Single(), "EEPROM-Abbild konnte nicht gespeichert werden");
            Assert.AreEqual("alt", File.ReadAllText(_target!));
            Assert.HasCount(1, Directory.GetFiles(_folder));
        }

        [TestMethod]
        [DataRow("Haus.smaho")]
        [DataRow("Haus.SHC3")]
        public void Projekte_und_Sicherungen_werden_nicht_ueberschrieben(string name)
        {
            _target = Path.Combine(_folder, name);
            File.WriteAllText(_target, "Projekt");

            Export();

            Assert.HasCount(1, _errors);
            Assert.AreEqual("Projekt", File.ReadAllText(_target));
        }

        [TestMethod]
        public void Export_laesst_das_Umbenennen_offen()
        {
            var header = (PageTabHeader)((TabItem)_window.PagesTabControl.Items[0]!).Header;
            header.BeginEdit();

            Export();

            Assert.IsTrue(Editor.IsRenamingPage);
            Assert.IsTrue(File.Exists(_target));
        }
    }
}
