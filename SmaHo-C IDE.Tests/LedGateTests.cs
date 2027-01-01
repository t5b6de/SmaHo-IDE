using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.ViewModels.Settings;
using SmaHo_C_IDE.Views.Controls;
using SmaHo_C_IDE.Views.Dialogs;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Benutzer-LEDs: Bezeichnung, Auswahl im Dialog, Tauschen und Kopieren.</summary>
    [STATestClass]
    public class LedGateTests
    {
        private readonly TabControl _tabs = new();
        private readonly SchematicEditor _editor;

        /// <summary>Seite "Flur": I0 -> P5 (Enable). Seite "Bad": P0.</summary>
        public LedGateTests()
        {
            _editor = new SchematicEditor(_tabs) { Clipboard = new FakeClipboard() };
            _editor.LoadProject(new ProjectDocument
            {
                Pages =
                [
                    new PageDocument
                    {
                        Title = "Flur",
                        Gates =
                        [
                            new GateDocument { Key = 0, Type = GateType.DIn, Id = 0 },
                            new GateDocument { Key = 1, Type = GateType.Led, Id = 5, X = 200, Y = 20 }
                        ],
                        Nets =
                        [
                            new NetDocument
                            {
                                Segments =
                                [
                                    new SegmentDocument
                                    {
                                        From = new EndpointDocument { Gate = 0, Pin = 0 },
                                        To = new EndpointDocument { Gate = 1, Pin = 0 }
                                    }
                                ]
                            }
                        ]
                    },
                    new PageDocument { Title = "Bad", Gates = [new GateDocument { Key = 0, Type = GateType.Led, Id = 0 }] }
                ]
            });
        }

        private string Text => ProjectSerializer.Serialize(_editor.ExportProject());

        private LedGateViewModel Led(int page) => ((SchematicViewport)((TabItem)_tabs.Items[page]).Content).Canvas.Children
            .OfType<LedGateControl>().Select(c => (LedGateViewModel)c.ViewModel).Single();

        private LedGateSettingsViewModel OpenSettings() => (LedGateSettingsViewModel)Led(0).CreateSettingsViewModel()!;

        /// <summary>Die Nummer zählt ab 0, der Aufdruck auf der Platine ab 1.</summary>
        [TestMethod]
        [DataRow(0, "Master", "USR1")]
        [DataRow(3, "Master", "USR4")]
        [DataRow(4, "Slave 1", "USR1")]
        [DataRow(5, "Slave 1", "USR2")]
        [DataRow(8, "Slave 2", "USR1")]
        [DataRow(11, "Slave 2", "USR4")]
        [DataRow(12, "Slave 3", "USR1")]
        [DataRow(15, "Slave 3", "USR4")]
        public void Nummer_wird_in_Platine_und_Aufdruck_aufgeloest(int id, string board, string marking)
        {
            var gate = new LedGateViewModel(new LedGateModel(id));

            Assert.AreEqual($"P{id}", gate.PortLabel);
            Assert.AreEqual($"{board}\n{marking}", gate.PlaceText);
            StringAssert.StartsWith(gate.ToolTipText, $"Benutzer-LED P{id}\n{board} {marking}\n");
        }

        [TestMethod]
        public void Beschriftung_liegt_im_Gatter_und_fehlt_in_der_Vorschau()
        {
            var factory = new GateFactory(new IdManager());
            var control = factory.CreateGate(GateType.Led).Item2;
            control.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            control.Arrange(new Rect(control.DesiredSize));
            control.UpdateLayout();

            var texts = ((Panel)control.Content).Children.OfType<TextBlock>().ToList();
            var place = texts.Single(t => t.Text == "Master\nUSR1");
            Assert.IsLessThanOrEqualTo(94, Canvas.GetTop(place) + place.ActualHeight);
            Assert.AreEqual("P0", texts[^1].Text);

            // Die Kürzel stehen in der Reihenfolge Enable, Modus
            var pins = texts.Where(t => t.FontSize == 9).OrderBy(Canvas.GetTop).Select(t => t.Text).ToList();
            CollectionAssert.AreEqual(new[] { "EN", "M" }, pins);

            Assert.AreEqual(string.Empty, ((LedGateViewModel)factory.CreatePreview(GateType.Led).ViewModel).PlaceText);
        }

        [TestMethod]
        public void Dialog_zeigt_Platine_und_LED_zur_Auswahl()
        {
            var settings = OpenSettings();
            var content = (FrameworkElement)new GateSettingsDialog(settings).Content;
            content.Measure(new Size(600, 600));
            content.Arrange(new Rect(0, 0, 600, 600));
            content.UpdateLayout();

            var view = (LedGateSettingsView)VisualTreeHelper.GetChild(
                VisualTreeHelper.GetChild(((DockPanel)content).Children.OfType<ContentControl>().Single(), 0), 0);
            Assert.AreEqual(("Slave 1", "USR2"), (view.BoardBox.SelectedItem, view.LedBox.SelectedItem));

            view.BoardBox.SelectedItem = "Slave 3";
            view.LedBox.SelectedItem = "USR1";
            Assert.AreEqual("P12", settings.NumberText);
        }

        [TestMethod]
        public void Andere_LED_waehlen_ist_ein_Schritt()
        {
            string before = Text;
            var settings = OpenSettings();
            Assert.AreEqual(("Slave 1", "USR2", "P5"), (settings.Boards[settings.BoardIndex], settings.Leds[settings.LedIndex], settings.NumberText));

            settings.BoardIndex = 3;
            settings.LedIndex = 3;
            Assert.AreEqual("P15", settings.NumberText);
            Assert.IsNull(settings.Validate());
            _editor.CurrentPage.ApplyGateSettings(Led(0), settings);

            Assert.AreEqual("P15", Led(0).PortLabel);
            Assert.AreEqual("Slave 3\nUSR4", Led(0).PlaceText);
            _editor.Undo();
            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.CanUndo);
        }

        [TestMethod]
        public void Belegte_LED_verlangt_Zustimmung_und_tauscht_ueber_Zeichnungen()
        {
            string before = Text;
            var settings = OpenSettings();
            settings.BoardIndex = 0;
            settings.LedIndex = 0;

            StringAssert.Contains(settings.OccupiedText, "2: Bad");
            StringAssert.Contains(settings.Validate()!, "2: Bad");

            // Die Zustimmung gilt nur für diese LED
            settings.SwapPorts = true;
            settings.LedIndex = 1;
            Assert.IsFalse(settings.SwapPorts);
            settings.LedIndex = 0;
            Assert.IsNotNull(settings.Validate());

            settings.SwapPorts = true;
            Assert.IsNull(settings.Validate());
            _editor.CurrentPage.ApplyGateSettings(Led(0), settings);
            Assert.AreEqual(("P0", "P5"), (Led(0).PortLabel, Led(1).PortLabel));
            string after = Text;

            _editor.Undo();
            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.CanUndo);
            _editor.Redo();
            Assert.AreEqual(after, Text);
        }

        [TestMethod]
        public void Eingefuegte_LED_weicht_auf_die_naechste_freie_aus()
        {
            string before = Text;
            _editor.SelectAll();
            _editor.Copy();
            _editor.Paste(atMouse: false);

            var page = _editor.ExportProject().Pages[0];
            CollectionAssert.AreEqual(new int?[] { 5, 1 }, page.Gates.Where(g => g.Type == GateType.Led).Select(g => g.Id).ToList());
            Assert.HasCount(2, page.Nets);
            StringAssert.Contains(_editor.StatusText, "2 Ports geändert");

            _editor.Undo();
            Assert.AreEqual(before, Text);
        }

        [TestMethod]
        public void Uebersicht_der_Namen_enthaelt_keine_LEDs()
        {
            Assert.IsFalse(_editor.CreateIoOverview().Rows.Any(r => r.Type == GateType.Led));
            Assert.ThrowsExactly<ArgumentException>(() => new IoNameTable().SetName(GateType.Led, 0, "Alarm"));
        }
    }
}
