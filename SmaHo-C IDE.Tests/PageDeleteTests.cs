using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.Views.Controls;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Löschen von Seiten (ohne Fenster; die Rückfragen liegen in <see cref="MainWindow"/>).</summary>
    [STATestClass]
    public class PageDeleteTests
    {
        private readonly TabControl _tabs = new();
        private readonly SchematicEditor _editor;

        public PageDeleteTests()
        {
            _editor = new SchematicEditor(_tabs);
            Load(
                Page("Flur", Gate(0, 0)),
                Page("Bad", Gate(0, 1), Gate(1, 2)),
                Page("Bad", Gate(0, 3)));
        }

        private string Text => ProjectSerializer.Serialize(_editor.ExportProject());
        private string[] Titles => _editor.ExportProject().Pages.Select(p => p.Title).ToArray();

        private static GateDocument Gate(int key, int id) => new() { Key = key, Type = GateType.And, Id = id, X = key * 200 };
        private static GateDocument Flag(int key, GateType type, string? signal) => new() { Key = key, Type = type, Signal = signal, X = key * 200 };
        private static PageDocument Page(string title, params GateDocument[] gates) => new() { Title = title, Gates = [.. gates] };

        private void Load(params PageDocument[] pages) => _editor.LoadProject(new ProjectDocument { Pages = [.. pages] });

        private PageTabHeader Header(int index) => (PageTabHeader)((TabItem)_tabs.Items[index]).Header;

        /// <summary>Seite hinter einem Reiter, ermittelt über dessen Kontextmenü.</summary>
        private EditorPage PageAt(int index)
        {
            EditorPage? result = null;
            void Capture(EditorPage page) => result = page;

            _editor.PageDeletionRequested += Capture;
            Header(index).DeleteItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            _editor.PageDeletionRequested -= Capture;
            return result!;
        }

        private void Delete(int index) => _editor.DeletePage(PageAt(index));

        private void PlaceAnd()
        {
            _editor.AddGateType(GateType.And);
            _editor.CurrentEditMode = EditMode.AddGate;
            _editor.CurrentPage.Viewport.Surface.RaiseEvent(
                new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });
        }

        private void AssertTabsMatchPages()
        {
            var titles = Titles;
            Assert.AreEqual(titles.Length + 1, _tabs.Items.Count);
            CollectionAssert.AreEqual(titles, Enumerable.Range(0, titles.Length).Select(i => Header(i).Title).ToArray());
            Assert.AreSame(((TabItem)_tabs.SelectedItem).Content, _editor.CurrentPage.Viewport);
        }

        [TestMethod]
        public void Loeschen_ist_ein_Schritt()
        {
            string before = Text;

            Delete(1);

            string after = Text;
            CollectionAssert.AreEqual(new[] { "Flur", "Bad" }, Titles);
            Assert.AreEqual(3, _editor.ExportProject().Pages[1].Gates[0].Id);
            Assert.AreEqual("Rückgängig: Zeichnung gelöscht", _editor.UndoText);
            Assert.IsTrue(_editor.IsModified);
            AssertTabsMatchPages();

            _editor.Undo();
            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.CanUndo);
            Assert.AreEqual(1, _tabs.SelectedIndex);
            AssertTabsMatchPages();

            _editor.Redo();
            Assert.AreEqual(after, Text);
            Assert.IsFalse(_editor.CanRedo);
            AssertTabsMatchPages();
        }

        [TestMethod]
        [DataRow(0, 0)]
        [DataRow(1, 1)]
        [DataRow(2, 1)]
        public void Nach_dem_Loeschen_der_aktiven_Seite_ist_eine_Nachbarseite_aktiv(int deleted, int expected)
        {
            _tabs.SelectedIndex = deleted;

            Delete(deleted);

            Assert.AreEqual(expected, _tabs.SelectedIndex);
            Assert.IsTrue(_editor.CurrentPage.EditState.IsActivated);
            AssertTabsMatchPages();
        }

        [TestMethod]
        public void Loeschen_einer_anderen_Seite_behaelt_die_aktive()
        {
            _tabs.SelectedIndex = 2;
            var current = _editor.CurrentPage;

            Delete(0);

            Assert.AreSame(current, _editor.CurrentPage);
            Assert.AreEqual(1, _tabs.SelectedIndex);
        }

        [TestMethod]
        public void IDs_werden_frei_und_nach_Undo_wieder_belegt()
        {
            Delete(1);
            PlaceAnd();
            PlaceAnd();
            PlaceAnd();
            CollectionAssert.AreEqual(new int?[] { 0, 1, 2, 4 }, _editor.ExportProject().Pages[0].Gates.Select(g => g.Id).ToArray());

            for (int i = 0; i < 4; i++)
                _editor.Undo();
            _tabs.SelectedIndex = 0;
            PlaceAnd();

            CollectionAssert.AreEqual(new int?[] { 0, 4 }, _editor.ExportProject().Pages[0].Gates.Select(g => g.Id).ToArray());
        }

        [TestMethod]
        public void Letzte_Seite_bleibt_erhalten()
        {
            Delete(2);
            Delete(1);
            Assert.IsTrue(_editor.IsLastPage);

            Assert.ThrowsExactly<InvalidOperationException>(() => Delete(0));

            CollectionAssert.AreEqual(new[] { "Flur" }, Titles);
        }

        [TestMethod]
        public void Verbundene_Seiten_nennen_Signale_und_Seiten_und_bleiben_erhalten()
        {
            Load(
                Page("Flur", Flag(0, GateType.SignalSource, "Licht"), Flag(1, GateType.SignalTarget, "Rück")),
                Page("Bad", Flag(0, GateType.SignalTarget, "licht"), Flag(1, GateType.SignalTarget, "Licht"), Flag(2, GateType.SignalSource, "Rück")),
                Page("Bad", Flag(0, GateType.SignalTarget, "Licht")));
            string before = Text;

            var fromSource = _editor.GetCrossPageConnections(PageAt(0));
            Assert.HasCount(2, fromSource);
            Assert.AreEqual("Signal \"Licht\": Zeichnung 2: Bad, 3: Bad", fromSource[0]);
            Assert.AreEqual("Signal \"Rück\": Zeichnung 2: Bad", fromSource[1]);
            CollectionAssert.AreEqual(new[] { "Signal \"Licht\": Zeichnung 1: Flur" }, _editor.GetCrossPageConnections(PageAt(2)).ToArray());

            for (int i = 0; i < 3; i++)
                Assert.ThrowsExactly<InvalidOperationException>(() => Delete(i));

            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.CanUndo);
        }

        [TestMethod]
        public void Signale_ohne_Verbindung_zu_anderen_Seiten_verhindern_das_Loeschen_nicht()
        {
            // Seite 1: Quelle und Ziel nur untereinander, Ziel ohne Quelle (auch auf Seite 2), Flagge ohne Namen
            Load(
                Page("Flur", Flag(0, GateType.SignalSource, "A"), Flag(1, GateType.SignalTarget, "A"),
                    Flag(2, GateType.SignalTarget, "Offen"), Flag(3, GateType.SignalSource, null)),
                Page("Bad", Flag(0, GateType.SignalTarget, "Offen"), Flag(1, GateType.SignalSource, null)));
            string before = Text;
            StringAssert.Contains(_editor.PageStatsText, "Offene Signale: 2");

            Delete(0);

            CollectionAssert.AreEqual(new[] { "Bad" }, Titles);
            StringAssert.Contains(_editor.PageStatsText, "Offene Signale: 1");

            _editor.Undo();
            Assert.AreEqual(before, Text);
        }

        [TestMethod]
        public void Laufendes_Umbenennen_wird_vor_dem_Loeschen_abgeschlossen()
        {
            Assert.IsTrue(ContextMenuService.GetIsEnabled(Header(0)));
            Header(0).BeginEdit();
            Assert.IsFalse(ContextMenuService.GetIsEnabled(Header(0)));
            Header(0).TitleBox.Text = "Keller";

            Delete(1);

            Assert.IsFalse(_editor.IsRenamingPage);
            Assert.IsTrue(ContextMenuService.GetIsEnabled(Header(0)));
            CollectionAssert.AreEqual(new[] { "Keller", "Bad" }, Titles);
            _editor.Undo();
            CollectionAssert.AreEqual(new[] { "Keller", "Bad", "Bad" }, Titles);
        }
    }
}
