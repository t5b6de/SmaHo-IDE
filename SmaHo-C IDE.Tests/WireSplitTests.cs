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
using System.Windows.Threading;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Werkzeug "Leitung teilen": Teilungsstellen setzen, Stücke verschieben und alles, was eine Teilung überstehen muss.</summary>
    [STATestClass]
    public class WireSplitTests
    {
        private readonly TabControl _tabs = new();
        private readonly SchematicEditor _editor;

        public WireSplitTests()
        {
            _editor = new SchematicEditor(_tabs) { Clipboard = new FakeClipboard() };
        }

        private EditorPage Page => _editor.CurrentPage;
        private Canvas Canvas => Page.Viewport.Canvas;
        private List<LogicGateBaseControl> Gates => Canvas.Children.OfType<LogicGateBaseControl>().ToList();
        private SplitMarks Marks => Canvas.Children.OfType<SplitMarks>().Single();
        private string Text => ProjectSerializer.Serialize(_editor.ExportProject());

        private static EndpointDocument PinOf(int gate, int pin) => new() { Gate = gate, Pin = pin };
        private static EndpointDocument JunctionOf(int key) => new() { Junction = key };

        private static SegmentDocument Wire(EndpointDocument from, EndpointDocument to, params (double X, double Y)[] points) =>
            new() { From = from, To = to, Points = points.Select(p => new PointDocument(p.X, p.Y)).ToList() };

        private void Load((GateType Type, double X, double Y)[] gates, params NetDocument[] nets)
        {
            _editor.LoadProject(new ProjectDocument
            {
                Pages =
                [
                    new PageDocument
                    {
                        Title = "Seite",
                        Gates = gates.Select((g, i) => new GateDocument { Key = i, Type = g.Type, Id = i, X = g.X, Y = g.Y }).ToList(),
                        Nets = [.. nets]
                    }
                ]
            });
            _editor.CurrentEditMode = EditMode.SplitWire;
        }

        /// <summary>Eine gerade Leitung von (80, 40) nach (400, 40).</summary>
        private void LoadStraight() =>
            Load([(GateType.DIn, 0, 0), (GateType.Or, 400, 0)],
                new NetDocument { Segments = [Wire(PinOf(0, 0), PinOf(1, 1), (80, 40), (400, 40))] });

        /// <summary>Eine Leitung mit Versatz: (80, 40), (240, 40), (240, 140), (400, 140).</summary>
        private void LoadStepped() =>
            Load([(GateType.DIn, 0, 0), (GateType.Or, 400, 100)],
                new NetDocument { Segments = [Wire(PinOf(0, 0), PinOf(1, 1), (80, 40), (240, 40), (240, 140), (400, 140))] });

        /// <summary>Verbindungspunkt bei (240, 40), daran links der Eingang und rechts sowie unten je ein ODER.</summary>
        private void LoadBranched() =>
            Load([(GateType.DIn, 0, 0), (GateType.Or, 400, 0), (GateType.Or, 400, 100)],
                new NetDocument
                {
                    Junctions = [new JunctionDocument { Key = 0, X = 240, Y = 40 }],
                    Segments =
                    [
                        Wire(PinOf(0, 0), JunctionOf(0), (80, 40), (240, 40)),
                        Wire(JunctionOf(0), PinOf(1, 1), (240, 40), (400, 40)),
                        Wire(JunctionOf(0), PinOf(2, 1), (240, 40), (240, 140), (400, 140))
                    ]
                });

        private void Split(double x, double y) => Page.HandleSplitAtPoint(new Point(x, y));

        private void StartMove(Point from, Point to)
        {
            _editor.CurrentEditMode = EditMode.Select;
            Page.HandleSelectMouseDown(from);
            Page.HandleSelectMouseMove(to);
        }

        private void Release() =>
            Page.Viewport.Surface.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseUpEvent });

        private void Move(double x1, double y1, double x2, double y2)
        {
            StartMove(new Point(x1, y1), new Point(x2, y2));
            Release();
        }

        private void MoveGate(int gate, double dx, double dy)
        {
            _editor.CurrentEditMode = EditMode.Select;
            Page.Selection.Set([Gates[gate]]);
            MoveSelection(gate, dx, dy);
        }

        private void MoveSelection(int gate, double dx, double dy)
        {
            var control = Gates[gate];
            var distance = new Vector(dx, dy);
            control.BeginDrag(new Point(5, 5), new Point(0, 0));
            control.DragTo(control.ViewModel.CurrentPosition + new Vector(5, 5) + distance, new Point(0, 0) + distance);
            control.CompleteDrag();
        }

        private List<string> Routes() =>
            _editor.ExportProject().Pages[0].Nets.SelectMany(n => n.Segments)
                .Select(s => string.Join(" ", s.Points.Select(p => FormattableString.Invariant($"{p.X},{p.Y}"))))
                .ToList();

        /// <summary>Prüft den Verlauf aller Leitungen, auch nach Speichern und Laden.</summary>
        private void AssertRoutes(params string[] expected)
        {
            CollectionAssert.AreEqual(expected, Routes(), string.Join(" | ", Routes()));
            AssertSurvivesReload();
        }

        private void AssertSurvivesReload()
        {
            var other = new SchematicEditor(new TabControl());
            string text = Text;
            other.LoadProject(ProjectSerializer.Deserialize(text));
            Assert.AreEqual(text, ProjectSerializer.Serialize(other.ExportProject()));
        }

        private string Connections() => string.Join("; ", Page.LogicalConnections
            .Select(c => $"{c.FromGateId}.{c.FromIndex}>{c.ToGateId}.{c.ToIndex}").Order());

        [TestMethod]
        public void Teilung_ist_ein_Schritt_und_uebersteht_Undo_Redo_und_Laden()
        {
            LoadStraight();
            string before = Text, connections = Connections();

            Split(200, 43);

            AssertRoutes("80,40 200,40 400,40");
            Assert.AreEqual(connections, Connections());
            Assert.AreEqual("Rückgängig: Leitung geteilt", _editor.UndoText);
            string after = Text;

            _editor.Undo();
            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.CanUndo);
            _editor.Redo();
            Assert.AreEqual(after, Text);

            // Auch danach noch getrennt verschiebbar
            Move(300, 40, 300, 80);
            AssertRoutes("80,40 200,40 200,80 400,80 400,40");
        }

        [TestMethod]
        public void Nur_echte_Teilungen_werden_gespeichert()
        {
            LoadStraight();
            AssertRoutes("80,40 400,40");
            Assert.AreEqual(ProjectDocument.CurrentFormatVersion, _editor.ExportProject().FormatVersion);
        }

        [TestMethod]
        public void Beide_Stuecke_verschieben_sich_getrennt_und_werden_wieder_eins()
        {
            LoadStepped();
            Split(240, 90);
            AssertRoutes("80,40 240,40 240,90 240,140 400,140");

            Move(240, 60, 180, 60);
            AssertRoutes("80,40 180,40 180,90 240,90 240,140 400,140");
            Move(240, 120, 300, 120);
            AssertRoutes("80,40 180,40 180,90 300,90 300,140 400,140");

            Move(180, 60, 300, 60);
            AssertRoutes("80,40 300,40 300,140 400,140");
        }

        [TestMethod]
        public void Klick_ohne_Bewegung_und_Rueckkehr_erhalten_die_Teilung()
        {
            LoadStepped();
            Split(240, 90);
            string after = Text;

            _editor.CurrentEditMode = EditMode.Select;
            Page.HandleSelectMouseDown(new Point(240, 60));
            Release();
            Assert.AreEqual(after, Text);

            StartMove(new Point(240, 60), new Point(180, 60));
            Page.HandleSelectMouseMove(new Point(240, 60));
            Release();
            Assert.AreEqual(after, Text);

            StartMove(new Point(240, 60), new Point(180, 60));
            _editor.HandleEscape();
            Assert.AreEqual(after, Text);
        }

        [TestMethod]
        public void Nachbarstueck_verschieben_erhaelt_die_Teilung()
        {
            LoadStepped();
            Split(160, 40);
            AssertRoutes("80,40 160,40 240,40 240,140 400,140");

            Move(240, 90, 300, 90);
            AssertRoutes("80,40 160,40 300,40 300,140 400,140");

            // Über die Teilungsstelle hinweg und wieder zurück: Sie kehrt zurück, solange die Maus gedrückt ist
            StartMove(new Point(300, 90), new Point(120, 90));
            Page.HandleSelectMouseMove(new Point(260, 90));
            Release();
            AssertRoutes("80,40 160,40 260,40 260,140 400,140");

            Move(260, 90, 120, 90);
            AssertRoutes("80,40 120,40 120,140 400,140");
        }

        [TestMethod]
        public void Mehrere_Teilungen_auf_einer_Leitung()
        {
            LoadStraight();
            Split(160, 40);
            Split(320, 40);
            Split(240, 40);
            AssertRoutes("80,40 160,40 240,40 320,40 400,40");

            Move(200, 40, 200, 100);
            AssertRoutes("80,40 160,40 160,100 240,100 240,40 320,40 400,40");
        }

        [TestMethod]
        public void Gatter_verschieben_erhaelt_die_Teilung()
        {
            LoadStepped();
            Split(160, 40);
            Split(320, 140);

            MoveGate(0, 0, 20);
            AssertRoutes("80,60 160,60 240,60 240,140 320,140 400,140");
            MoveGate(1, 20, 40);
            AssertRoutes("80,60 160,60 240,60 240,180 320,180 420,180");
        }

        [TestMethod]
        [DataRow(0, "80,60 200,60 200,40 400,40")]
        [DataRow(1, "80,40 200,40 200,60 400,60")]
        public void Gerade_Leitung_versetzt_sich_an_der_Teilung(int gate, string expected)
        {
            LoadStraight();
            Split(200, 40);
            MoveGate(gate, 0, 20);
            AssertRoutes(expected);
        }

        [TestMethod]
        public void Laengs_verschobenes_Gatter_laesst_die_Teilung_stehen()
        {
            LoadStraight();
            Split(200, 40);
            MoveGate(1, 50, 0);
            AssertRoutes("80,40 200,40 450,40");
        }

        [TestMethod]
        public void Gemeinsam_verschobene_Gatter_nehmen_die_Teilung_mit()
        {
            LoadStepped();
            Split(240, 90);
            _editor.CurrentEditMode = EditMode.Select;
            _editor.SelectAll();
            MoveSelection(0, 30, 50);
            AssertRoutes("110,90 270,90 270,140 270,190 430,190");
        }

        [TestMethod]
        public void Eingefuegte_Leitung_ist_ebenfalls_geteilt()
        {
            LoadStepped();
            Split(240, 90);
            _editor.CurrentEditMode = EditMode.Select;
            _editor.SelectAll();
            _editor.Copy();
            _editor.Paste(atMouse: false);

            var nets = _editor.ExportProject().Pages[0].Nets;
            Assert.HasCount(2, nets);
            Assert.HasCount(5, nets[1].Segments[0].Points);
            AssertSurvivesReload();
        }

        [TestMethod]
        [DataRow(320)]
        [DataRow(200)]
        public void Abzweig_anlegen_und_entfernen_erhaelt_die_Teilung(int branchX)
        {
            Load([(GateType.DIn, 0, 0), (GateType.Or, 400, 0), (GateType.Or, 400, 100)],
                new NetDocument { Segments = [Wire(PinOf(0, 0), PinOf(1, 1), (80, 40), (400, 40))] });
            Split(200, 40);

            _editor.CurrentEditMode = EditMode.Connect;
            Page.HandleStartWireDrag(new Point(400, 140));
            Page.UpdateConnectHoverAndDrag(new Point(branchX, 40));
            Page.HandleWireMouseUp(new Point(branchX, 40));
            Assert.HasCount(3, Routes());
            AssertSurvivesReload();

            // Eine Teilung genau unter dem Verbindungspunkt geht in ihm auf
            _editor.CurrentEditMode = EditMode.Select;
            Page.Selection.Set([Gates[2]]);
            _editor.DeleteSelection();
            AssertRoutes(branchX == 200 ? "80,40 400,40" : "80,40 200,40 400,40");
        }

        [TestMethod]
        public void Teilung_uebersteht_Verschieben_des_Verbindungspunkts()
        {
            LoadBranched();
            Split(160, 40);
            Split(240, 90);
            string connections = Connections();
            Move(240, 40, 240, 60);

            Assert.AreEqual(connections, Connections());
            AssertRoutes("80,40 160,40 160,60 240,60", "240,60 320,60 320,40 400,40", "240,60 240,90 240,140 400,140");
        }

        [TestMethod]
        public void Verbindungen_bleiben_beim_Teilen_gleich()
        {
            LoadBranched();
            string connections = Connections();
            Split(160, 40);
            Split(320, 40);
            Split(320, 140);
            Move(200, 40, 200, 0);
            Assert.AreEqual(connections, Connections());
            Assert.AreEqual(1, Page.NetCount);
            AssertSurvivesReload();
        }

        [TestMethod]
        [DataRow(84.0, 40.0, "einem Pin")]
        [DataRow(396.0, 140.0, "einem Pin")]
        [DataRow(236.0, 40.0, "einem Verbindungspunkt")]
        [DataRow(240.0, 137.0, "einer Ecke")]
        [DataRow(163.0, 40.0, "einer vorhandenen Teilung")]
        [DataRow(368.0, 200.0, "zu kurz")]
        public void Ungeeignete_Stelle_wird_abgelehnt(double x, double y, string reason)
        {
            Load([(GateType.DIn, 0, 0), (GateType.Or, 400, 0), (GateType.Or, 400, 100), (GateType.DIn, 280, 160), (GateType.Or, 376, 160)],
                new NetDocument
                {
                    Junctions = [new JunctionDocument { Key = 0, X = 240, Y = 40 }],
                    Segments =
                    [
                        Wire(PinOf(0, 0), JunctionOf(0), (80, 40), (160, 40), (240, 40)),
                        Wire(JunctionOf(0), PinOf(1, 1), (240, 40), (400, 40)),
                        Wire(JunctionOf(0), PinOf(2, 1), (240, 40), (240, 140), (400, 140))
                    ]
                },
                new NetDocument { Segments = [Wire(PinOf(3, 0), PinOf(4, 1), (360, 200), (376, 200))] });
            string before = Text;

            Page.UpdateSplitHover(new Point(x, y));
            Assert.IsFalse(Marks.Preview!.IsPossible);
            Split(x, y);

            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.CanUndo);
            StringAssert.Contains(_editor.StatusText, reason);
            Assert.AreEqual(StatusSeverity.Warning, _editor.StatusSeverity);
        }

        [TestMethod]
        public void Klick_neben_die_Leitung_teilt_nichts()
        {
            LoadStraight();
            Split(200, 100);
            Assert.IsFalse(_editor.CanUndo);
            AssertRoutes("80,40 400,40");
        }

        [TestMethod]
        public void Vorschau_zeigt_die_eingerastete_Stelle()
        {
            LoadStepped();
            string before = Text;

            Page.UpdateSplitHover(new Point(203, 44));
            Assert.AreEqual(new SplitPreview(new Point(200, 40), IsHorizontal: true, IsPossible: true), Marks.Preview);
            Page.UpdateSplitHover(new Point(238, 87));
            Assert.AreEqual(new SplitPreview(new Point(240, 90), IsHorizontal: false, IsPossible: true), Marks.Preview);
            Page.UpdateSplitHover(new Point(300, 300));
            Assert.IsNull(Marks.Preview);
            Assert.AreEqual(before, Text);

            Split(238, 87);
            Assert.AreEqual((new Point(240, 90), false), Marks.Marks.Single());
            _editor.CurrentEditMode = EditMode.Connect;
            Assert.IsFalse(Marks.IsActive);
        }

        [TestMethod]
        public void Neue_Stuecke_rasten_im_Raster_ein()
        {
            LoadStraight();
            Split(207, 40);
            AssertRoutes("80,40 210,40 400,40");
            Move(300, 40, 300, 77);
            AssertRoutes("80,40 210,40 210,80 400,80 400,40");
        }

        [TestMethod]
        public void Boegen_bleiben_an_geteilten_Leitungen()
        {
            Load([(GateType.DIn, 0, 0), (GateType.Or, 400, 200), (GateType.DIn, 0, 100), (GateType.Or, 400, 80)],
                new NetDocument { Segments = [Wire(PinOf(0, 0), PinOf(1, 1), (80, 40), (240, 40), (240, 240), (400, 240))] },
                new NetDocument { Segments = [Wire(PinOf(2, 0), PinOf(3, 1), (80, 140), (320, 140), (320, 120), (400, 120))] });
            Assert.AreEqual("240,140", Hops());

            // Genau auf der Kreuzung
            Split(240, 140);
            Assert.AreEqual("240,140", Hops());
            _editor.Undo();

            Split(200, 140);
            Split(240, 90);
            Assert.AreEqual("240,140", Hops());

            Move(280, 140, 280, 170);
            Assert.AreEqual("240,170", Hops(), string.Join(" | ", Routes()));
            Move(240, 200, 270, 200);
            Assert.AreEqual("270,170", Hops());
        }

        private string Hops()
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.DataBind);
            return string.Join(" ", Canvas.Children.OfType<WireLine>().SelectMany(line => line.Hops.Select(hop =>
            {
                Point a = line.Route[hop.LegIndex], b = line.Route[hop.LegIndex + 1];
                return a.Y == b.Y ? $"{hop.First},{a.Y}" : $"{a.X},{hop.First}";
            })));
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Esc_und_Rechtsklick_beenden_das_Werkzeug(bool byEscape)
        {
            LoadStraight();
            Page.UpdateSplitHover(new Point(200, 40));

            if (byEscape)
                _editor.HandleEscape();
            else
                Page.Viewport.Surface.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right) { RoutedEvent = UIElement.MouseRightButtonDownEvent });

            Assert.AreEqual(EditMode.Select, _editor.CurrentEditMode);
            Assert.IsFalse(Marks.IsActive);
            Assert.IsFalse(_editor.CanUndo);
        }

        [TestMethod]
        public void Klick_auf_ein_Gatter_teilt_nichts()
        {
            LoadStraight();
            Gates[0].RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });
            Assert.IsFalse(_editor.CanUndo);
            Assert.AreEqual(EditMode.SplitWire, _editor.CurrentEditMode);
        }

        /// <summary>
        /// Zufällige Bedienfolgen: Alle Leitungen bleiben rechtwinklig und verbunden, der Stand gleicht dem neu geladenen,
        /// und Undo/Redo treffen jeden Zwischenstand genau.
        /// </summary>
        [TestMethod]
        public void Zufaellige_Bedienfolgen_bleiben_stimmig()
        {
            for (int seed = 0; seed < 15; seed++)
            {
                var random = new Random(seed);
                LoadBranched();
                string connections = Connections();
                List<string> states = [Text];

                for (int step = 0; step < 25; step++)
                {
                    int action = random.Next(5);
                    var document = _editor.ExportProject().Pages[0];
                    var points = document.Nets.SelectMany(n => n.Segments).ToList()[random.Next(3)].Points;
                    int leg = random.Next(points.Count - 1);
                    double t = random.NextDouble();
                    var on = new Point(points[leg].X + t * (points[leg + 1].X - points[leg].X), points[leg].Y + t * (points[leg + 1].Y - points[leg].Y));
                    var target = on + new Vector(random.Next(-12, 13) * 5, random.Next(-12, 13) * 5);

                    if (action < 2)
                    {
                        _editor.CurrentEditMode = EditMode.SplitWire;
                        string shape = string.Join(" ", Routes().Select(Corners));
                        Page.HandleSplitAtPoint(on);
                        Assert.AreEqual(shape, string.Join(" ", Routes().Select(Corners)), $"Teilen, Folge {seed}, Schritt {step}");
                    }
                    else if (action < 4)
                    {
                        Move(on.X, on.Y, target.X, target.Y);
                    }
                    else
                    {
                        MoveGate(random.Next(3), random.Next(-6, 7) * 5, random.Next(-6, 7) * 5);
                    }

                    string where = $"Folge {seed}, Schritt {step}: {string.Join(" | ", Routes())}";
                    Assert.AreEqual(connections, Connections(), where);
                    AssertOrthogonal(where);
                    if (Text != states[^1])
                        states.Add(Text);
                    if (step % 5 == 0)
                        AssertSurvivesReload();
                }

                for (int i = states.Count - 2; i >= 0; i--)
                {
                    _editor.Undo();
                    Assert.AreEqual(states[i], Text, $"Undo, Folge {seed}");
                }

                for (int i = 1; i < states.Count; i++)
                {
                    _editor.Redo();
                    Assert.AreEqual(states[i], Text, $"Redo, Folge {seed}");
                }
            }
        }

        /// <summary>Verlauf ohne Teilungsstellen.</summary>
        private static string Corners(string route)
        {
            var points = route.Split(' ').Select(Point.Parse).ToList();
            ViewModels.Routing.OrthogonalRouter.Simplify(points);
            return string.Join(" ", points);
        }

        private void AssertOrthogonal(string message)
        {
            foreach (var line in Canvas.Children.OfType<WireLine>())
            {
                for (int i = 0; i < line.Route.Count - 1; i++)
                {
                    Vector leg = line.Route[i + 1] - line.Route[i];
                    Assert.IsTrue(Math.Abs(leg.X) < 0.01 || Math.Abs(leg.Y) < 0.01, message);
                }
            }
        }
    }
}
