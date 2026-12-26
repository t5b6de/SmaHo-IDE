using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels.Settings;
using SmaHo_C_IDE.Views.Controls;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Kopieren, Ausschneiden und Einfügen über den tatsächlichen Editor, mit ersetzter Zwischenablage.</summary>
    [STATestClass]
    public class CopyPasteTests
    {
        private const int In = 0, And = 1, Delay = 2, Xor = 3;

        /// <summary>Mitte von Eingang und UND im Beispiel; Einfügen an dieser Stelle ergibt keinen Versatz.</summary>
        private static readonly Point InAndCenter = new(140, 41.5);

        private readonly FakeClipboard _clipboard = new();
        private readonly TabControl _tabs = new();
        private readonly SchematicEditor _editor;
        private Point? _mouse;

        public CopyPasteTests()
        {
            _editor = CreateEditor(_tabs);
            _editor.LoadProject(CreateSample());
        }

        private SchematicEditor CreateEditor(TabControl? tabs = null) => new(tabs ?? new TabControl())
        {
            Clipboard = _clipboard,
            GetMousePosition = _ => _mouse
        };

        private static GateDocument Gate(int key, GateType type, int? id, double x = 0, double y = 0) =>
            new() { Key = key, Type = type, Id = id, X = x, Y = y };

        private static GateDocument Flag(int key, GateType type, string? signal, double x = 0) =>
            new() { Key = key, Type = type, Signal = signal, X = x };

        private static ProjectDocument Project(params GateDocument[][] pages) => new()
        {
            Pages = pages.Select((gates, i) => new PageDocument { Title = $"Seite {i + 1}", Gates = [.. gates] }).ToList()
        };

        /// <summary>
        /// Netz 0: Eingang -> Verzweigungspunkt (140,40) -> UND und XOR. Netz 1: UND -> Verzögerung mit eigenen Knicken.
        /// Die Verzögerung liegt neben dem Raster. Seite 2 ist leer.
        /// </summary>
        private static ProjectDocument CreateSample()
        {
            static EndpointDocument Pin(int gate, int pin) => new() { Gate = gate, Pin = pin };
            static SegmentDocument Segment(EndpointDocument from, EndpointDocument to, params PointDocument[] points) =>
                new() { From = from, To = to, Points = [.. points] };
            var junction = new EndpointDocument { Junction = 0 };

            var project = Project(
                [
                    Gate(In, GateType.DIn, 7),
                    Gate(And, GateType.And, 3, 200, -20),
                    new GateDocument { Key = Delay, Type = GateType.DelayOnOff, Id = 0, X = 403, Y = 0, Time1 = 25, Time2 = 300 },
                    Gate(Xor, GateType.Xor, 4, 200, 200)
                ],
                []);
            project.IoNames = [new IoNameDocument { Type = GateType.DIn, Id = 7, Name = "Taster" }];
            project.Pages[0].Nets =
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
            ];
            return project;
        }

        private string Text => ProjectSerializer.Serialize(_editor.ExportProject());
        private List<GateDocument> GatesOf(int page) => _editor.ExportProject().Pages[page].Gates;

        private static void Select(SchematicEditor editor, params int[] gates)
        {
            var all = editor.CurrentPage.Viewport.Canvas.Children.OfType<LogicGateBaseControl>().ToList();
            editor.CurrentPage.Selection.Set(gates.Select(i => all[i]));
        }

        private void Copy(params int[] gates)
        {
            Select(_editor, gates);
            _editor.Copy();
        }

        private void Cut(params int[] gates)
        {
            Select(_editor, gates);
            _editor.Cut();
        }

        private void PasteAt(double x, double y)
        {
            _mouse = new Point(x, y);
            _editor.Paste(atMouse: true);
        }

        private void AssertStep(string before, string description)
        {
            string after = Text;
            Assert.AreNotEqual(before, after);
            Assert.AreEqual($"Rückgängig: {description}", _editor.UndoText);

            _editor.Undo();
            Assert.AreEqual(before, Text);
            _editor.Redo();
            Assert.AreEqual(after, Text);
        }

        /// <summary>Vergleicht Netze bis auf die Verschiebung und den Versatz der Gatterverweise.</summary>
        private static void AssertSameWires(IEnumerable<NetDocument> expected, IEnumerable<NetDocument> actual, Vector offset, Func<int, int> mapGate)
        {
            Assert.AreEqual(Describe(expected, offset, mapGate), Describe(actual, new Vector(), key => key));

            static string Describe(IEnumerable<NetDocument> nets, Vector move, Func<int, int> map) => string.Join("\n", nets.Select(n =>
                string.Join(" ", n.Junctions.Select(j => $"({j.X + move.X},{j.Y + move.Y})")) + ": " +
                string.Join(" | ", n.Segments.Select(s => $"{End(s.From, map)} -> {End(s.To, map)}: " +
                    string.Join(" ", s.Points.Select(p => $"{p.X + move.X},{p.Y + move.Y}"))))));

            static string End(EndpointDocument end, Func<int, int> map) =>
                end.Junction is int junction ? $"Knoten {junction}" : $"Gatter {map(end.Gate!.Value)} Pin {end.Pin}";
        }

        [TestMethod]
        public void Gleiche_Seite_mit_Einstellungen_Knicken_und_Verzweigung()
        {
            var original = _editor.ExportProject().Pages[0];
            string before = Text;
            Copy(In, And, Delay, Xor);
            Assert.AreEqual("4 Gatter kopiert.", _editor.StatusText);
            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.CanUndo);

            // Umfang des Beispiels: (0,-20) bis (483,303)
            PasteAt(1241.5, 641.5);

            var page = _editor.ExportProject().Pages[0];
            Assert.HasCount(8, page.Gates);
            var offset = new Vector(1000, 500);
            for (int i = 0; i < 4; i++)
            {
                Assert.AreEqual(new Point(original.Gates[i].X, original.Gates[i].Y) + offset, new Point(page.Gates[i + 4].X, page.Gates[i + 4].Y));
                Assert.AreEqual(original.Gates[i].Type, page.Gates[i + 4].Type);
            }

            Assert.AreEqual((ushort?)25, page.Gates[6].Time1);
            Assert.AreEqual((ushort?)300, page.Gates[6].Time2);
            CollectionAssert.AreEqual(new int?[] { 0, 0, 1, 1 }, page.Gates.Skip(4).Select(g => g.Id).ToList());
            AssertSameWires(original.Nets, page.Nets.Skip(2), offset, key => key + 4);
            AssertStep(before, "Auswahl eingefügt");
        }

        [TestMethod]
        public void Eingefuegtes_ist_ausgewaehlt_und_laesst_sich_gleich_verschieben()
        {
            Copy(In, And);
            _editor.CurrentEditMode = EditMode.Connect;
            PasteAt(1140, 541.5);

            Assert.AreEqual(EditMode.Select, _editor.CurrentEditMode);
            var selection = _editor.CurrentPage.Selection;
            Assert.HasCount(2, selection.Gates);
            Assert.HasCount(1, selection.Wires.Segments);

            var gate = selection.Gates[1];
            Point start = gate.ViewModel.CurrentPosition;
            gate.BeginDrag(new Point(5, 5), new Point(0, 0));
            gate.DragTo(start + new Vector(55, 25), new Point(50, 20));
            gate.CompleteDrag();

            var gates = GatesOf(0);
            Assert.AreEqual(new Point(1050, 520), new Point(gates[4].X, gates[4].Y));
            Assert.AreEqual(new Point(1250, 500), new Point(gates[5].X, gates[5].Y));
        }

        [TestMethod]
        public void Abzweig_nach_aussen_entfaellt_samt_Verzweigungspunkt()
        {
            Copy(In, And);
            _tabs.SelectedIndex = 1;
            PasteAt(InAndCenter.X, InAndCenter.Y);

            var net = _editor.ExportProject().Pages[1].Nets.Single();
            Assert.IsEmpty(net.Junctions);
            CollectionAssert.AreEqual(
                new PointDocument[] { new(80, 40), new(140, 40), new(140, 0), new(200, 0) },
                net.Segments.Single().Points);
        }

        [TestMethod]
        public void Kopie_eines_Teils_entspricht_dem_Loeschen_des_Rests()
        {
            foreach (int[] part in new int[][] { [In, And], [And, Xor], [In, Delay], [And, Delay], [In, And, Xor], [Xor] })
            {
                _editor.LoadProject(CreateSample());
                Copy(part);
                var copied = ProjectSerializer.DeserializeFragment(_clipboard.Text!).Content!;

                Select(_editor, [.. Enumerable.Range(0, 4).Except(part)]);
                _editor.DeleteSelection();
                var remaining = _editor.ExportProject().Pages[0];

                AssertSameWires(remaining.Nets, copied.Nets, new Vector(), key => key);
            }
        }

        [TestMethod]
        public void Gruppe_rastet_als_Ganzes_ein()
        {
            Copy(And, Delay);
            PasteAt(1003.3, 507.7);

            var gates = GatesOf(0);
            Assert.AreEqual(0, gates[4].X % 10);
            Assert.AreEqual(0, gates[4].Y % 10);
            Assert.AreEqual(203, gates[5].X - gates[4].X, 1e-9);
            Assert.AreEqual(20, gates[5].Y - gates[4].Y, 1e-9);
        }

        [TestMethod]
        public void Ohne_Mausposition_in_der_Mitte_des_Ausschnitts()
        {
            var viewport = _editor.CurrentPage.Viewport;
            viewport.Measure(new Size(817, 617));
            viewport.Arrange(new Rect(0, 0, 817, 617));
            viewport.ZoomToCenter(2);
            viewport.ScrollBy(2000, 1000);
            Point center = viewport.VisibleCenter;
            Copy(Xor);

            _mouse = null;
            _editor.Paste(atMouse: true);
            _mouse = new Point(5000, 5000);
            _editor.Paste(atMouse: false);

            foreach (var gate in GatesOf(0).Skip(4))
            {
                Assert.AreEqual(center.X, gate.X + 40, 5);
                Assert.AreEqual(center.Y, gate.Y + 51.5, 5);
            }
        }

        [TestMethod]
        public void Andere_Seite_laesst_die_erste_unveraendert()
        {
            string firstPage = ProjectSerializer.SerializePage(_editor.ExportProject().Pages[0]);
            Copy(And, Delay);
            _tabs.SelectedIndex = 1;
            string before = Text;
            PasteAt(0, 0);

            Assert.AreEqual(firstPage, ProjectSerializer.SerializePage(_editor.ExportProject().Pages[0]));
            CollectionAssert.AreEqual(new int?[] { 0, 1 }, GatesOf(1).Select(g => g.Id).ToList());
            Assert.HasCount(1, _editor.ExportProject().Pages[1].Nets);
            AssertStep(before, "Auswahl eingefügt");
        }

        [TestMethod]
        public void Anderes_Projekt_behaelt_freie_Ports_und_eigene_Portnamen()
        {
            Copy(In, And, Delay, Xor);
            var other = CreateEditor();
            other.Paste(atMouse: false);

            var project = other.ExportProject();
            Assert.HasCount(4, project.Pages[0].Gates);
            Assert.HasCount(2, project.Pages[0].Nets);
            Assert.AreEqual(7, project.Pages[0].Gates[In].Id);
            Assert.IsEmpty(project.IoNames);
            Assert.AreEqual("4 Gatter eingefügt.", other.StatusText);
            Assert.AreEqual(StatusSeverity.Info, other.StatusSeverity);
        }

        [TestMethod]
        public void Undo_und_Redo_ueber_mehrere_Einfuegungen()
        {
            string before = Text;
            Copy(In, And);
            PasteAt(1000, 0);
            PasteAt(2000, 0);
            string after = Text;
            _editor.Undo();
            _editor.Undo();
            Assert.AreEqual(before, Text);
            _editor.Redo();
            _editor.Redo();
            Assert.AreEqual(after, Text);

            // Die IDs sind nach Undo/Redo richtig belegt
            PasteAt(3000, 0);
            var ids = GatesOf(0).Where(g => g.Type == GateType.DIn).Select(g => g.Id).ToList();
            CollectionAssert.AllItemsAreUnique(ids);
        }

        [TestMethod]
        public void Ausschneiden_und_Einfuegen_sind_je_ein_Schritt()
        {
            string before = Text;
            Cut(In, And);
            Assert.AreEqual("2 Gatter ausgeschnitten.", _editor.StatusText);
            Assert.HasCount(2, GatesOf(0));
            AssertStep(before, "Auswahl ausgeschnitten");

            _tabs.SelectedIndex = 1;
            string cut = Text;
            PasteAt(0, 0);
            Assert.AreEqual(7, GatesOf(1)[0].Id);
            Assert.AreEqual(StatusSeverity.Info, _editor.StatusSeverity);
            AssertStep(cut, "Auswahl eingefügt");
        }

        [TestMethod]
        public void Ohne_Auswahl_bleibt_die_Zwischenablage_unveraendert()
        {
            _clipboard.Text = "vorher";
            string before = Text;
            _editor.Copy();
            _editor.Cut();
            Assert.AreEqual("vorher", _clipboard.Text);
            Assert.AreEqual(before, Text);
            StringAssert.Contains(_editor.StatusText, "nichts ausgewählt");
        }

        [TestMethod]
        public void Waehrend_des_Ziehens_geschieht_nichts()
        {
            Copy(Xor);
            string? copied = _clipboard.Text;
            Select(_editor, In, And);
            var gate = _editor.CurrentPage.Selection.Gates[0];
            gate.BeginDrag(new Point(5, 5), new Point(0, 0));
            gate.DragTo(new Point(55, 55), new Point(50, 50));

            _editor.Copy();
            _editor.Cut();
            PasteAt(0, 0);

            Assert.AreEqual(copied, _clipboard.Text);
            Assert.AreEqual(4, _editor.CurrentPage.GateCount);
            Assert.IsTrue(gate.IsDragging);
        }

        [TestMethod]
        public void Gesperrte_Zwischenablage_wird_gemeldet_und_schneidet_nichts_aus()
        {
            string before = Text;
            _clipboard.IsLocked = true;
            foreach (var action in new Action[] { _editor.Copy, _editor.Cut, () => PasteAt(0, 0) })
            {
                Select(_editor, In, And);
                action();
                StringAssert.Contains(_editor.StatusText, "anderen Programm verwendet");
                Assert.AreEqual(StatusSeverity.Error, _editor.StatusSeverity);
            }

            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.CanUndo);
        }

        [TestMethod]
        public void Belegte_Ports_weichen_aus_ohne_freie_Wunschports_zu_nehmen()
        {
            // I5 ist im Ziel belegt, I0 frei und von einem anderen eingefügten Gatter gewünscht
            _editor.LoadProject(Project(
                [Gate(0, GateType.DIn, 5), Gate(1, GateType.DIn, 0), Gate(2, GateType.VOut, 5)],
                []));
            Copy(0, 1, 2);
            var other = CreateEditor();
            other.LoadProject(Project([Gate(0, GateType.DIn, 5)]));
            other.Paste(atMouse: false);

            var gates = other.ExportProject().Pages[0].Gates;
            CollectionAssert.AreEqual(new int?[] { 5, 1, 0, 5 }, gates.Select(g => g.Id).ToList());
            StringAssert.Contains(other.StatusText, "1 Port geändert");
            Assert.AreEqual(StatusSeverity.Warning, other.StatusSeverity);
        }

        [TestMethod]
        public void Portnamen_gehoeren_zum_Port_des_Zielprojekts()
        {
            Copy(In);
            var other = CreateEditor();
            var project = Project([[]]);
            project.IoNames = [new IoNameDocument { Type = GateType.DIn, Id = 7, Name = "Fenster" }];
            other.LoadProject(project);
            other.Paste(atMouse: false);

            Assert.AreEqual("Fenster", other.CurrentPage.IoGates.Single().PortName);
            Assert.HasCount(1, other.ExportProject().IoNames);
        }

        [TestMethod]
        public void Reichen_die_Plaetze_nicht_wird_nichts_eingefuegt()
        {
            var gates = Enumerable.Range(0, 43).Select(i => Gate(i, GateType.DelayOn, i))
                .Concat(Enumerable.Range(0, 29).Select(i => Gate(43 + i, GateType.Mds, i)))
                .Append(Gate(72, GateType.And, 0)).ToArray();
            _editor.LoadProject(Project(gates));
            string before = Text;

            Copy(0, 1, 2, 43, 44, 72);
            PasteAt(0, 0);

            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.CanUndo);
            Assert.AreEqual(StatusSeverity.Error, _editor.StatusSeverity);
            StringAssert.Contains(_editor.StatusText, "Verzögerungen: 3 benötigt, 2 frei");
            StringAssert.Contains(_editor.StatusText, "Modus-Schalter (MDS): 2 benötigt, 1 frei");
            Assert.IsFalse(_editor.StatusText.Contains("Standardgatter"));

            // Genau passend geht; die abgelehnten Versuche haben keine IDs verbraucht
            Copy(0, 1, 43);
            PasteAt(0, 0);
            Assert.AreEqual(76, _editor.CurrentPage.GateCount);
        }

        [TestMethod]
        public void Voller_Pool_laesst_sich_ausschneiden_und_wieder_einfuegen()
        {
            _editor.LoadProject(Project(Enumerable.Range(0, 45).Select(i => Gate(i, GateType.DelayOn, i)).ToArray()));
            _editor.SelectAll();
            _editor.Cut();
            PasteAt(0, 0);
            Assert.AreEqual(45, _editor.CurrentPage.GateCount);
        }

        [TestMethod]
        public void Kopierte_Quelle_wird_umbenannt_und_ihr_Ziel_folgt()
        {
            _editor.LoadProject(Project(
                [Flag(0, GateType.SignalSource, "Licht"), Flag(1, GateType.SignalTarget, "licht", 200)],
                [Flag(0, GateType.SignalTarget, "Licht")]));
            Copy(0, 1);
            PasteAt(0, 500);

            CollectionAssert.AreEqual(new[] { "Licht", "licht", "Licht (2)", "Licht (2)" }, GatesOf(0).Select(g => g.Signal).ToList());
            Assert.AreEqual("Licht", GatesOf(1)[0].Signal);
            StringAssert.Contains(_editor.StatusText, "\"Licht\" in \"Licht (2)\"");

            // Auch die Kopie der Kopie wird fortgezählt
            Copy(2);
            PasteAt(0, 900);
            Assert.AreEqual("Licht (3)", GatesOf(0)[4].Signal);
        }

        [TestMethod]
        public void Neuer_Signalname_meidet_offene_Ziele_und_andere_eingefuegte_Quellen()
        {
            _editor.LoadProject(Project(
                [Flag(0, GateType.SignalSource, "Licht"), Flag(1, GateType.SignalSource, "Licht (2)", 200)]));
            Copy(0, 1);
            var other = CreateEditor();
            other.LoadProject(Project([Flag(0, GateType.SignalSource, "LICHT"), Flag(1, GateType.SignalTarget, "Licht (3)", 200)]));
            other.Paste(atMouse: false);

            CollectionAssert.AreEqual(
                new[] { "LICHT", "Licht (3)", "Licht (4)", "Licht (2)" },
                other.ExportProject().Pages[0].Gates.Select(g => g.Signal).ToList());
        }

        [TestMethod]
        public void Quelle_behaelt_ihren_Namen_wenn_er_im_Ziel_frei_ist()
        {
            _editor.LoadProject(Project([Flag(0, GateType.SignalSource, "Licht"), Flag(1, GateType.SignalSource, null, 200)]));
            Copy(0, 1);
            var other = CreateEditor();
            other.Paste(atMouse: false);

            CollectionAssert.AreEqual(new[] { "Licht", null }, other.ExportProject().Pages[0].Gates.Select(g => g.Signal).ToList());
            Assert.AreEqual(StatusSeverity.Info, other.StatusSeverity);
        }

        [TestMethod]
        public void Ziel_ohne_mitkopierte_Quelle_verliert_den_Namen()
        {
            _editor.LoadProject(Project(
                [Flag(0, GateType.SignalSource, "Licht"), Flag(1, GateType.SignalTarget, "Licht", 200), Flag(2, GateType.SignalTarget, "Licht", 400)]));
            Copy(1);
            PasteAt(0, 500);
            Assert.IsNull(GatesOf(0)[3].Signal);
            StringAssert.Contains(_editor.StatusText, "1 Signal-Eingang braucht noch eine Quelle");

            Copy(1, 2);
            PasteAt(0, 900);
            StringAssert.Contains(_editor.StatusText, "2 Signal-Eingänge brauchen noch eine Quelle");
            Assert.AreEqual("Licht", GatesOf(0)[1].Signal);
        }

        [TestMethod]
        public void Ausgeschnittenes_Ziel_behaelt_den_Namen_nur_beim_ersten_Einfuegen()
        {
            _editor.LoadProject(Project([Flag(0, GateType.SignalSource, "Licht")], [Flag(0, GateType.SignalTarget, "Licht")], []));
            _tabs.SelectedIndex = 1;
            Cut(0);
            _tabs.SelectedIndex = 2;
            PasteAt(0, 0);
            PasteAt(0, 500);

            CollectionAssert.AreEqual(new[] { "Licht", null }, GatesOf(2).Select(g => g.Signal).ToList());
        }

        [TestMethod]
        public void Ausgeschnittenes_Ziel_ohne_Quelle_im_Projekt_verliert_den_Namen()
        {
            _editor.LoadProject(Project([Flag(0, GateType.SignalSource, "Licht"), Flag(1, GateType.SignalTarget, "Licht", 200)]));
            Cut(1);
            Select(_editor, 0);
            _editor.DeleteSelection();
            PasteAt(0, 0);
            Assert.IsNull(GatesOf(0).Single().Signal);
        }

        [TestMethod]
        public void Ausschneiden_wirkt_im_anderen_Projekt_wie_Kopieren()
        {
            var project = Project([Flag(0, GateType.SignalSource, "Licht"), Flag(1, GateType.SignalTarget, "Licht", 200)]);
            _editor.LoadProject(project);
            var other = CreateEditor();
            other.LoadProject(project);
            Cut(1);

            other.Paste(atMouse: false);
            Assert.IsNull(other.ExportProject().Pages[0].Gates[2].Signal);

            // Im eigenen Projekt ist es danach noch das erste Mal
            PasteAt(0, 0);
            Assert.AreEqual("Licht", GatesOf(0)[1].Signal);

            Cut(1);
            _editor.LoadProject(project);
            PasteAt(0, 0);
            Assert.IsNull(GatesOf(0)[2].Signal);
        }

        [TestMethod]
        public void Abgelehntes_Einfuegen_verbraucht_das_Ausschneiden_nicht()
        {
            _editor.LoadProject(Project([Flag(0, GateType.SignalSource, "Licht"), Flag(1, GateType.SignalTarget, "Licht", 200)]));
            Cut(1);
            _clipboard.IsLocked = true;
            PasteAt(0, 0);
            _clipboard.IsLocked = false;
            PasteAt(0, 0);
            Assert.AreEqual("Licht", GatesOf(0)[1].Signal);
        }

        [TestMethod]
        public void Ausgeschnittene_Quelle_verbindet_sich_wieder_mit_ihren_Zielen()
        {
            _editor.LoadProject(Project([Flag(0, GateType.SignalSource, "Licht")], [Flag(0, GateType.SignalTarget, "Licht")]));
            Cut(0);
            StringAssert.Contains(_editor.StatusText, "\"Licht\"");
            PasteAt(0, 0);
            Assert.AreEqual("Licht", GatesOf(0)[0].Signal);
            Assert.IsTrue(_editor.CurrentPage.SignalFlags.Single().HasCounterparts);
        }

        [TestMethod]
        public void Einfuegen_nach_zurueckgenommenem_Ausschneiden_benennt_die_Quelle_um()
        {
            _editor.LoadProject(Project([Flag(0, GateType.SignalSource, "Licht"), Flag(1, GateType.SignalTarget, "Licht", 200)]));
            Cut(0, 1);
            _editor.Undo();
            PasteAt(0, 500);
            CollectionAssert.AreEqual(new[] { "Licht", "Licht", "Licht (2)", "Licht (2)" }, GatesOf(0).Select(g => g.Signal).ToList());
        }

        [TestMethod]
        public void Eingefuegte_Gatter_reagieren_wie_platzierte()
        {
            Copy(Delay);
            PasteAt(1000, 500);
            int dialogs = 0;
            _editor.CurrentPage.ShowSettingsDialog = (settings, _) =>
            {
                Assert.IsInstanceOfType<DelayGateSettingsViewModel>(settings);
                dialogs++;
                return false;
            };
            var gate = _editor.CurrentPage.Selection.Gates.Single();
            foreach (int clicks in new[] { 1, 2 })
            {
                var args = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
                {
                    RoutedEvent = System.Windows.Input.Mouse.MouseDownEvent
                };
                typeof(System.Windows.Input.MouseButtonEventArgs).GetProperty(nameof(args.ClickCount))!.SetValue(args, clicks);
                gate.RaiseEvent(args);
            }

            Assert.AreEqual(1, dialogs);
        }

        private static string Fragment(string gates, string nets = "") =>
            $$"""{ "formatVersion": {{ProjectDocument.CurrentFormatVersion}}, "content": { "gates": [ {{gates}} ], "nets": [ {{nets}} ] } }""";

        private const string TwoGates = """{ "key": 0, "type": "And", "id": 0 }, { "key": 1, "type": "And", "id": 1, "x": 200 }""";

        public static IEnumerable<object?[]> InvalidContents =>
        [
            [null],
            [""],
            ["Hallo"],
            ["{}"],
            ["""{ "formatVersion": 999, "content": "neu" }"""],
            [ProjectSerializer.Serialize(ProjectDocument.CreateEmpty())],
            [Fragment("")],
            [Fragment("null")],
            [Fragment("""{ "type": "None", "id": 0 }""")],
            [Fragment("""{ "type": "Mds, SignalTarget", "id": 0 }""")],
            [Fragment("""{ "type": "And" }""")],
            [Fragment("""{ "type": "And", "id": 1000 }""")],
            [Fragment("""{ "type": "DIn", "id": -1 }""")],
            [Fragment("""{ "type": "DIn", "id": 3 }, { "key": 1, "type": "DIn", "id": 3 }""")],
            [Fragment("""{ "type": "And", "id": 0 }, { "type": "And", "id": 1 }""")],
            [Fragment("""{ "type": "DelayOn", "id": 0, "time1": 60000 }""")],
            [Fragment("""{ "type": "SignalSource", "id": 1 }""")],
            [Fragment("""{ "type": "SignalSource", "signal": "a" }, { "key": 1, "type": "SignalSource", "signal": "A" }""")],
            [Fragment("""{ "type": "And", "id": 0, "x": 1e308 }""")],
            [Fragment("""{ "type": "And", "id": 0, "signal": "\ud800" }""")],
            [Fragment(TwoGates, """{ "segments": [] }""")],
            [Fragment(TwoGates, """{ "segments": [ { "from": { "gate": 0, "pin": 4 }, "to": { "gate": 9, "pin": 0 } } ] }""")],
            [Fragment(TwoGates, """{ "segments": [ { "from": { "gate": 0, "pin": 4 }, "to": { "gate": 1, "pin": 4 } } ] }""")],
            [Fragment(TwoGates, """{ "segments": [ { "from": { "gate": 0, "pin": 4 }, "to": { "gate": 1, "pin": 0 }, "points": "1e300,0 0,0" } ] }""")],
        ];

        [TestMethod]
        [DynamicData(nameof(InvalidContents))]
        public void Ungueltiger_Inhalt_wird_abgelehnt(string? content)
        {
            string before = Text;
            _clipboard.Text = content;
            PasteAt(0, 0);

            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.CanUndo);
            Assert.AreNotEqual("Bereit.", _editor.StatusText);
            Assert.AreEqual(content == null ? StatusSeverity.Info : StatusSeverity.Error, _editor.StatusSeverity);
        }

        [TestMethod]
        public void Neuere_Version_wird_verstaendlich_abgelehnt()
        {
            _clipboard.Text = $$"""{ "formatVersion": {{ProjectDocument.CurrentFormatVersion + 1}}, "content": 1 }""";
            PasteAt(0, 0);
            StringAssert.Contains(_editor.StatusText, "neueren Programmversion");
        }

        [TestMethod]
        public void Eigenes_Format_uebersteht_Umlaute_und_aufgefuellte_Nullbytes()
        {
            var data = WindowsSchematicClipboard.CreateData("Küche");
            CollectionAssert.AreEqual(new[] { WindowsSchematicClipboard.FormatName }, data.GetFormats());
            Assert.AreEqual("Küche", WindowsSchematicClipboard.ReadData(data));

            var padded = new MemoryStream([.. Encoding.UTF8.GetBytes("Küche"), 0, 0, 0]);
            Assert.AreEqual("Küche", WindowsSchematicClipboard.ReadData(new DataObject(WindowsSchematicClipboard.FormatName, padded)));

            Assert.IsNull(WindowsSchematicClipboard.ReadData(new DataObject(DataFormats.UnicodeText, "Text")));
            Assert.ThrowsExactly<InvalidDataException>(
                () => WindowsSchematicClipboard.ReadData(new DataObject(WindowsSchematicClipboard.FormatName, 42)));
        }
    }
}
