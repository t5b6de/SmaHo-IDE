using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.Views.Controls;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Undo/Redo über den tatsächlichen Editor (ohne Fenster).</summary>
    [STATestClass]
    public class UndoRedoTests
    {
        private readonly TabControl _tabs = new();
        private readonly SchematicEditor _editor;

        public UndoRedoTests() => _editor = new SchematicEditor(_tabs);

        private string Text => ProjectSerializer.Serialize(_editor.ExportProject());
        private PageTabHeader Header(int index) => (PageTabHeader)((TabItem)_tabs.Items[index]).Header;
        private SchematicViewport Viewport => _editor.CurrentPage.Viewport;
        private List<LogicGateBaseControl> Gates => Viewport.Canvas.Children.OfType<LogicGateBaseControl>().ToList();

        /// <summary>Seite 1: UND-Ausgang -> Verzögerung, dazu ein Eingang mit Abzweig auf zwei UND-Eingänge. Seite 2: ODER.</summary>
        private void LoadSample()
        {
            static EndpointDocument Pin(int gate, int pin) => new() { Gate = gate, Pin = pin };
            static SegmentDocument Segment(EndpointDocument from, EndpointDocument to, params PointDocument[] points) =>
                new() { From = from, To = to, Points = [.. points] };
            var junction = new EndpointDocument { Junction = 0 };

            _editor.LoadProject(new ProjectDocument
            {
                Pages =
                [
                    new PageDocument
                    {
                        Title = "Seite 1",
                        Gates =
                        [
                            new GateDocument { Key = 0, Type = GateType.DIn, Id = 7, X = 0, Y = 0 },
                            new GateDocument { Key = 1, Type = GateType.And, Id = 3, X = 200, Y = -20 },
                            new GateDocument { Key = 2, Type = GateType.DelayOnOff, Id = 0, X = 400, Y = 0, Time1 = 25, Time2 = 300 }
                        ],
                        Nets =
                        [
                            new NetDocument
                            {
                                Junctions = [new JunctionDocument { Key = 0, X = 140, Y = 40 }],
                                Segments =
                                [
                                    Segment(Pin(0, 0), junction, new(80, 40), new(140, 40)),
                                    Segment(junction, Pin(1, 0), new(140, 40), new(140, 0), new(200, 0)),
                                    Segment(junction, Pin(1, 2), new(140, 40), new(200, 40))
                                ]
                            },
                            new NetDocument { Segments = [Segment(Pin(1, 4), Pin(2, 0), new(280, 20), new(400, 20))] }
                        ]
                    },
                    new PageDocument { Title = "Seite 2", Gates = [new GateDocument { Key = 0, Type = GateType.Or, Id = 0 }] }
                ]
            });
        }

        private static void Click(UIElement element)
        {
            foreach (var routedEvent in new[] { Mouse.MouseDownEvent, Mouse.MouseUpEvent })
                element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = routedEvent });
        }

        private void Release() =>
            Viewport.Surface.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseUpEvent });

        private void PlaceGate(GateType type)
        {
            _editor.AddGateType(type);
            _editor.CurrentEditMode = EditMode.AddGate;
            Click(Viewport.Surface);
        }

        private void DeleteGate(int index)
        {
            _editor.CurrentEditMode = EditMode.Remove;
            Click(Gates[index]);
        }

        private static void StartGateDrag(LogicGateBaseControl gate, Vector distance)
        {
            gate.BeginDrag(new Point(5, 5), new Point(0, 0));
            gate.DragTo(gate.ViewModel.CurrentPosition + new Vector(5, 5) + distance, new Point(0, 0) + distance);
        }

        private void StartWireDrag(Point from, Point to)
        {
            _editor.CurrentPage.HandleSelectMouseDown(from);
            _editor.CurrentPage.DragSelection(to);
        }

        /// <summary>Prüft genau einen neuen Schritt sowie Undo und Redo, jeweils auf den exakten Stand.</summary>
        private void AssertSingleStep(string before, string description)
        {
            string after = Text;
            Assert.AreNotEqual(before, after);
            Assert.AreEqual($"Rückgängig: {description}", _editor.UndoText);

            _editor.Undo();
            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.CanUndo);
            Assert.AreEqual($"Wiederholen: {description}", _editor.RedoText);

            _editor.Redo();
            Assert.AreEqual(after, Text);
            Assert.IsFalse(_editor.CanRedo);

            _editor.Undo();
            Assert.AreEqual(before, Text);
        }

        [TestMethod]
        public void Gatter_platzieren()
        {
            LoadSample();
            string before = Text;
            PlaceGate(GateType.Xor);
            AssertSingleStep(before, "Gatter platziert");
        }

        [TestMethod]
        public void Verdrahtetes_Gatter_loeschen()
        {
            LoadSample();
            string before = Text;
            DeleteGate(1);
            AssertSingleStep(before, "Gatter gelöscht");
        }

        [TestMethod]
        public void Gatter_verschieben()
        {
            LoadSample();
            string before = Text;
            StartGateDrag(Gates[1], new Vector(40, 60));
            Gates[1].CompleteDrag();
            AssertSingleStep(before, "Gatter verschoben");
        }

        [TestMethod]
        public void Leitung_verschieben()
        {
            LoadSample();
            string before = Text;
            StartWireDrag(new Point(340, 20), new Point(340, 90));
            Release();
            AssertSingleStep(before, "Leitungsführung angepasst");
        }

        [TestMethod]
        public void Verzweigungspunkt_verschieben()
        {
            LoadSample();
            string before = Text;
            StartWireDrag(new Point(140, 40), new Point(160, 70));
            Release();
            AssertSingleStep(before, "Verzweigungspunkt verschoben");
        }

        [TestMethod]
        public void Klick_ohne_Bewegung_ergibt_keinen_Schritt()
        {
            LoadSample();
            string before = Text;

            _editor.CurrentPage.HandleSelectMouseDown(new Point(340, 20));
            Release();
            Gates[0].BeginDrag(new Point(5, 5), new Point(0, 0));
            Gates[0].CompleteDrag();

            Assert.IsFalse(_editor.CanUndo);
            Assert.AreEqual(before, Text);
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void Abbrechen_nimmt_begonnenes_Verschieben_zurueck(bool withUndo)
        {
            LoadSample();
            DeleteGate(0);
            _editor.CurrentEditMode = EditMode.Select;
            string before = Text;
            Action cancel = withUndo ? _editor.Undo : _editor.HandleEscape;

            StartGateDrag(Gates[0], new Vector(40, 60));
            cancel();
            Assert.AreEqual(before, Text);

            StartWireDrag(new Point(340, 20), new Point(340, 90));
            cancel();
            Assert.AreEqual(before, Text);

            Assert.AreEqual("Rückgängig: Gatter gelöscht", _editor.UndoText);
            Assert.IsFalse(_editor.CanRedo);
        }

        [TestMethod]
        public void Unterbrochenes_Verschieben_wird_als_Schritt_aufgenommen()
        {
            LoadSample();
            string before = Text;
            StartWireDrag(new Point(340, 20), new Point(340, 90));

            _editor.CurrentEditMode = EditMode.Connect;

            AssertSingleStep(before, "Leitungsführung angepasst");
        }

        [TestMethod]
        public void Seite_hinzufuegen()
        {
            LoadSample();
            string before = Text;

            _tabs.SelectedIndex = 2; // "+"
            Assert.AreEqual(4, _tabs.Items.Count);
            Assert.AreEqual("Neuer Schaltplan 3", _editor.CurrentPage.Title);
            Assert.AreEqual("Neuer Schaltplan 3", Header(2).Title);
            AssertSingleStep(before, "Seite hinzugefügt");

            Assert.AreEqual(3, _tabs.Items.Count);
            Assert.AreSame(((TabItem)_tabs.SelectedItem).Content, Viewport);
        }

        [TestMethod]
        public void Undo_wechselt_zur_geaenderten_Seite_und_behaelt_Reiter_Ausschnitt_und_andere_Seiten()
        {
            LoadSample();
            Viewport.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent)); // sonst steht noch das Einpassen beim ersten Anzeigen aus
            DeleteGate(1);
            Viewport.ZoomToCenter(2.0);
            var firstTab = _tabs.Items[0];
            _tabs.SelectedIndex = 1;
            var secondPage = _editor.CurrentPage;

            _editor.Undo();

            Assert.AreSame(firstTab, _tabs.SelectedItem);
            Assert.AreSame(((TabItem)firstTab).Content, Viewport);
            Assert.AreEqual(2.0, Viewport.Zoom);
            _tabs.SelectedIndex = 1;
            Assert.AreSame(secondPage, _editor.CurrentPage);
        }

        [TestMethod]
        public void Controller_IDs_bleiben_seitenuebergreifend_eindeutig()
        {
            LoadSample();
            DeleteGate(1); // UND mit ID 3
            _editor.Undo();
            _tabs.SelectedIndex = 1;
            for (int i = 0; i < 4; i++)
                PlaceGate(GateType.And);

            var ids = _editor.ExportProject().Pages.SelectMany(p => p.Gates)
                .Where(g => g.Type is GateType.And or GateType.Or).Select(g => g.Id).ToList();
            CollectionAssert.AreEquivalent(new[] { 3, 0, 1, 2, 4, 5 }, ids);
        }

        [TestMethod]
        public void Mehrere_Schritte_und_neue_Aenderung_verwirft_Wiederholen()
        {
            var states = new List<string> { Text };
            foreach (var type in new[] { GateType.And, GateType.DelayOn, GateType.Mds })
            {
                PlaceGate(type);
                states.Add(Text);
            }

            for (int i = 2; i >= 0; i--)
            {
                _editor.Undo();
                Assert.AreEqual(states[i], Text);
            }

            _editor.Undo(); // am Anfang ohne Wirkung
            Assert.AreEqual(states[0], Text);
            _editor.Redo();
            Assert.AreEqual(states[1], Text);

            PlaceGate(GateType.Or);
            Assert.IsFalse(_editor.CanRedo);
        }

        [TestMethod]
        public void Raster_ist_nicht_Teil_des_Verlaufs()
        {
            PlaceGate(GateType.And);
            _editor.GridStepMillimeters = 5;

            _editor.Undo();

            Assert.AreEqual(5, _editor.GridStepMillimeters);
            Assert.IsEmpty(Gates);
        }

        [TestMethod]
        public void Verlauf_ueberlebt_Speichern_und_endet_mit_neuem_Projekt()
        {
            string path = Path.Combine(Path.GetTempPath(), $"smaho-test-{Guid.NewGuid():N}.smaho");
            try
            {
                PlaceGate(GateType.And);
                _editor.SaveProject(path);
                PlaceGate(GateType.Or);

                _editor.Undo();
                Assert.IsFalse(_editor.IsModified);
                _editor.Undo();
                Assert.IsTrue(_editor.IsModified);

                _editor.NewProject();
                Assert.IsFalse(_editor.CanUndo);
                Assert.IsFalse(_editor.CanRedo);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void Verlauf_ist_begrenzt()
        {
            var history = new UndoHistory();
            for (int i = 0; i < UndoHistory.MaxSteps + 20; i++)
                Assert.IsTrue(history.Record($"{i}", [new PageSnapshot(0, $"{i}")]));

            int steps = 0;
            for (; history.CanUndo; steps++)
                history.Undo();

            Assert.AreEqual(UndoHistory.MaxSteps, steps);
            Assert.AreEqual("19", history.Current[0].Content);
        }
    }
}
