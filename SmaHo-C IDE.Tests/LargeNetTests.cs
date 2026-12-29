using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.Views.Controls;
using SmaHo_C_IDE.ViewModels.Routing;
using System.Windows;
using System.Windows.Controls;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>
    /// Netze mit vielen Eingängen: Beim Zeichnen und Laden gibt es keine Obergrenze, ob der Controller sie fasst, zeigt erst
    /// die Prüfung. Die Eingänge gehören zu einer Spalte aus UND-Gattern rechts von I0.
    /// </summary>
    [STATestClass]
    public class LargeNetTests
    {
        private const int InputsPerGate = 4;
        private const double TrunkX = 240;

        private readonly TabControl _tabs = new();
        private readonly SchematicEditor _editor;

        public LargeNetTests() => _editor = new SchematicEditor(_tabs) { Clipboard = new FakeClipboard() };

        private EditorPage Page => _editor.CurrentPage;
        private List<LogicGateBaseControl> Gates => Page.Viewport.Canvas.Children.OfType<LogicGateBaseControl>().ToList();
        private string Text => ProjectSerializer.Serialize(_editor.ExportProject());
        private List<NetDocument> Nets => _editor.ExportProject().Pages[0].Nets;

        /// <summary>Anzahl der angeschlossenen Pins, Ein- und Ausgänge zusammen.</summary>
        private static int CountPins(NetDocument net) => net.Segments
            .SelectMany(s => new[] { s.From, s.To })
            .Where(e => e.Gate != null)
            .Select(e => (e.Gate, e.Pin))
            .Distinct()
            .Count();

        private void LoadGates(int inputCount)
        {
            var gates = new List<GateDocument> { new() { Key = 0, Type = GateType.DIn, Id = 0, X = 0, Y = -100 } };
            for (int i = 0; i * InputsPerGate < inputCount; i++)
                gates.Add(new GateDocument { Key = i + 1, Type = GateType.And, Id = i, X = 400, Y = i * 100 });

            _editor.LoadProject(new ProjectDocument { Pages = [new PageDocument { Title = "Seite", Gates = gates }] });
            _editor.CurrentEditMode = EditMode.Connect;
        }

        private Point Pin(int gate, int pin)
        {
            var viewModel = Gates[gate].ViewModel;
            return viewModel.CurrentPosition + (Vector)viewModel.Anchors[pin];
        }

        private Point Output => Pin(0, 0);
        private Point Input(int index) => Pin(1 + index / InputsPerGate, index % InputsPerGate);

        private void Draw(Point start, Point end)
        {
            Page.HandleStartWireDrag(start);
            Page.UpdateConnectHoverAndDrag(end);
            Page.HandleWireMouseUp(end);
        }

        /// <summary>Eine Leitung vom Ausgang zum letzten Eingang, alle übrigen Eingänge zweigen von ihrem senkrechten Stück ab.</summary>
        private void DrawNet(int inputCount)
        {
            LoadGates(inputCount);
            Draw(Output, Input(inputCount - 1));
            for (int i = 0; i < inputCount - 1; i++)
                Draw(Input(i), new Point(TrunkX, Input(i).Y));
        }

        /// <summary>Genau ein Netz, dessen Leitungen nirgends unbemerkt übereinanderliegen.</summary>
        private void AssertSingleNet(int inputCount) => AssertSingleNet(inputCount, Nets);

        private static void AssertSingleNet(int inputCount, List<NetDocument> nets)
        {
            var net = nets.Single();
            Assert.AreEqual(inputCount + 1, CountPins(net));

            // Ein Baum: jeder Pin und jeder Verzweigungspunkt ist genau einmal erreicht
            Assert.HasCount(inputCount + net.Junctions.Count, net.Segments);

            var legs = net.Segments
                .SelectMany(s => s.Points.Zip(s.Points.Skip(1)))
                .Select(l => l.First.Y == l.Second.Y
                    ? (IsHorizontal: true, Line: l.First.Y, From: Math.Min(l.First.X, l.Second.X), To: Math.Max(l.First.X, l.Second.X))
                    : (IsHorizontal: false, Line: l.First.X, From: Math.Min(l.First.Y, l.Second.Y), To: Math.Max(l.First.Y, l.Second.Y)))
                .GroupBy(l => (l.IsHorizontal, l.Line));
            foreach (var line in legs)
            {
                var sorted = line.OrderBy(l => l.From).ToList();
                for (int i = 1; i < sorted.Count; i++)
                    Assert.IsGreaterThanOrEqualTo(sorted[i - 1].To, sorted[i].From, $"Überdeckung bei {line.Key}");
            }
        }

        [TestMethod]
        [DataRow(16)]
        [DataRow(17)]
        [DataRow(100)]
        public void Zeichnen_speichern_laden_und_uebersetzen(int inputCount)
        {
            DrawNet(inputCount);
            AssertSingleNet(inputCount);

            string text = Text;
            _editor.LoadProject(ProjectSerializer.Deserialize(text));
            Assert.AreEqual(text, Text);
            AssertSingleNet(inputCount);

            var result = EepromCompiler.Compile(_editor.ExportProject());
            Assert.IsNotNull(result.Image, string.Join("\n", result.Messages));
            var decoded = EepromDecoder.Decode(result.Image);
            Assert.HasCount(inputCount, decoded.Netlist!.Sources.Single(s => s.Source.GateType == GateType.DIn).Sinks);
        }

        [TestMethod]
        [DataRow(16)]
        [DataRow(17)]
        [DataRow(100)]
        public void Rueckgaengig_und_wiederherstellen(int inputCount)
        {
            DrawNet(inputCount);
            string all = Text;

            for (int left = inputCount - 1; left >= inputCount - 3; left--)
            {
                _editor.Undo();
                AssertSingleNet(left);
            }

            for (int i = 0; i < 3; i++)
                _editor.Redo();
            Assert.AreEqual(all, Text);
            Assert.IsFalse(_editor.CanRedo);
        }

        [TestMethod]
        [DataRow(16)]
        [DataRow(17)]
        [DataRow(100)]
        public void Dekodiertes_Abbild_laesst_sich_laden(int inputCount)
        {
            DrawNet(inputCount);
            byte[] image = EepromCompiler.Compile(_editor.ExportProject()).Image!;

            _editor.LoadProject(EepromDecoder.Decode(image).Project!);

            Assert.AreEqual(inputCount + 1, CountPins(Nets.Single()));
            CollectionAssert.AreEqual(image, EepromCompiler.Compile(_editor.ExportProject()).Image);
        }

        [TestMethod]
        public void Dekodiertes_Netz_mit_allen_Ausgaengen_des_Controllers_laesst_sich_laden()
        {
            var gates = new List<GateDocument> { new() { Key = 0, Type = GateType.DIn, Id = 0 } };
            gates.AddRange(Enumerable.Range(0, 256).Select(i => new GateDocument { Key = i + 1, Type = GateType.DOut, Id = i }));
            var net = new NetDocument
            {
                Segments = Enumerable.Range(1, 256).Select(i => new SegmentDocument
                {
                    From = new EndpointDocument { Gate = 0, Pin = 0 },
                    To = new EndpointDocument { Gate = i, Pin = 0 }
                }).ToList()
            };
            byte[] image = EepromCompiler.Compile(new ProjectDocument { Pages = [new PageDocument { Title = "Seite", Gates = gates, Nets = [net] }] }).Image!;

            _editor.LoadProject(EepromDecoder.Decode(image).Project!);

            Assert.AreEqual(257, CountPins(Nets.Single()));
            CollectionAssert.AreEqual(image, EepromCompiler.Compile(_editor.ExportProject()).Image);
        }

        /// <summary>Der Editor sperrt nicht, die Prüfung nennt die echten Grenzen des Controllers.</summary>
        [TestMethod]
        public void Grosses_Netz_ergibt_erst_bei_der_Pruefung_eine_Warnung()
        {
            DrawNet(100);

            var result = EepromCompiler.Compile(_editor.ExportProject());

            // Außerdem melden alle Gatter, dass ihr Ausgang frei ist
            var message = result.Messages.Single(m => m.Code != MessageCode.GateOutputUnused);
            Assert.AreEqual(MessageCode.TooManyEvents, message.Code);
            Assert.AreEqual(MessageSeverity.Warning, message.Severity);
        }

        [TestMethod]
        public void Zusammenfuehren_grosser_Teilnetze_laesst_nur_einen_Ausgang_zu()
        {
            // Zwei Teilnetze mit je 20 Eingängen, noch ohne Ausgang
            LoadGates(40);
            var document = _editor.ExportProject();
            document.Pages[0].Gates.Add(new GateDocument { Key = document.Pages[0].Gates.Count, Type = GateType.DIn, Id = 1, X = 0, Y = 1100 });
            _editor.LoadProject(document);
            _editor.CurrentEditMode = EditMode.Connect;
            foreach (var (first, last) in new[] { (0, 19), (20, 39) })
            {
                Draw(Input(first), Input(last));
                for (int i = first + 1; i < last; i++)
                    Draw(Input(i), Input(first));
            }

            CollectionAssert.AreEqual(new[] { 20, 20 }, Nets.Select(CountPins).ToList());

            Draw(Input(0), Input(20));
            Assert.AreEqual(40, CountPins(Nets.Single()));
            Draw(Output, Input(0));
            Assert.AreEqual(41, CountPins(Nets.Single()));

            string before = Text;
            Draw(Pin(Gates.Count - 1, 0), Input(39));
            Assert.AreEqual(before, Text, "Zweiter Ausgang am selben Netz");
        }

        [TestMethod]
        public void Einfuegen_verschieben_und_loeschen_erhalten_die_uebrigen_Eingaenge()
        {
            DrawNet(100);
            _editor.CurrentEditMode = EditMode.Select;
            _editor.SelectAll();
            _editor.Copy();
            _editor.Paste(atMouse: false);
            CollectionAssert.AreEqual(new[] { 101, 101 }, Nets.Select(CountPins).ToList());
            _editor.Undo();

            string before = Text;
            var gate = Gates[0];
            gate.BeginDrag(new Point(5, 5), new Point(0, 0));
            gate.DragTo(gate.ViewModel.CurrentPosition + new Vector(5, -45), new Point(0, -50));
            gate.CompleteDrag();
            AssertSingleNet(100);
            Assert.AreNotEqual(before, Text);

            Page.Selection.Set([Gates[2]]);
            _editor.DeleteSelection();
            Assert.AreEqual(97, CountPins(Nets.Single()));
            _editor.Undo();
            _editor.Undo();
            Assert.AreEqual(before, Text);
        }

        /// <summary>Folgt eine neue Leitung einem Stamm mit vielen Abzweigen, zweigt sie erst dort ab, wo sie ihn verlässt.</summary>
        [TestMethod]
        public void Neue_Leitung_folgt_dem_Stamm_ueber_alle_Verzweigungen()
        {
            DrawNet(99);
            var document = _editor.ExportProject();
            var gates = Gates.Select((g, i) => (g.ViewModel, Key: i)).ToDictionary(g => g.Key, g => g.ViewModel);
            var nets = new NetGraphManager(new Canvas(), new DrawingGrid(), () => new GateGraph());
            nets.Import(document.Pages[0].Nets, gates);
            Point start = Output, end = Input(99);

            Assert.IsTrue(nets.TryConnect(
                new PreConnectedEndpoint { Kind = EndpointKind.Pin, ViewModel = gates[0], Index = 0, IsOutput = true, SnapPoint = start },
                new PreConnectedEndpoint { Kind = EndpointKind.Pin, ViewModel = gates[25], Index = 3, SnapPoint = end },
                [start, new Point(TrunkX, start.Y), new Point(TrunkX, end.Y), end],
                out _,
                out _));

            AssertSingleNet(100, nets.Export(gates.ToDictionary(g => g.Value, g => g.Key)));
        }
    }
}
