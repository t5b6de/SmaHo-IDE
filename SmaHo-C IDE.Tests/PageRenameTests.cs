using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.Views.Controls;
using System.IO;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Umbenennen von Seiten über die Reiter (ohne Fenster).</summary>
    [STATestClass]
    public class PageRenameTests
    {
        private readonly TabControl _tabs = new();
        private readonly SchematicEditor _editor;

        public PageRenameTests()
        {
            _editor = new SchematicEditor(_tabs);
            _editor.LoadProject(new ProjectDocument
            {
                Pages = [new PageDocument { Title = "Küche" }, new PageDocument { Title = "Flur" }]
            });
        }

        private PageTabHeader Header(int index) => (PageTabHeader)((TabItem)_tabs.Items[index]).Header;
        private string[] Titles => _editor.ExportProject().Pages.Select(p => p.Title).ToArray();

        private PageTabHeader StartRename(int index, string text)
        {
            var header = Header(index);
            header.BeginEdit();
            header.TitleBox.Text = text;
            return header;
        }

        private static void Press(PageTabHeader header, Key key)
        {
            using var source = new HwndSource(0, 0, 0, 0, 0, string.Empty, IntPtr.Zero);
            header.TitleBox.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        }

        [TestMethod]
        public void Enter_uebernimmt_den_Namen_als_ein_Schritt()
        {
            Press(StartRename(1, "  Bad_OG  "), Key.Enter);

            Assert.IsFalse(_editor.IsRenamingPage);
            Assert.AreEqual("Bad_OG", Header(1).Title);
            CollectionAssert.AreEqual(new[] { "Küche", "Bad_OG" }, Titles);
            Assert.AreEqual("Rückgängig: Zeichnung umbenannt", _editor.UndoText);

            _editor.Undo();
            Assert.AreEqual("Flur", Header(1).Title);
            CollectionAssert.AreEqual(new[] { "Küche", "Flur" }, Titles);
            Assert.IsFalse(_editor.CanUndo);

            _editor.Redo();
            Assert.AreEqual("Bad_OG", Header(1).Title);
            CollectionAssert.AreEqual(new[] { "Küche", "Bad_OG" }, Titles);
        }

        [TestMethod]
        public void Umbenennen_nach_Undo_trifft_die_neu_aufgebaute_Seite()
        {
            Press(StartRename(0, "Bad"), Key.Enter);
            _editor.Undo();

            Press(StartRename(0, "Keller"), Key.Enter);

            CollectionAssert.AreEqual(new[] { "Keller", "Flur" }, Titles);
        }

        [TestMethod]
        [DataRow("Esc")]
        [DataRow("HandleEscape")]
        [DataRow("Undo")]
        public void Abbrechen_behaelt_den_Namen(string way)
        {
            var header = StartRename(0, "Bad");

            if (way == "Esc")
                Press(header, Key.Escape);
            else if (way == "Undo")
                _editor.Undo();
            else
                _editor.HandleEscape();

            Assert.IsFalse(_editor.IsRenamingPage);
            Assert.AreEqual("Küche", header.Title);
            CollectionAssert.AreEqual(new[] { "Küche", "Flur" }, Titles);
            Assert.IsFalse(_editor.CanUndo);
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("   ")]
        public void Leerer_Name_wird_nicht_uebernommen(string text)
        {
            var header = StartRename(0, text);

            Press(header, Key.Enter);
            Assert.IsTrue(header.IsEditing);
            Assert.AreEqual(StatusSeverity.Warning, _editor.StatusSeverity);

            header.FinishEdit();
            Assert.IsFalse(_editor.IsRenamingPage);
            Assert.AreEqual(StatusSeverity.Info, _editor.StatusSeverity);
            CollectionAssert.AreEqual(new[] { "Küche", "Flur" }, Titles);
            Assert.IsFalse(_editor.CanUndo);
        }

        [TestMethod]
        public void Gleicher_Name_wie_eine_andere_Seite_ist_erlaubt()
        {
            Press(StartRename(1, "Küche"), Key.Enter);

            CollectionAssert.AreEqual(new[] { "Küche", "Küche" }, Titles);
        }

        [TestMethod]
        public void Unveraenderter_Name_ergibt_keinen_Schritt()
        {
            Press(StartRename(0, "Küche"), Key.Enter);

            Assert.IsFalse(_editor.CanUndo);
        }

        [TestMethod]
        public void Speichern_uebernimmt_die_laufende_Eingabe()
        {
            string path = Path.Combine(Path.GetTempPath(), $"smaho-test-{Guid.NewGuid():N}.smaho");
            try
            {
                StartRename(0, "Bad");
                _editor.SaveProject(path);
                Assert.IsFalse(_editor.IsRenamingPage);
                Assert.IsFalse(_editor.IsModified);

                _editor.NewProject();
                _editor.OpenProject(path);

                CollectionAssert.AreEqual(new[] { "Bad", "Flur" }, Titles);
                Assert.AreEqual("Bad", Header(0).Title);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void Neues_Projekt_verwirft_die_laufende_Eingabe()
        {
            StartRename(1, "Bad");

            _editor.NewProject();

            Assert.IsFalse(_editor.IsRenamingPage);
            CollectionAssert.AreEqual(new[] { "Neue Zeichnung 1" }, Titles);
            Assert.IsFalse(_editor.CanUndo);
        }
    }
}
