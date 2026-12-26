using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.Views.Controls;
using SmaHo_C_IDE.Views.Dialogs;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Übersichtstabelle der Ein-/Ausgänge über den tatsächlichen Editor.</summary>
    [STATestClass]
    public class IoOverviewTests
    {
        private readonly TabControl _tabs = new();
        private readonly SchematicEditor _editor;

        /// <summary>Seite "Flur": I3, Q0. Seite "Bad": VQ2. Namen haben I3 und der nicht platzierte I9.</summary>
        public IoOverviewTests()
        {
            _editor = new SchematicEditor(_tabs);
            static GateDocument Gate(int key, GateType type, int id) => new() { Key = key, Type = type, Id = id, X = key * 200, Y = 0 };
            _editor.LoadProject(new ProjectDocument
            {
                IoNames =
                [
                    new IoNameDocument { Type = GateType.DIn, Id = 3, Name = "Taster Flur" },
                    new IoNameDocument { Type = GateType.DIn, Id = 9, Name = "Reserve" }
                ],
                Pages =
                [
                    new PageDocument { Title = "Flur", Gates = [Gate(0, GateType.DIn, 3), Gate(1, GateType.DOut, 0)] },
                    new PageDocument { Title = "Bad", Gates = [Gate(0, GateType.VOut, 2)] }
                ]
            });
        }

        private string Text => ProjectSerializer.Serialize(_editor.ExportProject());

        private static IoOverviewRow Row(IoOverviewViewModel overview, string label) => overview.Rows.Single(r => r.PortLabel == label);

        private static string Visible(IoOverviewViewModel overview) =>
            string.Join(" ", overview.View.Cast<IoOverviewRow>().Select(r => r.PortLabel));

        private string? PortName(int page, int index) =>
            ((IoGateViewModel)((SchematicViewport)((TabItem)_tabs.Items[page]).Content).Canvas.Children
                .OfType<LogicGateBaseControl>().ElementAt(index).ViewModel).PortName;

        [TestMethod]
        public void Tabelle_enthaelt_alle_Ports_in_vier_Gruppen()
        {
            var overview = _editor.CreateIoOverview();

            CollectionAssert.AreEqual(
                new[] { "Physische Eingänge 256", "Physische Ausgänge 256", "Virtuelle Eingänge 128", "Virtuelle Ausgänge 128" },
                overview.View.Groups.Cast<CollectionViewGroup>().Select(g => $"{((IoOverviewGroup)g.Name).Title} {g.ItemCount}").ToArray());
            Assert.AreEqual("768 von 768 Ports", overview.CountText);

            Assert.AreEqual("Taster Flur", Row(overview, "I3").Name);
            Assert.AreEqual("11 / 32", Row(overview, "I3").BytesText);
            Assert.AreEqual("1: Flur", Row(overview, "I3").PageText);
            Assert.AreEqual("1: Flur", Row(overview, "Q0").PageText);
            Assert.AreEqual("2: Bad", Row(overview, "VQ2").PageText);
            Assert.AreEqual("Reserve", Row(overview, "I9").Name);
            Assert.AreEqual("", Row(overview, "I9").PageText);
            Assert.AreEqual("", Row(overview, "VI127").Name);
        }

        [TestMethod]
        public void Uebernehmen_ist_ein_gemeinsamer_Undo_Schritt()
        {
            string before = Text;
            var overview = _editor.CreateIoOverview();
            Row(overview, "I3").Name = "";
            Row(overview, "Q0").Name = "  Lampe Süd ";
            Row(overview, "Q255").Name = "Pumpe";
            Row(overview, "VQ2").Name = "App";
            _editor.ApplyIoOverview(overview);

            Assert.AreEqual("I9=Reserve Q0=Lampe Süd Q255=Pumpe VQ2=App", string.Join(" ",
                _editor.ExportProject().IoNames.Select(n => $"{IoPort.GetLabel(n.Type, n.Id)}={n.Name}")));
            Assert.IsNull(PortName(0, 0));
            Assert.AreEqual("Lampe Süd", PortName(0, 1));
            Assert.AreEqual("App", PortName(1, 0));
            string after = Text;

            _editor.Undo();
            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.CanUndo);
            Assert.AreEqual("Taster Flur", PortName(0, 0));
            Assert.IsNull(PortName(1, 0));

            _editor.Redo();
            Assert.AreEqual(after, Text);
            Assert.IsFalse(_editor.CanRedo);
            Assert.AreEqual("App", PortName(1, 0));
        }

        [TestMethod]
        public void Name_eines_nicht_platzierten_Ports_ist_ruecknehmbar()
        {
            string before = Text;
            var overview = _editor.CreateIoOverview();
            Row(overview, "VI7").Name = "Szene";
            _editor.ApplyIoOverview(overview);

            Assert.IsTrue(_editor.IsModified);
            _editor.Undo();
            Assert.AreEqual(before, Text);
        }

        [TestMethod]
        public void Abbrechen_verwirft_alles()
        {
            string before = Text;
            var overview = _editor.CreateIoOverview();
            Row(overview, "I3").Name = "Neu";
            Row(overview, "Q7").Name = "Neu";

            // Abbrechen heißt: ApplyIoOverview wird nicht aufgerufen
            Assert.AreEqual(before, Text);
            Assert.AreEqual("Taster Flur", PortName(0, 0));
            Assert.IsFalse(_editor.CanUndo);
            Assert.AreEqual("Taster Flur", Row(_editor.CreateIoOverview(), "I3").Name);
        }

        [TestMethod]
        public void Uebernehmen_ohne_Aenderung_ergibt_keinen_Schritt()
        {
            var overview = _editor.CreateIoOverview();
            Row(overview, "I3").Name = " Taster Flur ";
            Row(overview, "I4").Name = " ";
            Assert.IsTrue(overview.Rows.TrueForAll(r => !r.IsChanged));

            _editor.ApplyIoOverview(overview);
            Assert.IsFalse(_editor.CanUndo);
        }

        [TestMethod]
        [DataRow(false, "", null)]
        [DataRow(true, "", "I3 I9 Q0 VQ2")]
        [DataRow(true, "flur", "I3")]
        [DataRow(false, "RESERVE", "I9")]
        [DataRow(false, "vq1", "VQ1 VQ10 VQ11 VQ12 VQ13 VQ14 VQ15 VQ16 VQ17 VQ18 VQ19 "
            + "VQ100 VQ101 VQ102 VQ103 VQ104 VQ105 VQ106 VQ107 VQ108 VQ109 VQ110 VQ111 VQ112 VQ113 "
            + "VQ114 VQ115 VQ116 VQ117 VQ118 VQ119 VQ120 VQ121 VQ122 VQ123 VQ124 VQ125 VQ126 VQ127")]
        [DataRow(false, " 127 ", "I127 Q127 VI127 VQ127")]
        [DataRow(false, "gibt es nicht", "")]
        public void Filter_und_Suche(bool onlyUsed, string search, string? expected)
        {
            var overview = _editor.CreateIoOverview();
            overview.OnlyUsed = onlyUsed;
            overview.SearchText = search;

            if (expected == null)
                Assert.AreEqual("768 von 768 Ports", overview.CountText);
            else
                Assert.AreEqual(expected, Visible(overview));
        }

        [TestMethod]
        public void Zeile_verschwindet_nicht_waehrend_der_Eingabe()
        {
            var overview = _editor.CreateIoOverview();
            overview.OnlyUsed = true;
            Row(overview, "I9").Name = "";
            Assert.AreEqual("I3 I9 Q0 VQ2", Visible(overview));

            overview.SearchText = "I";
            Assert.AreEqual("I3", Visible(overview));
        }

        [TestMethod]
        public void Verborgene_Zeilen_werden_mit_uebernommen()
        {
            var overview = _editor.CreateIoOverview();
            Row(overview, "Q7").Name = "Pumpe";
            overview.SearchText = "I3";
            _editor.ApplyIoOverview(overview);

            Assert.AreEqual("Pumpe", Row(_editor.CreateIoOverview(), "Q7").Name);
        }

        [TestMethod]
        public void Ungueltige_Namen_verhindern_das_Uebernehmen()
        {
            string before = Text;
            var overview = _editor.CreateIoOverview();
            var changed = new List<string?>();
            overview.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

            var row = Row(overview, "Q7");
            row.Name = new string('ä', 16);
            Assert.IsTrue(overview.IsValid);

            row.Name += "a"; // 17 Zeichen, aber 33 Byte
            Row(overview, "VQ3").Name = "a\tb";
            Assert.IsTrue(row.HasError);
            Assert.AreEqual("33 / 32", row.BytesText);
            Assert.IsFalse(overview.IsValid);
            CollectionAssert.Contains(changed, nameof(overview.IsValid));

            // Der Fehler wird auch genannt, wenn die Zeile nicht zu sehen ist
            overview.SearchText = "I3";
            StringAssert.StartsWith(overview.ErrorText, "2 ungültige Namen. Q7: ");

            Row(overview, "I3").Name = "Neu";
            Assert.ThrowsExactly<InvalidOperationException>(() => _editor.ApplyIoOverview(overview));
            Assert.AreEqual(before, Text);

            row.Name = "Pumpe";
            StringAssert.StartsWith(overview.ErrorText, "VQ3: ");
            Row(overview, "VQ3").Name = "";
            Assert.IsTrue(overview.IsValid);
            Assert.AreEqual("", overview.ErrorText);
            _editor.ApplyIoOverview(overview);
            Assert.AreEqual("Neu", PortName(0, 0));
        }

        [TestMethod]
        public void Zugeklappte_Gruppe_bleibt_beim_Filtern_zu_und_oeffnet_sich_beim_Suchen()
        {
            var overview = _editor.CreateIoOverview();
            overview.Groups[1].IsExpanded = false;

            overview.OnlyUsed = true;
            Assert.IsFalse(overview.Groups[1].IsExpanded);
            Assert.AreEqual("4 von 768 Ports", overview.CountText, "Zuklappen ist kein Filter");

            overview.SearchText = "Q0";
            Assert.IsTrue(overview.Groups[1].IsExpanded);
        }

        [TestMethod]
        public void Enter_springt_durch_alle_Ports_auch_ueber_Gruppen()
        {
            var overview = _editor.CreateIoOverview();
            var dialog = new IoOverviewDialog(overview)
            {
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -10000,
                ShowActivated = false
            };
            dialog.Show();
            try
            {
                dialog.UpdateLayout();
                TextBox Focused() => (TextBox)FocusManager.GetFocusedElement(dialog);
                void Press(Key key) => Focused().RaiseEvent(
                    new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(dialog)!, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

                Assert.IsNull(dialog.PortList.SelectedItem);
                // Virtualisierung: Nicht mehr sichtbare Zeilen räumt WPF im Leerlauf ab
                void WaitForIdle() => dialog.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

                dialog.SearchBox.Focus();
                foreach (var row in overview.Rows)
                {
                    Press(Key.Enter);
                    Assert.AreSame(row, Focused().DataContext);
                }

                Press(Key.Enter);
                Assert.AreEqual("VQ127", ((IoOverviewRow)Focused().DataContext).PortLabel);
                Press(Key.Up);
                Assert.AreEqual("VQ126", ((IoOverviewRow)Focused().DataContext).PortLabel);

                WaitForIdle();
                Assert.IsLessThan(MaxCreatedRows, CountRows(dialog.PortList));

                // Zugeklappte Gruppen werden in beide Richtungen übersprungen
                overview.Groups[0].IsExpanded = false;
                overview.Groups[2].IsExpanded = false;
                dialog.SearchBox.Focus();
                Press(Key.Enter);
                Assert.AreEqual("Q0", ((IoOverviewRow)Focused().DataContext).PortLabel);
                for (int i = 0; i < 256; i++)
                    Press(Key.Enter);
                Assert.AreEqual("VQ0", ((IoOverviewRow)Focused().DataContext).PortLabel);
                Press(Key.Up);
                Assert.AreEqual("Q255", ((IoOverviewRow)Focused().DataContext).PortLabel);

                WaitForIdle();
                Assert.IsLessThan(MaxCreatedRows, CountRows(dialog.PortList));
                overview.Groups[0].IsExpanded = true;
                overview.Groups[2].IsExpanded = true;

                // Vom Ende direkt zum Anfang: Die erste Zeile ist dann noch nicht erzeugt
                dialog.SearchBox.Focus();
                Press(Key.Enter);
                Assert.AreEqual("I0", ((IoOverviewRow)Focused().DataContext).PortLabel);

                // Esc nimmt zuerst nur die Eingabe dieser Zeile zurück
                Focused().Text = new string('a', 33);
                Assert.IsFalse(overview.IsValid);
                Press(Key.Escape);
                Assert.AreEqual("", overview.Rows[0].Name);
                Assert.IsTrue(dialog.IsVisible);

                WaitForIdle();
                Assert.IsLessThan(MaxCreatedRows, CountRows(dialog.PortList));
            }
            finally
            {
                dialog.Close();
            }
        }

        /// <summary>
        /// WPF räumt nur von Zeit zu Zeit auf, bis dahin sammeln sich unabhängig von der Länge der Tabelle rund 200 Zeilen an.
        /// Ohne Virtualisierung wären es alle 768, mit zwei zugeklappten Gruppen 384.
        /// </summary>
        private const int MaxCreatedRows = 300;

        private static int CountRows(DependencyObject parent)
        {
            int count = parent is ListViewItem ? 1 : 0;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
                count += CountRows(VisualTreeHelper.GetChild(parent, i));
            return count;
        }
    }
}
