using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels.Routing;
using SmaHo_C_IDE.Views.Controls;
using SmaHo_C_IDE.Views.Controls.Routing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Leitungen zeichnen: Verlauf und Vorschau in beiden Zeichenarten sowie Bögen an Kreuzungen.</summary>
    [STATestClass]
    public class WireDrawingTests
    {
        private readonly TabControl _tabs = new();
        private readonly SchematicEditor _editor;
        private readonly FakeClipboard _clipboard = new();

        public WireDrawingTests()
        {
            _editor = new SchematicEditor(_tabs) { Clipboard = _clipboard };
        }

        private EditorPage Page => _editor.CurrentPage;
        private Canvas Canvas => Page.Viewport.Canvas;
        private List<LogicGateBaseControl> Gates => Canvas.Children.OfType<LogicGateBaseControl>().ToList();
        private string Text => ProjectSerializer.Serialize(_editor.ExportProject());
        private List<Point> Preview => Canvas.Children.OfType<Polyline>().Single().Points.ToList();

        private void Load(params (GateType Type, double X, double Y)[] gates)
        {
            _editor.LoadProject(new ProjectDocument
            {
                Pages =
                [
                    new PageDocument
                    {
                        Title = "Seite",
                        Gates = gates.Select((g, i) => new GateDocument { Key = i, Type = g.Type, Id = i, X = g.X, Y = g.Y }).ToList()
                    }
                ]
            });
            _editor.CurrentEditMode = EditMode.Connect;
        }

        private Point Pin(int gate, int pin)
        {
            var viewModel = Gates[gate].ViewModel;
            return viewModel.CurrentPosition + (Vector)viewModel.Anchors[pin];
        }

        private void StartByClick(Point start)
        {
            Page.HandleStartWireDrag(start);
            Page.HandleWireMouseUp(start);
        }

        /// <summary>Zeichnet per Klick oder Ziehen und gibt die letzte Vorschau zurück.</summary>
        private List<Point> Draw(Point start, Point end, bool byClick)
        {
            if (byClick)
                StartByClick(start);
            else
                Page.HandleStartWireDrag(start);

            Page.UpdateConnectHoverAndDrag(end);
            var preview = Preview;
            if (byClick)
                Page.HandleRoutingClick(end, 1);
            else
                Page.HandleWireMouseUp(end);

            Assert.IsFalse(Page.IsOperationRunning);
            return preview;
        }

        private List<Point> LastRoute() =>
            _editor.ExportProject().Pages[0].Nets[^1].Segments[^1].Points.Select(p => new Point(p.X, p.Y)).ToList();

        private static void AssertRoute(List<Point> actual, params Point[] expected) =>
            CollectionAssert.AreEqual(expected, actual, string.Join(" ", actual));

        /// <summary>Berechnet ausstehende Bögen wie vor dem nächsten Zeichnen.</summary>
        private static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.DataBind);

        /// <summary>Alle Bögen als "waagerecht? Stelle auf der Leitung, Lage der Leitung".</summary>
        private List<(bool IsHorizontal, double At, double Position)> Hops()
        {
            Pump();
            return Canvas.Children.OfType<WireLine>()
                .SelectMany(line => line.Hops.Select(hop =>
                {
                    Point a = line.Route[hop.LegIndex], b = line.Route[hop.LegIndex + 1];
                    return a.Y == b.Y ? (true, hop.First, a.Y) : (false, hop.First, a.X);
                }))
                .Order()
                .ToList();
        }

        private void AssertHops(params (bool, double, double)[] expected)
        {
            var actual = Hops();
            CollectionAssert.AreEqual(expected, actual, string.Join(" ", actual));
        }

        [TestMethod]
        [DataRow(true, false)]
        [DataRow(true, true)]
        [DataRow(false, false)]
        [DataRow(false, true)]
        public void Pin_zu_Pin_knickt_in_der_Mitte(bool byClick, bool fromInput)
        {
            Load((GateType.DIn, 0, 0), (GateType.Or, 200, 100));
            Point output = Pin(0, 0), input = Pin(1, 1);

            var preview = fromInput ? Draw(input, output, byClick) : Draw(output, input, byClick);
            Point[] expected = [new(80, 40), new(140, 40), new(140, 140), new(200, 140)];
            if (fromInput)
                Array.Reverse(expected);

            AssertRoute(preview, expected);
            AssertRoute(LastRoute(), expected);
        }

        [TestMethod]
        public void Eigene_Ecken_bleiben_wie_gezeichnet()
        {
            Load((GateType.DIn, 0, 0), (GateType.Or, 200, 100));
            StartByClick(Pin(0, 0));
            Page.UpdateConnectHoverAndDrag(new Point(110, 40));
            AssertRoute(Preview, new(80, 40), new(110, 40));
            Page.HandleRoutingClick(new Point(110, 40), 1);

            Page.UpdateConnectHoverAndDrag(Pin(1, 1));
            var preview = Preview;
            AssertRoute(preview, new(80, 40), new(110, 40), new(110, 140), new(200, 140));
            Page.HandleRoutingClick(Pin(1, 1), 1);
            AssertRoute(LastRoute(), [.. preview]);
        }

        [TestMethod]
        public void Nach_Entfernen_der_einzigen_Ecke_gilt_wieder_die_Mitte()
        {
            Load((GateType.DIn, 0, 0), (GateType.Or, 200, 100));
            StartByClick(Pin(0, 0));
            Page.HandleRoutingClick(new Point(110, 40), 1);
            Assert.IsTrue(Page.RemoveLastCorner());
            Page.UpdateConnectHoverAndDrag(Pin(1, 1));
            AssertRoute(Preview, new(80, 40), new(140, 40), new(140, 140), new(200, 140));
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Senkrechtes_Stueck_weicht_fremden_Pins_aus(bool byClick)
        {
            // Mitte = 240, dort liegen die Eingänge des UND
            Load((GateType.DIn, 0, 0), (GateType.And, 240, 100), (GateType.Or, 400, 200));
            Point[] expected = [new(80, 40), new(230, 40), new(230, 220), new(400, 220)];
            AssertRoute(Draw(Pin(0, 0), Pin(2, 0), byClick), expected);
            AssertRoute(LastRoute(), expected);
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Ausweichstelle_liegt_nicht_auf_einer_vorhandenen_Leitung(bool byClick)
        {
            Load((GateType.DIn, 0, 0), (GateType.And, 240, 100), (GateType.Or, 400, 200), (GateType.DIn, 0, -100), (GateType.Or, 400, 300));
            Draw(Pin(0, 0), Pin(2, 0), byClick);
            Assert.AreEqual(220, Draw(Pin(3, 0), Pin(4, 0), byClick)[1].X);
            Assert.AreEqual(220, LastRoute()[1].X);
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Ohne_sinnvolle_Alternative_bleibt_es_bei_der_Mitte(bool byClick)
        {
            // Zwischen den Enden ist kein Platz neben den Pins des UND; der eigene Pin wird trotzdem waagerecht verlassen
            Load((GateType.DIn, 0, 0), (GateType.And, 90, 100), (GateType.Or, 100, 300));
            Assert.AreEqual(90, Draw(Pin(0, 0), Pin(2, 0), byClick)[1].X);
        }

        [TestMethod]
        public void Klick_auf_Leitung_meidet_Nachbarpins_des_Startpins()
        {
            // Senkrechte Leitung bei 140; der einfache Winkel liefe an den übrigen Eingängen des ODER entlang
            Load((GateType.DIn, 0, 0), (GateType.Or, 200, 200), (GateType.Or, 200, 0));
            Draw(Pin(0, 0), Pin(1, 0), byClick: true);
            var preview = Draw(Pin(2, 0), new Point(140, 130), byClick: true);
            Assert.IsTrue(preview.Zip(preview.Skip(1)).All(leg => leg.First.X != leg.Second.X || leg.First.X != 200), string.Join(" ", preview));
        }

        [TestMethod]
        public void Geladene_Leitung_neben_fremden_Pins_bleibt_unveraendert()
        {
            Load((GateType.DIn, 0, 0), (GateType.And, 240, 100), (GateType.Or, 400, 200));
            var document = _editor.ExportProject();
            document.Pages[0].Nets.Add(new NetDocument
            {
                Segments =
                [
                    new SegmentDocument
                    {
                        From = new EndpointDocument { Gate = 0, Pin = 0 },
                        To = new EndpointDocument { Gate = 2, Pin = 0 },
                        Points = [new(80, 40), new(240, 40), new(240, 220), new(400, 220)]
                    }
                ]
            });
            _editor.LoadProject(document);
            AssertRoute(LastRoute(), new(80, 40), new(240, 40), new(240, 220), new(400, 220));
        }

        /// <summary>
        /// Leitung a (Netz 0) senkrecht bei 190, darüber b (Netz 1) waagerecht auf 140, darüber der Abzweig c (Netz 0)
        /// senkrecht bei 290. Das Alter ergibt sich hier nicht aus der Reihenfolge der Netze.
        /// </summary>
        private void DrawInterleaved()
        {
            Load((GateType.DIn, 0, 0), (GateType.Or, 300, 220), (GateType.DIn, 0, 100), (GateType.Or, 600, 120), (GateType.Or, 500, 320));
            Draw(Pin(0, 0), Pin(1, 0), byClick: true);
            Draw(Pin(2, 0), Pin(3, 0), byClick: true);
            Draw(Pin(0, 0), Pin(4, 0), byClick: true);
        }

        private static readonly (bool, double, double)[] Interleaved = [(false, 140, 290), (true, 190, 140)];

        [TestMethod]
        public void Zuletzt_gezeichnete_Leitung_bekommt_den_Bogen()
        {
            DrawInterleaved();
            AssertHops(Interleaved);
        }

        [TestMethod]
        public void Boegen_folgen_Undo_und_Redo()
        {
            DrawInterleaved();
            _editor.Undo();
            AssertHops((true, 190, 140));
            _editor.Undo();
            AssertHops();
            _editor.Redo();
            _editor.Redo();
            AssertHops(Interleaved);
        }

        [TestMethod]
        public void Boegen_folgen_beim_Ziehen_und_Abbrechen()
        {
            DrawInterleaved();
            _editor.CurrentEditMode = EditMode.Select;
            Page.HandleSelectMouseDown(new Point(190, 100));
            Page.HandleSelectMouseMove(new Point(230, 100));
            AssertHops((false, 140, 290), (true, 230, 140));

            _editor.HandleEscape();
            AssertHops(Interleaved);
        }

        [TestMethod]
        public void Boegen_folgen_beim_Verschieben_und_Loeschen()
        {
            DrawInterleaved();
            _editor.CurrentEditMode = EditMode.Select;

            // Beide Enden von b auf Höhe 100
            Page.Selection.Set([Gates[2], Gates[3]]);
            var gate = Gates[2];
            gate.BeginDrag(new Point(5, 5), new Point(0, 0));
            gate.DragTo(new Point(5, 65), new Point(0, -40));
            AssertHops((false, 100, 290), (true, 190, 100));
            gate.CompleteDrag();
            AssertHops((false, 100, 290), (true, 190, 100));

            _editor.DeleteSelection();
            AssertHops();
            _editor.Undo();
            AssertHops((false, 100, 290), (true, 190, 100));
        }

        [TestMethod]
        public void Eingefuegte_Leitungen_haben_eigene_Boegen()
        {
            DrawInterleaved();
            _editor.CurrentEditMode = EditMode.Select;
            _editor.SelectAll();
            _editor.Copy();
            _editor.Paste(atMouse: false);
            var both = Hops();
            Assert.IsGreaterThanOrEqualTo(4, both.Count);

            _editor.Undo();
            AssertHops(Interleaved);
            _editor.Redo();
            CollectionAssert.AreEqual(both, Hops());
        }

        [TestMethod]
        public void Boegen_stehen_nicht_in_der_Projektdatei()
        {
            DrawInterleaved();
            string before = Text;
            Pump();
            Assert.AreEqual(before, Text);

            // Ohne das Alter entscheidet die Reihenfolge in der Datei: Netz 1 mit Leitung b liegt oben
            _editor.LoadProject(ProjectSerializer.Deserialize(before));
            Assert.AreEqual(before, Text);
            AssertHops((true, 190, 140), (true, 290, 140));
        }

        [TestMethod]
        public void Bogen_ist_gezeichnet_aber_fuer_die_Maus_unsichtbar()
        {
            DrawInterleaved();
            using var window = new HwndSource(new HwndSourceParameters("Test", 800, 600) { WindowStyle = 0 }) { RootVisual = _tabs };
            _tabs.UpdateLayout();
            Pump();
            _tabs.UpdateLayout();

            var line = Canvas.Children.OfType<WireLine>().Single(l => l.Hops.Any(h => h.First == 190));
            Assert.AreEqual(136, line.RenderedGeometry.Bounds.Top, 0.01);
            Assert.AreEqual(140, line.RenderedGeometry.Bounds.Bottom, 0.01);

            Assert.IsNull(VisualTreeHelper.HitTest(line, new Point(190, 136)));
            Assert.IsNotNull(VisualTreeHelper.HitTest(line, new Point(190, 140)));
        }

        [TestMethod]
        public void Bogen_uebernimmt_Farbe_und_Staerke_der_Hervorhebung()
        {
            DrawInterleaved();
            _editor.CurrentEditMode = EditMode.Select;
            Page.HandleSelectMouseDown(new Point(150, 140));
            var line = Canvas.Children.OfType<WireLine>().Single(l => l.StrokeThickness == 3);
            Assert.AreEqual(Colors.DodgerBlue, ((SolidColorBrush)line.Stroke).Color);
            Pump();
            Assert.HasCount(1, line.Hops);
        }
    }
}
