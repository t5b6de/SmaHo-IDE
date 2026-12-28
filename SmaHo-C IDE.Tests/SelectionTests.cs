using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.Views.Controls;
using SmaHo_C_IDE.Views.Controls.Routing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Mehrfachauswahl: auswählen, gemeinsam verschieben und löschen.</summary>
    [STATestClass]
    public class SelectionTests
    {
        private const int In = 0, And = 1, Delay = 2, Xor = 3;

        private readonly TabControl _tabs = new();
        private readonly SchematicEditor _editor;
        private ModifierKeys _modifiers;

        /// <summary>
        /// Netz 0: Eingang -> Verzweigungspunkt (140,40) -> UND und XOR. Netz 1: UND -> Verzögerung, mit eigenen Knicken.
        /// Die Verzögerung liegt neben dem Raster. Auf Seite 2 ein ODER.
        /// </summary>
        public SelectionTests()
        {
            _editor = new SchematicEditor(_tabs);
            _editor.LoadProject(CreateSample());
        }

        private static ProjectDocument CreateSample()
        {
            static EndpointDocument Pin(int gate, int pin) => new() { Gate = gate, Pin = pin };
            static SegmentDocument Segment(EndpointDocument from, EndpointDocument to, params PointDocument[] points) =>
                new() { From = from, To = to, Points = [.. points] };
            var junction = new EndpointDocument { Junction = 0 };

            return new ProjectDocument
            {
                Pages =
                [
                    new PageDocument
                    {
                        Title = "Seite 1",
                        Gates =
                        [
                            new GateDocument { Key = In, Type = GateType.DIn, Id = 7, X = 0, Y = 0 },
                            new GateDocument { Key = And, Type = GateType.And, Id = 3, X = 200, Y = -20 },
                            new GateDocument { Key = Delay, Type = GateType.DelayOnOff, Id = 0, X = 403, Y = 0, Time1 = 25, Time2 = 300 },
                            new GateDocument { Key = Xor, Type = GateType.Xor, Id = 4, X = 200, Y = 200 }
                        ],
                        Nets =
                        [
                            new NetDocument
                            {
                                Junctions = [new JunctionDocument { Key = 0, X = 140, Y = 40 }],
                                Segments =
                                [
                                    Segment(Pin(In, 0), junction, new(80, 40), new(140, 40)),
                                    Segment(junction, Pin(And, 0), new(140, 40), new(140, 0), new(200, 0)),
                                    Segment(junction, Pin(Xor, 0), new(140, 40), new(140, 220), new(200, 220))
                                ]
                            },
                            new NetDocument
                            {
                                Segments =
                                [
                                    Segment(Pin(And, 4), Pin(Delay, 0),
                                        new(280, 20), new(300, 20), new(300, 120), new(380, 120), new(380, 20), new(403, 20))
                                ]
                            }
                        ]
                    },
                    new PageDocument { Title = "Seite 2", Gates = [new GateDocument { Key = 0, Type = GateType.Or, Id = 0 }] }
                ]
            };
        }

        private EditorPage Page
        {
            get
            {
                var page = _editor.CurrentPage;
                page.EditState.GetModifiers = () => _modifiers;
                return page;
            }
        }

        private Canvas Canvas => Page.Viewport.Canvas;
        private List<LogicGateBaseControl> Gates => Canvas.Children.OfType<LogicGateBaseControl>().ToList();
        private string Text => ProjectSerializer.Serialize(_editor.ExportProject());
        private PageDocument Document => _editor.ExportProject().Pages[0];
        private int HighlightedWires => Canvas.Children.OfType<WireSelectionHighlight>().Single().Segments.Count;

        private static void Raise(UIElement element, RoutedEvent routedEvent, int clickCount = 1)
        {
            var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = routedEvent };
            typeof(MouseButtonEventArgs).GetProperty(nameof(args.ClickCount))!.SetValue(args, clickCount);
            element.RaiseEvent(args);
        }

        private void Press(int gate, ModifierKeys modifiers = ModifierKeys.None, int clickCount = 1)
        {
            _ = Page;
            _modifiers = modifiers;
            Raise(Gates[gate], Mouse.MouseDownEvent, clickCount);
            _modifiers = ModifierKeys.None;
        }

        private void Click(int gate, ModifierKeys modifiers = ModifierKeys.None, int clickCount = 1)
        {
            Press(gate, modifiers, clickCount);
            Raise(Gates[gate], Mouse.MouseUpEvent);
        }

        private void Select(params int[] gates)
        {
            Page.Selection.Set(gates.Select(i => Gates[i]));
        }

        private void AssertSelected(params int[] expected)
        {
            var gates = Gates;
            CollectionAssert.AreEqual(expected, Enumerable.Range(0, gates.Count).Where(i => gates[i].IsSelected).ToList());
            CollectionAssert.AreEqual(expected, Page.Selection.Gates.Select(g => gates.IndexOf(g)).ToList());
        }

        private void DragBand(Point from, Point to, ModifierKeys modifiers = ModifierKeys.None)
        {
            StartBand(from, to, modifiers);
            Raise(Page.Viewport.Surface, Mouse.MouseUpEvent);
        }

        private void StartBand(Point from, Point to, ModifierKeys modifiers = ModifierKeys.None)
        {
            _ = Page;
            _modifiers = modifiers;
            Page.HandleSelectMouseDown(from);
            _modifiers = ModifierKeys.None;
            Page.HandleSelectMouseMove(to);
        }

        private void StartDrag(int index, params Vector[] distances)
        {
            var gate = Gates[index];
            Point start = gate.ViewModel.CurrentPosition;
            gate.BeginDrag(new Point(5, 5), new Point(0, 0));
            foreach (var distance in distances)
                gate.DragTo(start + new Vector(5, 5) + distance, new Point(0, 0) + distance);
        }

        private void Drag(int index, params Vector[] distances)
        {
            StartDrag(index, distances);
            Gates[index].CompleteDrag();
        }

        private static List<Point> Route(PageDocument page, int net, int segment) =>
            page.Nets[net].Segments[segment].Points.Select(p => new Point(p.X, p.Y)).ToList();

        private static Point Position(PageDocument page, int gate) => new(page.Gates[gate].X, page.Gates[gate].Y);

        private static void AssertMoved(List<Point> before, List<Point> after, Vector offset) =>
            CollectionAssert.AreEqual(before.Select(p => p + offset).ToList(), after);

        private static void AssertOrthogonal(List<Point> route)
        {
            foreach (var (a, b) in route.Zip(route.Skip(1)))
                Assert.IsTrue(a.X == b.X || a.Y == b.Y, $"{a} -> {b}");
        }

        private void AssertSingleStep(string before, string description)
        {
            string after = Text;
            Assert.AreNotEqual(before, after);
            Assert.AreEqual($"Rückgängig: {description}", _editor.UndoText);

            _editor.Undo();
            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.CanUndo);

            _editor.Redo();
            Assert.AreEqual(after, Text);
            Assert.IsFalse(_editor.CanRedo);
        }

        [TestMethod]
        public void Klick_waehlt_allein_aus()
        {
            Click(In);
            AssertSelected(In);
            Click(And);
            AssertSelected(And);

            Select(In, And, Delay);
            Press(And);
            AssertSelected(In, And, Delay); // erst das Loslassen entscheidet zwischen Klick und Ziehen
            Raise(Gates[And], Mouse.MouseUpEvent);
            AssertSelected(And);
        }

        [TestMethod]
        [DataRow(ModifierKeys.Shift)]
        [DataRow(ModifierKeys.Control)]
        public void Klick_mit_Zusatztaste_erweitert_und_verkleinert(ModifierKeys modifier)
        {
            Click(And);
            Click(In, modifier);
            AssertSelected(In, And);
            Click(Delay, modifier);
            AssertSelected(In, And, Delay);
            Click(And, modifier);
            AssertSelected(In, Delay);
        }

        [TestMethod]
        public void Ziehen_mit_Zusatztaste_behaelt_das_Gatter_in_der_Auswahl()
        {
            Select(In, And);
            Press(And, ModifierKeys.Control);
            Drag(And, new Vector(50, 0));
            AssertSelected(In, And);
        }

        [TestMethod]
        public void Doppelklick_oeffnet_den_Dialog_mit_Zusatztaste_nicht()
        {
            int dialogs = 0;
            Page.ShowSettingsDialog = (_, _) => dialogs++ < 0;

            Click(Delay, ModifierKeys.Control);
            Click(Delay, ModifierKeys.Control, clickCount: 2);
            Assert.AreEqual(0, dialogs);
            AssertSelected();

            Select(In, Delay);
            Click(Delay);
            Click(Delay, clickCount: 2);
            Assert.AreEqual(1, dialogs);
            AssertSelected(Delay);
        }

        [TestMethod]
        public void Rahmen_waehlt_nur_vollstaendig_enthaltene_Gatter()
        {
            DragBand(new Point(-10, -40), new Point(290, 150));
            AssertSelected(In, And);

            // UND ragt rechts heraus; in Gegenrichtung aufgezogen
            DragBand(new Point(270, 150), new Point(-10, -40));
            AssertSelected(In);

            DragBand(new Point(-10, 400), new Point(500, 500));
            AssertSelected();
        }

        [TestMethod]
        public void Rahmen_mit_Zusatztaste_erweitert()
        {
            Select(Delay);
            DragBand(new Point(-10, -10), new Point(90, 120), ModifierKeys.Shift);
            AssertSelected(In, Delay);

            // Bereits ausgewählte bleiben ausgewählt
            DragBand(new Point(-10, -10), new Point(90, 120), ModifierKeys.Control);
            AssertSelected(In, Delay);
        }

        [TestMethod]
        public void Rahmen_ist_nur_waehrend_des_Ziehens_sichtbar()
        {
            int before = Canvas.Children.Count;
            StartBand(new Point(-10, -10), new Point(90, 120));
            Assert.AreEqual(before + 1, Canvas.Children.Count);
            var band = Canvas.Children.OfType<Rectangle>().Single();
            Assert.AreEqual(new Size(100, 130), new Size(band.Width, band.Height));

            Raise(Page.Viewport.Surface, Mouse.MouseUpEvent);
            Assert.IsFalse(Canvas.Children.Contains(band));
        }

        [TestMethod]
        public void Esc_bricht_den_Rahmen_ab_und_hebt_erst_danach_die_Auswahl_auf()
        {
            Select(Delay);
            StartBand(new Point(-10, -10), new Point(90, 120));

            _editor.HandleEscape();
            AssertSelected(Delay);
            Assert.AreEqual(0, Canvas.Children.OfType<Rectangle>().Count());

            _editor.HandleEscape();
            AssertSelected();
        }

        [TestMethod]
        public void Klick_ins_Leere_hebt_die_Auswahl_auf()
        {
            Select(In, And);
            DragBand(new Point(600, 600), new Point(601, 601), ModifierKeys.Shift);
            AssertSelected(In, And);
            DragBand(new Point(600, 600), new Point(601, 601));
            AssertSelected();
        }

        [TestMethod]
        public void Leitung_ziehen_beginnt_keinen_Rahmen_und_behaelt_die_Auswahl()
        {
            Select(In);
            string before = Text;
            DragBand(new Point(340, 120), new Point(340, 160));
            AssertSelected(In);
            Assert.AreEqual("Rückgängig: Leitungsführung angepasst", _editor.UndoText);
            Assert.AreNotEqual(before, Text);
        }

        [TestMethod]
        public void Alles_auswaehlen_nur_im_Auswahlmodus()
        {
            _editor.SelectAll();
            AssertSelected(In, And, Delay, Xor);

            _editor.CurrentEditMode = EditMode.Connect;
            AssertSelected();
            _editor.SelectAll();
            AssertSelected();
        }

        [TestMethod]
        public void Nur_Leitungen_zwischen_ausgewaehlten_Gattern_gehoeren_dazu()
        {
            Select(In, And);
            Assert.HasCount(2, Page.Selection.Wires.Segments);
            Assert.HasCount(1, Page.Selection.Wires.Junctions);
            Assert.AreEqual(2, HighlightedWires);

            Select(And);
            Assert.AreEqual(0, HighlightedWires);

            Select(In, Delay); // nur über das nicht ausgewählte UND verbunden
            Assert.AreEqual(0, HighlightedWires);

            _editor.SelectAll();
            Assert.AreEqual(4, HighlightedWires);
            _editor.HandleEscape();
            Assert.AreEqual(0, HighlightedWires);
        }

        [TestMethod]
        public void Warnfarben_bleiben_in_der_Auswahl_erhalten()
        {
            // Ohne den Eingang hat Netz 0 keinen Treiber mehr
            Select(In);
            _editor.DeleteSelection();
            _editor.SelectAll();

            var open = Canvas.Children.OfType<WireLine>().Where(l => ((SolidColorBrush)l.Stroke).Color == Colors.DarkOrange).ToList();
            Assert.HasCount(1, open);
            Assert.HasCount(2, open[0].StrokeDashArray);
            Assert.AreEqual(2, HighlightedWires);
        }

        [TestMethod]
        public void Hervorhebung_faengt_keine_Klicks_ab()
        {
            using var window = new HwndSource(new HwndSourceParameters("Test", 800, 600) { WindowStyle = 0 }) { RootVisual = _tabs };
            _editor.SelectAll();
            _tabs.UpdateLayout();

            // Zwischen Gatterrand und Körper; darunter könnte eine Leitung liegen
            var gate = Gates[In];
            Assert.IsNull(gate.InputHitTest(new Point(5, 70)));
            Assert.IsNotNull(gate.InputHitTest(new Point(40, 50)));
        }

        [TestMethod]
        public void Auswaehlen_aendert_weder_Projekt_noch_Verlauf()
        {
            _editor.NewProject();
            _editor.LoadProject(CreateSample());
            string before = Text;
            _editor.SelectAll();
            Click(And);
            DragBand(new Point(-10, -40), new Point(290, 150));

            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.CanUndo);
            AssertSelected(In, And); // auch der Export (Speichern) lässt die Auswahl stehen
        }

        [TestMethod]
        public void Gruppe_verschieben_nimmt_innere_Leitungen_unveraendert_mit()
        {
            var before = Document;
            string text = Text;
            Select(In, And, Delay);
            var offset = new Vector(30, -70);
            Drag(And, new Vector(13, 5), new Vector(200, 300), new Vector(31, -68));

            var after = Document;
            foreach (int gate in new[] { In, And, Delay })
                Assert.AreEqual(Position(before, gate) + offset, Position(after, gate));
            Assert.AreEqual(Position(before, Xor), Position(after, Xor));

            Assert.AreEqual(before.Nets[0].Junctions[0].X + offset.X, after.Nets[0].Junctions[0].X);
            Assert.AreEqual(before.Nets[0].Junctions[0].Y + offset.Y, after.Nets[0].Junctions[0].Y);
            AssertMoved(Route(before, 0, 0), Route(after, 0, 0), offset);
            AssertMoved(Route(before, 0, 1), Route(after, 0, 1), offset);
            AssertMoved(Route(before, 1, 0), Route(after, 1, 0), offset);

            // Nach außen: beginnt am verschobenen Verzweigungspunkt, endet unverändert am XOR
            var outer = Route(after, 0, 2);
            Assert.AreEqual(new Point(170, -30), outer[0]);
            Assert.AreEqual(new Point(200, 220), outer[^1]);
            AssertOrthogonal(outer);

            AssertSelected(In, And, Delay);
            AssertSingleStep(text, "Auswahl verschoben");
        }

        [TestMethod]
        public void Verzweigungspunkt_zu_nur_einem_ausgewaehlten_Gatter_bleibt_stehen()
        {
            Select(And, Delay);
            Drag(And, new Vector(50, 50));

            var after = Document;
            Assert.AreEqual(140, after.Nets[0].Junctions[0].X);
            Assert.AreEqual(40, after.Nets[0].Junctions[0].Y);
            var outer = Route(after, 0, 1);
            Assert.AreEqual(new Point(140, 40), outer[0]);
            Assert.AreEqual(new Point(250, 50), outer[^1]);
            AssertOrthogonal(outer);
        }

        [TestMethod]
        public void Gruppe_rastet_als_Ganzes_am_gezogenen_Gatter_ein()
        {
            Select(And, Delay);
            Drag(Delay, new Vector(18, 0));

            // Die Verzögerung kommt von 403 aufs Raster, das UND wandert um denselben Weg
            var after = Document;
            Assert.AreEqual(new Point(420, 0), Position(after, Delay));
            Assert.AreEqual(new Point(217, -20), Position(after, And));
        }

        [TestMethod]
        public void Ziehen_an_nicht_ausgewaehltem_Gatter_bewegt_nur_dieses()
        {
            var before = Document;
            Select(In, And);
            Press(Xor);
            Drag(Xor, new Vector(50, 50));

            var after = Document;
            Assert.AreEqual(Position(before, Xor) + new Vector(50, 50), Position(after, Xor));
            Assert.AreEqual(Position(before, In), Position(after, In));
            Assert.AreEqual(Position(before, And), Position(after, And));
            AssertSelected(Xor);
            Assert.AreEqual("Rückgängig: Gatter verschoben", _editor.UndoText);
        }

        [TestMethod]
        public void Esc_beim_Ziehen_stellt_den_Stand_und_die_Auswahl_wieder_her()
        {
            string before = Text;
            Select(In, And);
            StartDrag(And, new Vector(50, 90));
            Assert.AreEqual(new Point(50, 90), Gates[In].ViewModel.CurrentPosition);

            _editor.HandleEscape();

            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.CanUndo);
            AssertSelected(In, And);
            Assert.AreEqual(2, HighlightedWires);

            // Die wiederhergestellte Auswahl lässt sich gleich wieder verschieben
            Drag(And, new Vector(50, 90));
            AssertSingleStep(before, "Auswahl verschoben");
        }

        [TestMethod]
        public void Auswahl_loeschen_ist_ein_Schritt_und_gibt_die_IDs_frei()
        {
            string before = Text;
            Select(In, And);
            Assert.IsTrue(_editor.DeleteSelection());

            Assert.HasCount(2, Gates);
            Assert.AreEqual(0, _editor.CurrentPage.NetCount);
            AssertSelected();
            Assert.AreEqual("2 Gatter gelöscht.", _editor.StatusText);
            AssertSingleStep(before, "Auswahl gelöscht");

            _editor.AddGateType(GateType.DIn);
            _editor.CurrentEditMode = EditMode.AddGate;
            for (int i = 0; i < 8; i++)
                Raise(Page.Viewport.Surface, Mouse.MouseDownEvent);
            Assert.IsTrue(_editor.ExportProject().Pages[0].Gates.Any(g => g.Type == GateType.DIn && g.Id == 7));
        }

        [TestMethod]
        public void Loeschen_trennt_Netze_wie_beim_Loeschen_einzelner_Gatter()
        {
            Select(In, Delay);
            _editor.DeleteSelection();
            string together = Text;

            _editor.LoadProject(CreateSample());
            _editor.CurrentEditMode = EditMode.Remove;
            Press(Delay);
            Press(In);

            Assert.AreEqual(Text, together);
        }

        [TestMethod]
        public void Loeschen_ohne_Auswahl_oder_waehrend_des_Ziehens_tut_nichts()
        {
            Assert.IsFalse(_editor.DeleteSelection());

            Select(In, And);
            StartDrag(And, new Vector(50, 90));
            Assert.IsFalse(_editor.DeleteSelection());
            _editor.SelectAll();
            AssertSelected(In, And);
            Assert.HasCount(4, Gates);
        }

        [TestMethod]
        public void Geloeschte_Signalquelle_warnt_nur_bei_verbleibenden_Zielen()
        {
            _editor.LoadProject(new ProjectDocument
            {
                Pages =
                [
                    new PageDocument
                    {
                        Title = "Flur",
                        Gates =
                        [
                            new GateDocument { Key = 0, Type = GateType.SignalSource, Signal = "Licht" },
                            new GateDocument { Key = 1, Type = GateType.SignalTarget, Signal = "Licht", X = 200 }
                        ]
                    },
                    new PageDocument { Title = "Bad" }
                ]
            });

            Select(0, 1);
            _editor.DeleteSelection();
            Assert.AreEqual(StatusSeverity.Info, _editor.StatusSeverity);

            _editor.Undo();
            Select(0);
            _editor.DeleteSelection();
            Assert.AreEqual(StatusSeverity.Warning, _editor.StatusSeverity);
            StringAssert.Contains(_editor.StatusText, "\"Licht\"");
        }

        [TestMethod]
        public void Seitenwechsel_Undo_Redo_und_neues_Projekt_heben_die_Auswahl_auf()
        {
            _editor.SelectAll();
            _tabs.SelectedIndex = 1;
            AssertSelected();
            _tabs.SelectedIndex = 0;
            AssertSelected();
            Assert.AreEqual(0, HighlightedWires);

            Select(In, And);
            Drag(And, new Vector(50, 0));
            _editor.Undo();
            AssertSelected();

            _editor.SelectAll();
            _editor.Redo();
            AssertSelected();

            _editor.SelectAll();
            _editor.NewProject();
            Assert.IsTrue(_editor.CurrentPage.Selection.IsEmpty);
        }
    }
}
