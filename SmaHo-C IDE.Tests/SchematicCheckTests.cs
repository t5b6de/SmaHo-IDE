using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.Views.Controls;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Schaltplanprüfung über den tatsächlichen Editor (ohne Fenster).</summary>
    [STATestClass]
    public class SchematicCheckTests
    {
        private readonly TabControl _tabs = new();
        private readonly SchematicEditor _editor;

        /// <summary>
        /// Seite 1: B0 ohne Verbindung (zwei Warnungen). Seite 2: Schleife B1 -> B2 -> B1 (ein Fehler), davor B3 ohne Verbindung.
        /// </summary>
        public SchematicCheckTests()
        {
            _editor = new SchematicEditor(_tabs);
            _editor.LoadProject(new ProjectDocument
            {
                Pages =
                [
                    new PageDocument { Title = "Bad", Gates = [Gate(0, GateType.And, 0)] },
                    new PageDocument
                    {
                        Title = "Bad",
                        Gates = [Gate(0, GateType.And, 3), Gate(1, GateType.Not, 1), Gate(2, GateType.Not, 2)],
                        Nets = [Wire(1, 1, 2, 0), Wire(2, 1, 1, 0)]
                    }
                ]
            });
        }

        private SchematicCheckViewModel Check => _editor.Check;

        private string Text => ProjectSerializer.Serialize(_editor.ExportProject());

        private CheckMessageViewModel Loop => Check.Messages.Single(m => m.IsError);

        private static GateDocument Gate(int key, GateType type, int id) => new() { Key = key, Type = type, Id = id, X = key * 200 };

        private static NetDocument Wire(int fromGate, int fromPin, int toGate, int toPin) => new()
        {
            Segments =
            [
                new SegmentDocument
                {
                    From = new EndpointDocument { Gate = fromGate, Pin = fromPin },
                    To = new EndpointDocument { Gate = toGate, Pin = toPin }
                }
            ]
        };

        private void Load(params GateDocument[] gates) =>
            _editor.LoadProject(new ProjectDocument { Pages = [new PageDocument { Title = "Flur", Gates = [.. gates] }] });

        private LogicGateBaseControl Control(int page, int index) =>
            ((SchematicViewport)((TabItem)_tabs.Items[page]).Content).Canvas.Children.OfType<LogicGateBaseControl>().ElementAt(index);

        private static void Click(UIElement element) =>
            element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });

        private void Delete(int page, int index)
        {
            _tabs.SelectedIndex = page;
            _editor.CurrentEditMode = EditMode.Remove;
            Click(Control(page, index));
        }

        private void AssertNoJump(CheckLocation location)
        {
            int tab = _tabs.SelectedIndex;
            _editor.JumpToLocation(location);
            Assert.AreEqual(tab, _tabs.SelectedIndex);
            Assert.AreEqual(StatusSeverity.Warning, _editor.StatusSeverity);
            StringAssert.Contains(_editor.StatusText, "F7");
        }

        [TestMethod]
        public void Pruefen_aendert_nichts_am_Projekt()
        {
            _editor.NewProject();
            string before = Text;

            _editor.CheckSchematic();

            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.IsModified);
            Assert.IsFalse(_editor.CanUndo);
            Assert.IsFalse(Check.IsOutdated);
        }

        [TestMethod]
        public void Pruefen_behaelt_Wiederholen()
        {
            Delete(0, 0);
            _editor.Undo();

            _editor.CheckSchematic();

            Assert.IsTrue(_editor.CanRedo);
            Assert.IsFalse(_editor.CanUndo);
        }

        [TestMethod]
        public void Pruefen_beendet_kein_laufendes_Verschieben()
        {
            var gate = Control(0, 0);
            gate.BeginDrag(new Point(0, 0), new Point(0, 0));
            gate.DragTo(new Point(100, 100), new Point(100, 100));

            _editor.CheckSchematic();

            Assert.IsTrue(gate.IsDragging);
            Assert.IsFalse(_editor.CanUndo);

            // Der Abbruch baut die Seite neu auf, die Verweise sind damit ungültig
            _editor.HandleEscape();
            Assert.IsTrue(Check.IsOutdated);
            AssertNoJump(Check.Messages.Last(m => m.Locations[0].Gate == gate.ViewModel).Locations[0]);
        }

        [TestMethod]
        public void Pruefen_laesst_das_Umbenennen_offen()
        {
            var header = (PageTabHeader)((TabItem)_tabs.Items[0]).Header;
            header.BeginEdit();
            header.TitleBox.Text = "Keller";

            _editor.CheckSchematic();
            Assert.IsTrue(_editor.IsRenamingPage);
            Assert.IsFalse(_editor.CanUndo);

            header.FinishEdit();
            Assert.IsTrue(Check.IsOutdated);
        }

        [TestMethod]
        public void Fehler_stehen_vor_Warnungen_und_werden_gezaehlt()
        {
            Assert.IsFalse(Check.HasResult);

            _editor.CheckSchematic();

            Assert.IsTrue(Check.IsExpanded);
            Assert.IsTrue(Check.Messages[0].IsError);
            Assert.AreEqual(1, Check.ErrorCount);
            Assert.AreEqual(4, Check.WarningCount);
            Assert.AreEqual("1 Fehler, 4 Warnungen", Check.SummaryText);
            Assert.AreEqual(StatusSeverity.Error, _editor.StatusSeverity);
        }

        [TestMethod]
        public void Ohne_Meldungen_gibt_es_eine_Bestaetigung()
        {
            _editor.NewProject();
            Assert.IsFalse(Check.IsClean);

            _editor.CheckSchematic();

            Assert.IsTrue(Check.IsClean);
            Assert.AreEqual("keine Fehler, keine Warnungen", Check.SummaryText);
            Assert.AreEqual(StatusSeverity.Info, _editor.StatusSeverity);
        }

        [TestMethod]
        public void Fundstellen_gehoeren_zu_den_richtigen_Gattern()
        {
            _editor.CheckSchematic();

            CollectionAssert.AreEqual(new[] { Control(1, 1).ViewModel, Control(1, 2).ViewModel }, Loop.Locations.Select(l => l.Gate).ToArray());
            CollectionAssert.AreEqual(new[] { "B1 (Zeichnung 2: Bad)", "B2 (Zeichnung 2: Bad)" }, Loop.Locations.Select(l => l.Text).ToArray());
            foreach (var message in Check.Messages.Where(m => !m.IsError))
                StringAssert.StartsWith(message.Text, message.Locations.Single().GateLabel + ":");
        }

        [TestMethod]
        public void Wiederholter_Sprung_erreicht_alle_Fundstellen_reihum()
        {
            _editor.CheckSchematic();

            _editor.JumpToNextLocation(Loop);
            Assert.AreEqual(1, _tabs.SelectedIndex);
            Assert.AreEqual("B1 in Zeichnung 2: Bad.", _editor.StatusText);
            Assert.IsTrue(Control(1, 1).HasAnimatedProperties);
            Assert.IsFalse(Control(1, 2).HasAnimatedProperties);

            _editor.JumpToNextLocation(Loop);
            Assert.AreEqual("B2 in Zeichnung 2: Bad.", _editor.StatusText);
            Assert.IsTrue(Control(1, 2).HasAnimatedProperties);

            _editor.JumpToNextLocation(Loop);
            Assert.AreEqual("B1 in Zeichnung 2: Bad.", _editor.StatusText);

            // Nach einer anderen Meldung beginnt die Reihe von vorn
            _editor.JumpToNextLocation(Check.Messages[1]);
            Assert.AreEqual(0, _tabs.SelectedIndex);
            _editor.JumpToNextLocation(Loop);
            Assert.AreEqual("B1 in Zeichnung 2: Bad.", _editor.StatusText);
            Assert.IsFalse(Check.IsOutdated);
        }

        [TestMethod]
        public void Meldung_ohne_Fundstelle_springt_nicht()
        {
            _tabs.SelectedIndex = 1;

            _editor.JumpToNextLocation(new CheckMessageViewModel(MessageSeverity.Error, "Name", []));

            Assert.AreEqual(1, _tabs.SelectedIndex);
        }

        [TestMethod]
        public void Fundstelle_ohne_Gatter_wechselt_nur_die_Seite()
        {
            _editor.CheckSchematic();

            _editor.JumpToLocation(Loop.Locations[0] with { Gate = null });

            Assert.AreEqual(1, _tabs.SelectedIndex);
            Assert.AreEqual(StatusSeverity.Info, _editor.StatusSeverity);
        }

        [TestMethod]
        public void Nach_einer_Aenderung_ist_die_Liste_veraltet_aber_nicht_leer()
        {
            _editor.CheckSchematic();
            int count = Check.Messages.Count;
            _tabs.SelectedIndex = 1;
            Assert.IsFalse(Check.IsOutdated);

            _tabs.SelectedIndex = 0;
            _editor.AddGateType(GateType.And);
            _editor.CurrentEditMode = EditMode.AddGate;
            Click(_editor.CurrentPage.Viewport.Surface);

            Assert.IsTrue(Check.IsOutdated);
            Assert.HasCount(count, Check.Messages);

            _editor.CheckSchematic();
            Assert.IsFalse(Check.IsOutdated);
            Assert.HasCount(count + 2, Check.Messages);
        }

        [TestMethod]
        public void Namen_aendern_veraltet_die_Liste()
        {
            _editor.CheckSchematic();
            var overview = _editor.CreateIoOverview();
            overview.Rows[0].Name = "Taster";
            _editor.ApplyIoOverview(overview);
            Assert.IsTrue(Check.IsOutdated);
        }

        /// <summary>Das gelöschte Gatter steht vor den anderen, ein neuer Export vergäbe deren Verweise anders.</summary>
        [TestMethod]
        public void Geloeschtes_Gatter_verfaelscht_die_uebrigen_Spruenge_nicht()
        {
            _editor.CheckSchematic();
            var deleted = Check.Messages.First(m => m.Text.StartsWith("B3")).Locations[0];
            var second = Control(1, 2);

            Delete(1, 0);
            _tabs.SelectedIndex = 0;

            Assert.IsTrue(Check.IsOutdated);
            AssertNoJump(deleted);
            _editor.JumpToLocation(Loop.Locations[1]);
            Assert.AreEqual(1, _tabs.SelectedIndex);
            Assert.AreEqual("B2 in Zeichnung 2: Bad.", _editor.StatusText);
            Assert.IsTrue(second.HasAnimatedProperties);
        }

        [TestMethod]
        public void Durch_Undo_neu_aufgebaute_Seite_wird_nicht_angesprungen()
        {
            Delete(1, 0);
            _editor.CheckSchematic();

            _editor.Undo();
            _tabs.SelectedIndex = 0;

            Assert.IsTrue(Check.IsOutdated);
            AssertNoJump(Loop.Locations[0]);

            // Seite 1 blieb unverändert, ihre Gatter sind noch dieselben
            _tabs.SelectedIndex = 1;
            _editor.JumpToLocation(Check.Messages.First(m => m.Text.StartsWith("B0")).Locations[0]);
            Assert.AreEqual(0, _tabs.SelectedIndex);
        }

        [TestMethod]
        public void Geloeschte_Seite_verschiebt_die_Spruenge_nicht()
        {
            _editor.CheckSchematic();
            var onDeletedPage = Check.Messages.First(m => m.Text.StartsWith("B0")).Locations[0];
            _tabs.SelectedIndex = 0;
            _editor.DeletePage(_editor.CurrentPage);

            AssertNoJump(onDeletedPage);
            _editor.JumpToLocation(Loop.Locations[0]);
            Assert.AreEqual("B1 in Zeichnung 1: Bad.", _editor.StatusText);
        }

        [TestMethod]
        public void Neues_oder_geoeffnetes_Projekt_leert_die_Liste()
        {
            _editor.CheckSchematic();
            _editor.NewProject();
            AssertEmpty();

            string path = Path.GetTempFileName();
            try
            {
                _editor.SaveProject(path);
                _editor.CheckSchematic();
                Assert.IsTrue(Check.HasResult);
                _editor.OpenProject(path);
                AssertEmpty();
            }
            finally
            {
                File.Delete(path);
            }

            void AssertEmpty()
            {
                Assert.IsFalse(Check.HasResult);
                Assert.IsFalse(Check.IsOutdated);
                Assert.IsEmpty(Check.Messages);
                Assert.IsEmpty(Check.Usage);
            }
        }

        [TestMethod]
        public void Fehlgeschlagenes_Laden_behaelt_die_Liste()
        {
            _editor.CheckSchematic();

            Assert.ThrowsExactly<InvalidDataException>(() => Load(Gate(0, GateType.And, 0), Gate(1, GateType.And, 0)));

            Assert.IsTrue(Check.HasResult);
            Assert.IsFalse(Check.IsOutdated);
        }

        [TestMethod]
        public void Auslastung_mit_unbekannter_und_bekannter_Listenzahl()
        {
            _editor.CheckSchematic();
            Assert.AreEqual("4 / 1000", UsageText(ControllerResource.StandardGates));
            Assert.AreEqual("unbekannt / 45", UsageText(ControllerResource.Lists));

            Load(Gate(0, GateType.DelayOn, 0), Gate(1, GateType.VIn, 5));
            _editor.CheckSchematic();

            CollectionAssert.AreEqual(
                new[] { "0 / 1000", "1 / 45", "0 / 30", "0 / 45", "0 / 256", "0 / 256", "1 / 128", "0 / 128", "0 / 16" },
                Check.Usage.Select(u => u.UsageText).ToArray());

            string UsageText(ControllerResource resource) => Check.Usage.Single(u => u.Usage.Resource == resource).UsageText;
        }
    }
}
