using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Views.Controls;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Sternchen für ungespeicherte Änderungen in Titelleiste und Reitern, ohne Fenster anzuzeigen.</summary>
    [STATestClass]
    public class ChangeMarkTests
    {
        private readonly MainWindow _window = new();
        private readonly string _folder = Directory.CreateTempSubdirectory("smaho-test-").FullName;

        private SchematicEditor Editor => (SchematicEditor)_window.DataContext;
        private TabControl Tabs => _window.PagesTabControl;
        private string ProjectPath => Path.Combine(_folder, "Haus.smaho");

        public ChangeMarkTests()
        {
            Editor.LoadProject(new ProjectDocument
            {
                Pages =
                [
                    new PageDocument { Title = "Küche", Gates = [new GateDocument { Key = 0, Type = GateType.DIn, Id = 3 }] },
                    new PageDocument { Title = "Flur" },
                    new PageDocument { Title = "Bad" }
                ]
            });
            Editor.SaveProject(ProjectPath);

            // Ohne angezeigtes Fenster wertet WPF die Bindungen von Titel und Menü erst hier aus
            _window.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
        }

        [TestCleanup]
        public void Cleanup() => Directory.Delete(_folder, recursive: true);

        private PageTabHeader Header(int index) => (PageTabHeader)((TabItem)Tabs.Items[index]).Header;

        private EditorPage Page(int index)
        {
            Tabs.SelectedIndex = index;
            return Editor.CurrentPage;
        }

        private void Rename(int index, string title)
        {
            Header(index).BeginEdit();
            Header(index).TitleBox.Text = title;
            Header(index).FinishEdit();
        }

        private void RenamePort(string name)
        {
            var overview = Editor.CreateIoOverview();
            overview.Rows.Single(r => r.PortLabel == "I3").Name = name;
            Editor.ApplyIoOverview(overview);
        }

        /// <summary>Prüft Reiter, Titelleiste, Menüpunkt und dass alles zu <see cref="SchematicEditor.IsModified"/> passt.</summary>
        /// <param name="tabs">Alle Reiter wie angezeigt, durch Leerzeichen getrennt.</param>
        private void AssertMarks(string tabs, bool isModified, string name = "Haus")
        {
            var pages = Tabs.Items.Cast<TabItem>().Select(t => t.Header).OfType<PageTabHeader>().ToList();
            Assert.AreEqual(tabs, string.Join(" ", pages.Select(h => h.Title + (h.HasUnsavedChanges ? h.ChangeMark.Text : ""))));
            Assert.IsTrue(pages.All(h => h.HasUnsavedChanges == (h.ToolTip != null)));
            Assert.AreEqual($"{name}{(isModified ? "*" : "")} – SmaHo IDE", _window.Title);
            Assert.AreEqual(isModified, _window.SaveMenuItem.IsEnabled);
            Assert.AreEqual(isModified, Editor.HasUnsavedChanges);
            Assert.AreEqual(isModified, Editor.IsModified);
        }

        [TestMethod]
        public void Neues_leeres_Projekt_traegt_kein_Sternchen()
        {
            Editor.NewProject();
            AssertMarks(Header(0).Title, false, "Unbenannt");
        }

        [TestMethod]
        public void Nur_die_geaenderte_Zeichnung_wird_markiert_bis_zum_Speichern()
        {
            AssertMarks("Küche Flur Bad", false);

            Rename(1, "Diele");
            AssertMarks("Küche Diele* Bad", true);

            Editor.SaveProject(ProjectPath);
            AssertMarks("Küche Diele Bad", false);
        }

        [TestMethod]
        public void Geaenderter_Inhalt_markiert_die_Zeichnung()
        {
            Page(0);
            Editor.SelectAll();
            Assert.IsTrue(Editor.DeleteSelection());
            AssertMarks("Küche* Flur Bad", true);

            Editor.Undo();
            AssertMarks("Küche Flur Bad", false);
        }

        [TestMethod]
        public void Undo_und_Redo_ueber_den_gespeicherten_Stand()
        {
            Rename(0, "A");
            Editor.SaveProject(ProjectPath);
            Rename(1, "B");
            AssertMarks("A B* Bad", true);

            Editor.Undo();
            AssertMarks("A Flur Bad", false);
            Editor.Undo();
            AssertMarks("Küche* Flur Bad", true);
            Editor.Redo();
            AssertMarks("A Flur Bad", false);
            Editor.Redo();
            AssertMarks("A B* Bad", true);
        }

        [TestMethod]
        public void Neue_Zeichnung_traegt_ein_Sternchen()
        {
            Editor.AddPage();
            Rename(3, "Neu");
            AssertMarks("Küche Flur Bad Neu*", true);

            Editor.SaveProject(ProjectPath);
            AssertMarks("Küche Flur Bad Neu", false);

            Editor.Undo();
            Editor.Undo();
            AssertMarks("Küche Flur Bad", true);
        }

        [TestMethod]
        public void Geloeschte_Zeichnung_markiert_nur_die_Titelleiste()
        {
            Editor.DeletePage(Page(1));
            AssertMarks("Küche Bad", true);

            Editor.Undo();
            AssertMarks("Küche Flur Bad", false);
        }

        [TestMethod]
        public void Geloescht_und_gleich_wieder_angelegt_ist_keine_Aenderung()
        {
            Editor.DeletePage(Page(2));
            Editor.AddPage();
            AssertMarks("Küche Flur " + Header(2).Title + "*", true);

            Rename(2, "Bad");
            AssertMarks("Küche Flur Bad", false);
        }

        [TestMethod]
        public void Verschieben_markiert_nur_die_Titelleiste()
        {
            Editor.MovePage(Page(2), 0);
            AssertMarks("Bad Küche Flur", true);

            Rename(1, "K");
            AssertMarks("Bad K* Flur", true);

            Editor.Undo();
            Editor.MovePage(Page(0), 2);
            AssertMarks("Küche Flur Bad", false);
        }

        [TestMethod]
        public void Raster_markiert_nur_die_Titelleiste_auch_nach_Undo()
        {
            double saved = Editor.GridStepMillimeters;
            Rename(0, "A");
            Editor.GridStepMillimeters = 5;
            Editor.Undo();
            AssertMarks("Küche Flur Bad", true);

            Editor.GridStepMillimeters = saved;
            AssertMarks("Küche Flur Bad", false);
        }

        [TestMethod]
        public void Name_eines_Eingangs_markiert_nur_die_Titelleiste()
        {
            RenamePort("Taster");
            AssertMarks("Küche Flur Bad", true);

            Editor.Undo();
            AssertMarks("Küche Flur Bad", false);
        }

        [TestMethod]
        public void Alter_der_Leitungen_allein_ist_keine_Aenderung()
        {
            var saved = new ProjectSnapshot([new PageSnapshot(1, "a", "1 2"), new PageSnapshot(2, "b")], []);
            var current = new ProjectSnapshot([new PageSnapshot(1, "a", "2 1"), new PageSnapshot(2, "b")], []);

            Assert.IsFalse(current.HasSameContent(saved));
            Assert.IsTrue(current.HasSameFileContent(saved));
            Assert.IsEmpty(current.FindPagesChangedSince(saved));
        }

        [TestMethod]
        public void Fehlgeschlagenes_Speichern_laesst_die_Sternchen_stehen()
        {
            Rename(0, "A");
            Assert.ThrowsExactly<DirectoryNotFoundException>(() => Editor.SaveProject(Path.Combine(_folder, "fehlt", "Haus.smaho")));
            AssertMarks("A* Flur Bad", true);
        }

        [TestMethod]
        public void Oeffnen_entfernt_die_Sternchen_auch_wenn_es_vorher_scheiterte()
        {
            Rename(0, "A");
            string damaged = Path.Combine(_folder, "defekt.smaho");
            File.WriteAllText(damaged, "{}");
            Assert.ThrowsExactly<InvalidDataException>(() => Editor.OpenProject(damaged));
            AssertMarks("A* Flur Bad", true);

            Editor.OpenProject(ProjectPath);
            AssertMarks("Küche Flur Bad", false);
        }

        [TestMethod]
        public void Sicherung_gilt_bis_zum_Speichern_als_ungespeichert()
        {
            string backup = Path.Combine(_folder, "Haus.shc0");
            File.Copy(ProjectPath, backup);
            Editor.OpenProject(backup);

            Assert.AreEqual("Haus* (Sicherung) – SmaHo IDE", _window.Title);
            Assert.IsTrue(Header(1).HasUnsavedChanges);
            Rename(1, "Diele");
            Editor.Undo();
            Assert.IsTrue(Header(1).HasUnsavedChanges);
            Assert.IsTrue(_window.SaveMenuItem.IsEnabled);

            Editor.SaveProject(ProjectPath);
            AssertMarks("Küche Flur Bad", false);
        }

        [TestMethod]
        public void Import_gilt_als_ungespeichert()
        {
            Editor.OpenImported(new ProjectDocument { Pages = [new PageDocument { Title = "Logik" }] }, "Abbild");
            AssertMarks("Logik*", true, "Abbild");
        }

        [TestMethod]
        public void Sternchen_gehoert_nie_zum_Namen()
        {
            Rename(0, "A");
            var header = Header(0);

            header.BeginEdit();
            Assert.AreEqual("A", header.TitleBox.Text);
            Assert.AreEqual(Visibility.Collapsed, header.TitlePanel.Visibility);
            header.FinishEdit();
            Assert.AreEqual(Visibility.Visible, header.TitlePanel.Visibility);

            Assert.AreEqual("A", header.Title);
            Assert.AreEqual("Haus", Editor.ProjectName);
            Assert.AreEqual("1: A", Editor.GetPageLabel(Page(0)));
            var source = Editor.CreatePrintSource()!;
            Assert.AreEqual("Haus", source.ProjectName);
            Assert.AreEqual("A", source.Document.Pages[0].Title);
        }

        [TestMethod]
        public void Speichern_unter_bleibt_ohne_Aenderungen_verfuegbar()
        {
            var item = _window.FileMenu.Items.OfType<MenuItem>().Single(i => i.Header as string == "Projekt speichern unter...");
            Assert.IsFalse(_window.SaveMenuItem.IsEnabled);
            Assert.IsTrue(item.IsEnabled);
        }
    }
}
