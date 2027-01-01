using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Views.Controls;
using SmaHo_C_IDE.Views.Dialogs;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Menüeinträge, Bedienungshilfe und Versionsangaben, ohne Fenster anzuzeigen.</summary>
    [STATestClass]
    public class MenuTests
    {
        private readonly MainWindow _window = new();
        private SchematicEditor Editor => (SchematicEditor)_window.DataContext;

        private static void Click(MenuItem item) => item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

        private static string HelpText
        {
            get
            {
                var document = new HelpWindow().Document;
                return new TextRange(document.ContentStart, document.ContentEnd).Text;
            }
        }

        private static IEnumerable<MenuItem> AllItems(ItemsControl parent) =>
            parent.Items.OfType<MenuItem>().SelectMany(i => AllItems(i).Prepend(i));

        [TestMethod]
        public void Zeichnung_hinzufuegen_entspricht_dem_Plus_Reiter()
        {
            Click(_window.AddPageMenuItem);
            string byMenu = ProjectSerializer.Serialize(Editor.ExportProject());
            Assert.AreEqual(1, _window.PagesTabControl.SelectedIndex);
            Assert.AreEqual("Rückgängig: Zeichnung hinzugefügt", Editor.UndoText);

            Editor.Undo();
            Assert.HasCount(1, Editor.ExportProject().Pages);

            _window.PagesTabControl.SelectedIndex = 1;
            Assert.AreEqual(byMenu, ProjectSerializer.Serialize(Editor.ExportProject()));
        }

        [TestMethod]
        public void Zeichnung_hinzufuegen_uebernimmt_eine_offene_Umbenennung()
        {
            var header = (PageTabHeader)((TabItem)_window.PagesTabControl.Items[0]!).Header;
            header.BeginEdit();
            header.TitleBox.Text = "Flur";

            Click(_window.AddPageMenuItem);

            var pages = Editor.ExportProject().Pages;
            Assert.HasCount(2, pages);
            Assert.AreEqual("Flur", pages[0].Title);
        }

        [TestMethod]
        public void Fehlende_Debugfunktion_ist_ausgegraut_und_erklaert()
        {
            Assert.IsFalse(_window.DebugMenuItem.IsEnabled);
            Assert.AreEqual("Noch nicht verfügbar", _window.DebugMenuItem.ToolTip);
            Assert.IsTrue(ToolTipService.GetShowOnDisabled(_window.DebugMenuItem));
            foreach (var item in new[] { _window.UploadMenuItem, _window.DownloadMenuItem, _window.RestoreMenuItem })
                Assert.IsTrue(item.IsEnabled);
        }

        [TestMethod]
        public void Ueber_zeigt_Name_Version_und_Firmware()
        {
            int count = 0;
            _window.ShowAbout = () => count++;
            Click(_window.AboutMenuItem);
            Assert.AreEqual(1, count);

            var dialog = new AboutDialog();
            StringAssert.Contains(dialog.Title, "SmaHo-C IDE");
            // Jahr.Monat.Nummer des Releases
            StringAssert.Matches(dialog.VersionLabel.Text, new(@"^Version \d{2}\.([1-9]|1[0-2])\.[1-9]\d*$"));
            StringAssert.Contains(dialog.FirmwareLabel.Text, "Abbilder: 2.3, lesbar auch 2.2");
            StringAssert.Contains(dialog.FirmwareLabel.Text, "aktuellen Stand von 2.3");
        }

        [TestMethod]
        public void Hilfe_ist_hoechstens_einmal_offen()
        {
            var shown = new List<HelpWindow>();
            _window.ShowHelp = shown.Add;

            Click(_window.HelpMenuItem);
            Click(_window.HelpMenuItem);
            Assert.HasCount(1, shown);

            shown[0].Close();
            Click(_window.HelpMenuItem);
            Assert.HasCount(2, shown);
        }

        [TestMethod]
        public void Hilfe_nennt_alle_Tastenkuerzel_aus_dem_Menue()
        {
            string help = HelpText;
            var gestures = AllItems(((DockPanel)_window.Content).Children.OfType<Menu>().Single())
                .Select(i => i.InputGestureText)
                .Where(g => g.Length > 0)
                .ToList();

            Assert.IsNotEmpty(gestures);
            foreach (string gesture in gestures)
                StringAssert.Contains(help, gesture);
        }

        [TestMethod]
        public void Hilfe_beschreibt_Bedienung_und_Sicherungen()
        {
            string help = HelpText;
            foreach (string text in new[]
                { "Werkzeuge", "Maus", "Tastenkürzel", "Automatische Sicherungen", ".shc0", ".shc9", @"%LOCALAPPDATA%\SmaHo-C IDE\Backups", "Projekt öffnen...",
                  "Zuletzt geöffnet", "Liste leeren", "Schaltplan von Controller lesen", "ioBroker",
                  "Schaltplan an Controller übertragen", "Sicherung an Controller zurückspielen...", @"Dokumente\SmaHo-C IDE\Sicherungen der Steuerung" })
                StringAssert.Contains(help, text);

            // Der beschriebene Dateityp muss im Dialog wirklich so heißen
            StringAssert.Contains(MainWindow.OpenFilter, "Automatische Sicherungen");
        }

        [TestMethod]
        public void Tabellen_der_Hilfe_lassen_Platz_fuer_die_Beschreibung()
        {
            var window = new HelpWindow();
            var content = (FrameworkElement)window.Content;
            content.Measure(new Size(660, 680));
            content.Arrange(new Rect(0, 0, 660, 680));
            content.UpdateLayout();

            foreach (var table in window.Document.Blocks.OfType<Table>())
            {
                // Eine feste neben einer variablen Breite verteilt WPF falsch, dann steht je Zeile nur ein Buchstabe
                double left = table.RowGroups[0].Rows[0].Cells[1].ContentStart
                    .GetInsertionPosition(LogicalDirection.Forward).GetCharacterRect(LogicalDirection.Forward).Left;
                Assert.IsTrue(left is > 150 and < 300, $"Beschreibung beginnt bei {left}");
            }
        }
    }
}
