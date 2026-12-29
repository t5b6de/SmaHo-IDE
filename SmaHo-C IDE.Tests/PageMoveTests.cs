using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.Views.Controls;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Umsortieren von Seiten über Reiter und Kontextmenü, in einem unsichtbaren Fenster mit echtem Layout.</summary>
    [STATestClass]
    public class PageMoveTests
    {
        private readonly TabControl _tabs = new();
        private readonly SchematicEditor _editor;
        private HwndSource _window = null!;

        public PageMoveTests()
        {
            _editor = new SchematicEditor(_tabs);
        }

        [TestInitialize]
        public void Open()
        {
            _window = new HwndSource(new HwndSourceParameters("Test", 800, 600) { WindowStyle = 0 })
            {
                RootVisual = new AdornerDecorator { Child = _tabs }
            };
            Load("A", "B", "C", "D");
        }

        [TestCleanup]
        public void Close() => _window.Dispose();

        private PageTabDrag Drag => _editor.TabDrag;
        private string Text => ProjectSerializer.Serialize(_editor.ExportProject());
        private string Titles => string.Join(" ", _editor.ExportProject().Pages.Select(p => p.Title));

        private static void ProcessLayout() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        private static GateDocument Gate(int key, GateType type, int? id = null, string? signal = null) =>
            new() { Key = key, Type = type, Id = id, Signal = signal, X = key * 200 };

        private void Load(params string[] titles) => Load(titles.Select((title, i) =>
            new PageDocument { Title = title, Gates = [Gate(0, GateType.And, 2 * i), Gate(8 + i, GateType.And, 2 * i + 1)] }).ToArray());

        private void Load(params PageDocument[] pages)
        {
            _editor.LoadProject(new ProjectDocument { Pages = [.. pages] });
            ProcessLayout();
        }

        private TabItem Tab(int index) => (TabItem)_tabs.Items[index]!;
        private PageTabHeader Header(int index) => (PageTabHeader)Tab(index).Header;

        private Rect Area(int index) => new(Tab(index).TranslatePoint(new Point(), _tabs), Tab(index).RenderSize);

        private static Point LeftIn(Rect tab) => new(tab.Left + 3, tab.Top + tab.Height / 2);
        private static Point RightIn(Rect tab) => new(tab.Right - 3, tab.Top + tab.Height / 2);

        private void StartDrag(int index, Point target)
        {
            // Wie beim Drücken der Maustaste ist die Seite bereits ausgewählt, bevor gezogen wird
            Tab(index).Focus();
            ProcessLayout();
            var area = Area(index);
            Drag.Press(Tab(index), LeftIn(area) + new Vector(5, 0));
            Drag.MoveTo(target);
        }

        private void DragTo(int index, Point target)
        {
            StartDrag(index, target);
            Drag.Release();
            ProcessLayout();
        }

        private static void Click(MenuItem item) => item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

        private static MouseButtonEventArgs PressMouse(PageTabHeader header, int clickCount = 1)
        {
            var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent };
            typeof(MouseButtonEventArgs).GetProperty(nameof(args.ClickCount))!.SetValue(args, clickCount);
            ((UIElement)header.Content).RaiseEvent(args);
            return args;
        }

        private void AssertTabs(string titles, int selected)
        {
            Assert.AreEqual(titles, Titles);
            int count = titles.Split(' ').Length;
            Assert.AreEqual(count + 1, _tabs.Items.Count, "keine zusätzliche Seite");
            Assert.AreEqual("+", Tab(count).Header);
            Assert.AreEqual(titles, string.Join(" ", Enumerable.Range(0, count).Select(i => Header(i).Title)));
            Assert.AreEqual(selected, _tabs.SelectedIndex);
            Assert.AreSame(Tab(selected).Content, _editor.CurrentPage.Viewport);
            Assert.IsTrue(_editor.CurrentPage.EditState.IsActivated);
            Assert.IsNull(Drag.MarkerArea);
        }

        [TestMethod]
        [DataRow(0, 2, false, "B A C D", 1)]
        [DataRow(0, 2, true, "B C A D", 2)]
        [DataRow(0, 3, true, "B C D A", 3)]
        [DataRow(3, 0, false, "D A B C", 0)]
        [DataRow(2, 1, false, "A C B D", 1)]
        [DataRow(1, 2, true, "A C B D", 2)]
        public void Ziehen_ist_ein_Schritt(int from, int over, bool rightHalf, string expected, int position)
        {
            _tabs.SelectedIndex = 0;
            string before = Text;
            var area = Area(over);
            var moved = Tab(from);

            DragTo(from, rightHalf ? RightIn(area) : LeftIn(area));

            AssertTabs(expected, position);
            Assert.AreSame(moved, _tabs.SelectedItem);
            Assert.AreSame(moved, Keyboard.FocusedElement);
            Assert.AreEqual("Rückgängig: Zeichnung verschoben", _editor.UndoText);
            string after = Text;

            _editor.Undo();
            ProcessLayout();
            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.CanUndo);
            AssertTabs("A B C D", from);
            Assert.AreSame(moved, Keyboard.FocusedElement);

            _editor.Redo();
            ProcessLayout();
            Assert.AreEqual(after, Text);
            AssertTabs(expected, position);
            Assert.IsFalse(_editor.CanRedo);
        }

        [TestMethod]
        public void Markierung_zeigt_die_Einfuegestelle_und_verschwindet()
        {
            StartDrag(0, RightIn(Area(2)));

            Assert.IsTrue(Drag.IsDragging);
            var marker = Drag.MarkerArea!.Value;
            Assert.AreEqual(Area(2).Right, marker.Left + marker.Width / 2, 3);
            Assert.AreEqual(1, AdornerLayer.GetAdornerLayer(_tabs).GetAdorners(_tabs)?.Length);

            Drag.MoveTo(LeftIn(Area(2)));
            Assert.AreEqual(Area(2).Left, Drag.MarkerArea!.Value.Left + marker.Width / 2, 3);
            Assert.AreEqual(1, AdornerLayer.GetAdornerLayer(_tabs).GetAdorners(_tabs)?.Length);

            Drag.Release();
            Assert.IsNull(AdornerLayer.GetAdornerLayer(_tabs).GetAdorners(_tabs));
        }

        [TestMethod]
        public void Plus_bleibt_am_Ende()
        {
            foreach (var target in new[] { LeftIn(Area(4)), RightIn(Area(4)), RightIn(Area(4)) + new Vector(300, 0) })
            {
                DragTo(1, target);
                AssertTabs("A C D B", 3);
                _editor.Undo();
            }

            // "+" selbst reagiert nicht auf Ziehen, dort gibt es keinen PageTabHeader
            Assert.IsNotInstanceOfType<PageTabHeader>(Tab(4).Header);
        }

        [TestMethod]
        public void Loslassen_an_der_alten_Stelle_oder_abseits_aendert_nichts()
        {
            string before = Text;
            Point[] targets =
            [
                RightIn(Area(1)), LeftIn(Area(1)), RightIn(Area(0)), LeftIn(Area(2)),
                LeftIn(Area(3)) + new Vector(0, 300)
            ];

            foreach (var target in targets)
            {
                StartDrag(1, target);
                Assert.IsNull(Drag.MarkerArea);
                Drag.Release();

                Assert.IsFalse(Drag.IsDragging);
                Assert.AreEqual(before, Text);
                Assert.IsFalse(_editor.CanUndo);
                AssertTabs("A B C D", 1);
            }
        }

        [TestMethod]
        [DataRow("Esc")]
        [DataRow("Undo")]
        [DataRow("Maus entzogen")]
        [DataRow("Neues Projekt")]
        public void Abbrechen_aendert_nichts(string way)
        {
            StartDrag(0, RightIn(Area(3)));
            Assert.IsNotNull(Drag.MarkerArea);

            switch (way)
            {
                case "Esc": _editor.HandleEscape(); break;
                case "Undo": _editor.Undo(); break;
                case "Neues Projekt": _editor.NewProject(); break;
                default:
                    Header(0).RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.LostMouseCaptureEvent });
                    break;
            }

            Assert.IsFalse(Drag.IsDragging);
            Assert.IsNull(Drag.MarkerArea);

            // Die Maustaste ist noch gedrückt und wird erst jetzt losgelassen
            Drag.MoveTo(new Point(5, 5));
            Drag.Release();
            Assert.IsFalse(_editor.CanUndo);
            if (way == "Neues Projekt")
                Assert.AreEqual(2, _tabs.Items.Count);
            else
                AssertTabs("A B C D", 0);
        }

        [TestMethod]
        public void Klick_und_Doppelklick_wirken_wie_bisher()
        {
            var header = Header(1);
            PressMouse(header);

            // Mit fester Stelle statt der echten Maus, die der Benutzer gerade bewegen kann
            Point pressed = RightIn(Area(1));
            Drag.Press(Tab(1), pressed);
            Drag.MoveTo(pressed + new Vector(1, 1));
            Drag.Release();
            Assert.IsFalse(Drag.IsDragging);
            Assert.AreEqual(1, _tabs.SelectedIndex);

            Assert.IsTrue(PressMouse(header, 2).Handled);
            Assert.IsTrue(header.IsEditing);

            // Im Eingabefeld markiert die Maus Text
            PressMouse(header);
            Drag.MoveTo(RightIn(Area(3)));
            Assert.IsFalse(Drag.IsDragging);
            Assert.IsTrue(header.IsEditing);
            header.CancelEdit();
            AssertTabs("A B C D", 1);
            Assert.IsFalse(_editor.CanUndo);
        }

        [TestMethod]
        public void Laufendes_Umbenennen_wird_vorher_abgeschlossen()
        {
            Header(0).BeginEdit();
            Header(0).TitleBox.Text = "Neu";

            Click(Header(2).MoveLeftItem);
            ProcessLayout();

            Assert.IsFalse(_editor.IsRenamingPage);
            AssertTabs("Neu C B D", 1);
            _editor.Undo();
            Assert.AreEqual("Neu B C D", Titles);
            _editor.Undo();
            Assert.AreEqual("A B C D", Titles);
        }

        [TestMethod]
        public void Verschobene_Seite_laesst_sich_umbenennen_und_loeschen()
        {
            DragTo(0, RightIn(Area(2)));
            Header(2).BeginEdit();
            Header(2).TitleBox.Text = "Neu";
            Header(2).FinishEdit();
            AssertTabs("B C Neu D", 2);

            EditorPage? requested = null;
            _editor.PageDeletionRequested += page => requested = page;
            Click(Header(2).DeleteItem);
            Assert.AreEqual("Neu", requested!.Title);
            _editor.DeletePage(requested);
            Assert.AreEqual("B C D", Titles);

            _editor.Undo();
            _editor.Undo();
            _editor.Undo();
            Assert.AreEqual("A B C D", Titles);
            Assert.IsFalse(_editor.CanUndo);
        }

        [TestMethod]
        public void Kontextmenue_verschiebt_um_eine_Stelle()
        {
            void AssertEnabled(int index, bool left, bool right)
            {
                Header(index).ContextMenu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
                Assert.AreEqual(left, Header(index).MoveLeftItem.IsEnabled);
                Assert.AreEqual(right, Header(index).MoveRightItem.IsEnabled);
            }

            AssertEnabled(0, false, true);
            AssertEnabled(1, true, true);
            AssertEnabled(3, true, false);

            Click(Header(1).MoveRightItem);
            AssertTabs("A C B D", 2);
            Click(Header(2).MoveRightItem);
            AssertTabs("A C D B", 3);
            AssertEnabled(3, true, false);
            Click(Header(3).MoveRightItem);
            AssertTabs("A C D B", 3);
            Click(Header(1).MoveLeftItem);
            AssertTabs("C A D B", 0);
            Click(Header(0).MoveLeftItem);
            AssertTabs("C A D B", 0);

            for (int i = 0; i < 3; i++)
                _editor.Undo();
            Assert.AreEqual("A B C D", Titles);
            Assert.IsFalse(_editor.CanUndo);
        }

        [TestMethod]
        public void Zoom_Ausschnitt_und_Auswahl_bleiben_erhalten()
        {
            var views = new Dictionary<string, (SchematicViewport Viewport, double Zoom, Point Center)>();
            for (int i = 0; i < 4; i++)
            {
                _tabs.SelectedIndex = i;
                ProcessLayout();
                var viewport = _editor.CurrentPage.Viewport;
                viewport.ZoomToCenter(0.5 + i * 0.25);
                viewport.ScrollBy(100 * i, -50 * i);
                views.Add(_editor.CurrentPage.Title, (viewport, viewport.Zoom, viewport.VisibleCenter));
            }

            _editor.SelectAll();
            DragTo(3, LeftIn(Area(0)));
            Assert.HasCount(2, _editor.CurrentPage.Selection.Gates);
            DragTo(1, RightIn(Area(2)));
            AssertViews();
            _editor.Undo();
            _editor.Undo();
            AssertViews();

            void AssertViews()
            {
                for (int i = 0; i < 4; i++)
                {
                    _tabs.SelectedIndex = i;
                    ProcessLayout();
                    var (viewport, zoom, center) = views[_editor.CurrentPage.Title];
                    Assert.AreSame(viewport, _editor.CurrentPage.Viewport);
                    Assert.AreEqual(zoom, viewport.Zoom);
                    Assert.IsLessThan(1e-6, (center - viewport.VisibleCenter).Length);
                }
            }
        }

        [TestMethod]
        public void Reiter_in_mehreren_Reihen()
        {
            Load(Enumerable.Range(0, 20).Select(i => $"Lange_Seite_{i}").ToArray());
            _tabs.SelectedIndex = 0;
            ProcessLayout();
            int lower = Enumerable.Range(1, 18).First(i => Area(i).Top != Area(0).Top && Area(i).Top == Area(i + 1).Top);
            var moved = Header(0);

            DragTo(0, LeftIn(Area(lower + 1)));

            Assert.AreSame(moved, Header(lower));
            Assert.AreEqual(21, _tabs.Items.Count);
            Assert.AreEqual(lower, _tabs.SelectedIndex);
        }

        [TestMethod]
        public void Seitennummern_stimmen_ueberall_und_Spruenge_treffen_die_Seite()
        {
            Load(
                new PageDocument { Title = "A", Gates = [Gate(0, GateType.SignalSource, signal: "Licht"), Gate(1, GateType.DIn, 5)] },
                new PageDocument { Title = "B", Gates = [Gate(0, GateType.And, 7)] },
                new PageDocument { Title = "C", Gates = [Gate(0, GateType.SignalTarget, signal: "Licht")] });
            _editor.CheckSchematic();

            string And7() => _editor.Check.Messages.SelectMany(m => m.Locations).First(l => l.GateLabel == "B7").Text;
            SignalFlagViewModel Flag(int page) => ((SchematicViewport)Tab(page).Content).Canvas.Children
                .OfType<LogicGateBaseControl>().Select(c => c.ViewModel).OfType<SignalFlagViewModel>().Single();
            Assert.AreEqual("B7 (Zeichnung 2: B)", And7());

            _editor.MovePage(PageAt(0), 2);

            AssertTabs("B C A", 2);
            Assert.IsTrue(_editor.Check.IsOutdated);
            Assert.AreEqual("B7 (Zeichnung 1: B)", And7());
            Assert.AreEqual("2: C", Flag(2).Counterparts.Single().PageLabel);
            Assert.AreEqual("3: A", Flag(1).Counterparts.Single().PageLabel);
            StringAssert.Contains(_editor.CreateIoOverview().Rows.Single(r => r.Type == GateType.DIn && r.Id == 5).PageText ?? "", "3: A");

            _editor.JumpToLocation(_editor.Check.Messages.SelectMany(m => m.Locations).First(l => l.GateLabel == "B7"));
            Assert.AreEqual(0, _tabs.SelectedIndex);
            Assert.AreEqual("B7 in Zeichnung 1: B.", _editor.StatusText);

            _editor.CheckSchematic();
            Assert.AreEqual("B7 (Zeichnung 1: B)", And7());
            _editor.Undo();
            Assert.AreEqual("B7 (Zeichnung 2: B)", And7());
            Assert.AreEqual("3: C", Flag(0).Counterparts.Single().PageLabel);
        }

        private EditorPage PageAt(int index)
        {
            _tabs.SelectedIndex = index;
            return _editor.CurrentPage;
        }

        [TestMethod]
        public void Verschieben_und_Aendern_im_Wechsel_laesst_sich_zuruecknehmen()
        {
            string start = Text;
            _editor.StartPlacing(GateType.Or);
            _editor.CurrentPage.Viewport.Surface.RaiseEvent(
                new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });
            string placed = Text;
            _editor.CurrentEditMode = EditMode.Select;
            DragTo(0, RightIn(Area(1)));
            string moved = Text;
            _editor.SelectAll();
            Assert.IsTrue(_editor.DeleteSelection());
            string deleted = Text;

            foreach (string expected in new[] { moved, placed, start })
            {
                _editor.Undo();
                Assert.AreEqual(expected, Text);
            }

            foreach (string expected in new[] { placed, moved, deleted })
            {
                _editor.Redo();
                Assert.AreEqual(expected, Text);
            }

            AssertTabs("B A C D", 1);

            string reloaded = Text;
            _editor.LoadProject(ProjectSerializer.Deserialize(reloaded));
            Assert.AreEqual(reloaded, Text);
        }

        [TestMethod]
        public void Kontextmenue_mit_Fokus_auf_einem_anderen_Reiter_behaelt_die_verschobene_Seite()
        {
            Tab(0).Focus();
            var menu = Header(2).ContextMenu;
            menu.PlacementTarget = Header(2);
            menu.Opacity = 0; // geht wirklich auf dem Bildschirm auf
            menu.IsOpen = true;
            ProcessLayout();
            Header(2).MoveRightItem.Focus();
            menu.IsOpen = false;
            Click(Header(2).MoveRightItem);
            ProcessLayout();

            AssertTabs("A B D C", 3);
            Assert.AreSame(Tab(3), Keyboard.FocusedElement);
        }
    }
}
