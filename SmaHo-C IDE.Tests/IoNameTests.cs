using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.ViewModels.Settings;
using SmaHo_C_IDE.Views.Controls;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Portnummern und Namen der Ein-/Ausgänge über den tatsächlichen Editor (ohne Fenster).</summary>
    [STATestClass]
    public class IoNameTests
    {
        private readonly TabControl _tabs = new();
        private readonly SchematicEditor _editor;

        /// <summary>
        /// Seite "Flur": I3 -> Q0, dazu I4. Seite "Bad": I5 -> Q1, VI2, VQ2. Seite "Leer" ohne Gatter.
        /// Namen haben I3, I5 und der nicht platzierte I9.
        /// </summary>
        public IoNameTests()
        {
            _editor = new SchematicEditor(_tabs);
            static GateDocument Gate(int key, GateType type, int id, double x, double y) => new() { Key = key, Type = type, Id = id, X = x, Y = y };
            static NetDocument Wire() => new()
            {
                Segments =
                [
                    new SegmentDocument
                    {
                        From = new EndpointDocument { Gate = 0, Pin = 0 },
                        To = new EndpointDocument { Gate = 1, Pin = 0 }
                    }
                ]
            };
            static IoNameDocument Name(int id, string name) => new() { Type = GateType.DIn, Id = id, Name = name };

            _editor.LoadProject(new ProjectDocument
            {
                IoNames = [Name(3, "Taster Flur"), Name(5, "Taster Bad"), Name(9, "Reserve")],
                Pages =
                [
                    new PageDocument
                    {
                        Title = "Flur",
                        Gates = [Gate(0, GateType.DIn, 3, 0, 0), Gate(1, GateType.DOut, 0, 200, 60), Gate(2, GateType.DIn, 4, 0, 200)],
                        Nets = [Wire()]
                    },
                    new PageDocument
                    {
                        Title = "Bad",
                        Gates =
                        [
                            Gate(0, GateType.DIn, 5, 40, 0), Gate(1, GateType.DOut, 1, 300, 100),
                            Gate(2, GateType.VIn, 2, 0, 200), Gate(3, GateType.VOut, 2, 200, 200)
                        ],
                        Nets = [Wire()]
                    },
                    new PageDocument { Title = "Leer" }
                ]
            });
        }

        private string Text => ProjectSerializer.Serialize(_editor.ExportProject());

        private SchematicViewport Viewport(int page) => (SchematicViewport)((TabItem)_tabs.Items[page]).Content;

        private IoGateViewModel Gate(int page, int index) =>
            (IoGateViewModel)Viewport(page).Canvas.Children.OfType<LogicGateBaseControl>().ElementAt(index).ViewModel;

        private IoGateSettingsViewModel OpenSettings(int page, int index)
        {
            _tabs.SelectedIndex = page;
            return (IoGateSettingsViewModel)Gate(page, index).CreateSettingsViewModel()!;
        }

        /// <summary>Wie OK im Dialog. Gibt die Fehlermeldung zurück, wenn der Dialog offen bliebe.</summary>
        private string? Confirm(int page, int index, IoGateSettingsViewModel settings)
        {
            string? error = settings.Validate();
            if (error == null)
                _editor.CurrentPage.ApplyGateSettings(Gate(page, index), settings);
            return error;
        }

        private string? SetName(int page, int index, string name)
        {
            var settings = OpenSettings(page, index);
            settings.NameText = name;
            return Confirm(page, index, settings);
        }

        private string? NameOf(GateType type, int id) =>
            _editor.ExportProject().IoNames.SingleOrDefault(n => n.Type == type && n.Id == id)?.Name;

        /// <summary>Alles außer Portnummern und Namen.</summary>
        private string Drawing()
        {
            var project = _editor.ExportProject();
            project.IoNames.Clear();
            foreach (var gate in project.Pages.SelectMany(p => p.Gates))
                gate.Id = 0;
            return ProjectSerializer.Serialize(project);
        }

        private static void Click(UIElement element) =>
            element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });

        [TestMethod]
        [DataRow(0, 0, "I3", GateType.DIn, 3)]
        [DataRow(0, 1, "Q0", GateType.DOut, 0)]
        [DataRow(1, 2, "VI2", GateType.VIn, 2)]
        [DataRow(1, 3, "VQ2", GateType.VOut, 2)]
        public void Name_ist_ein_Schritt_und_zaehlt_wie_am_Gatter(int page, int index, string label, GateType type, int id)
        {
            string before = Text;
            var settings = OpenSettings(page, index);
            Assert.AreEqual(label, settings.PortPrefix + settings.PortText);
            Assert.AreEqual(label, Gate(page, index).PortLabel);

            Assert.IsNull(SetName(page, index, "  Lampe Süd "));

            Assert.AreEqual("Lampe Süd", NameOf(type, id));
            Assert.AreEqual("Lampe Süd", Gate(page, index).PortName);
            StringAssert.Contains(Gate(page, index).ToolTipText, "Lampe Süd");
            string after = Text;

            _editor.Undo();
            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.CanUndo);
            _editor.Redo();
            Assert.AreEqual(after, Text);
            Assert.AreEqual("Lampe Süd", Gate(page, index).PortName);
        }

        [TestMethod]
        public void Leerer_Name_entfernt_den_Eintrag()
        {
            Assert.IsNull(SetName(0, 0, " "));

            Assert.IsNull(NameOf(GateType.DIn, 3));
            Assert.IsNull(Gate(0, 0).PortName);
        }

        [TestMethod]
        public void Bestaetigen_ohne_Aenderung_ergibt_keinen_Schritt()
        {
            Assert.IsNull(Confirm(0, 0, OpenSettings(0, 0)));
            Assert.IsFalse(_editor.CanUndo);
        }

        [TestMethod]
        public void Undo_eines_Namens_zeigt_die_Seite_mit_dem_Gatter()
        {
            SetName(1, 2, "App");
            _tabs.SelectedIndex = 2;

            _editor.Undo();
            Assert.AreEqual(1, _tabs.SelectedIndex);
            Assert.IsNull(Gate(1, 2).PortName);

            _tabs.SelectedIndex = 0;
            _editor.Redo();
            Assert.AreEqual(1, _tabs.SelectedIndex);
            Assert.AreEqual("App", Gate(1, 2).PortName);
        }

        [TestMethod]
        public void Namensfeld_folgt_der_Portnummer()
        {
            var settings = OpenSettings(0, 0);
            Assert.AreEqual("Taster Flur", settings.NameText);

            settings.PortText = "9";
            Assert.AreEqual("Reserve", settings.NameText);
            Assert.IsFalse(settings.IsOccupied);

            settings.NameText = "Neu";
            settings.PortText = "";
            Assert.IsFalse(settings.HasValidPort);
            Assert.AreEqual("", settings.NameText);
            settings.PortText = "9";
            Assert.AreEqual("Neu", settings.NameText, "Eingabe geht beim Wechseln nicht verloren");

            // Nur der angezeigte Name wird übernommen
            settings.PortText = "8";
            Assert.IsNull(Confirm(0, 0, settings));
            Assert.AreEqual("Reserve", NameOf(GateType.DIn, 9));
            Assert.AreEqual("Taster Flur", NameOf(GateType.DIn, 3));
            Assert.IsNull(Gate(0, 0).PortName);
        }

        [TestMethod]
        public void Wechsel_auf_freien_Port_gibt_den_alten_frei()
        {
            string before = Text;
            string drawing = Drawing();
            var settings = OpenSettings(0, 0);
            settings.PortText = "9";
            Assert.IsNull(Confirm(0, 0, settings));

            Assert.AreEqual("I9", Gate(0, 0).PortLabel);
            Assert.AreEqual("Reserve", Gate(0, 0).PortName);
            Assert.AreEqual(9, _editor.CurrentPage.LogicalConnections.Single().FromGateId);
            Assert.AreEqual(drawing, Drawing());

            // I0 bis I2 sind frei, danach folgt der frei gewordene I3 mit seinem Namen
            _editor.AddGateType(GateType.DIn);
            _editor.CurrentEditMode = EditMode.AddGate;
            for (int i = 0; i < 4; i++)
                Click(Viewport(0).Surface);
            Assert.AreEqual("I3", Gate(0, 6).PortLabel);
            Assert.AreEqual("Taster Flur", Gate(0, 6).PortName);

            for (int i = 0; i < 5; i++)
                _editor.Undo();
            Assert.AreEqual(before, Text);
        }

        [TestMethod]
        public void Belegter_Port_nennt_die_Seite_und_verlangt_Zustimmung()
        {
            var settings = OpenSettings(0, 0);
            settings.PortText = "5";

            Assert.IsTrue(settings.IsOccupied);
            StringAssert.Contains(settings.OccupiedText, "2: Bad");
            StringAssert.Contains(settings.Validate()!, "2: Bad");

            // Zustimmung gilt nicht für eine andere Nummer
            settings.SwapPorts = true;
            settings.PortText = "4";
            Assert.IsFalse(settings.SwapPorts);
            StringAssert.Contains(settings.Validate()!, "1: Flur");
            Assert.IsFalse(_editor.CanUndo);
        }

        [TestMethod]
        [DataRow("5", 1, 0)]
        [DataRow("4", 0, 2)]
        public void Tauschen_ist_ein_Schritt_und_laesst_die_Zeichnung_unveraendert(string port, int otherPage, int otherIndex)
        {
            string before = Text;
            string drawing = Drawing();
            string? otherName = NameOf(GateType.DIn, int.Parse(port));
            var settings = OpenSettings(0, 0);
            settings.PortText = port;
            settings.SwapPorts = true;

            Assert.IsNull(Confirm(0, 0, settings));

            Assert.AreEqual($"I{port}", Gate(0, 0).PortLabel);
            Assert.AreEqual(otherName, Gate(0, 0).PortName);
            Assert.AreEqual("I3", Gate(otherPage, otherIndex).PortLabel);
            Assert.AreEqual("Taster Flur", Gate(otherPage, otherIndex).PortName);
            Assert.AreEqual(drawing, Drawing());
            string after = Text;

            _editor.Undo();
            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.CanUndo);
            Assert.AreEqual("I3", Gate(0, 0).PortLabel);

            _editor.Redo();
            Assert.AreEqual(after, Text);
            Assert.IsFalse(_editor.CanRedo);

            // Tauschen nach Undo/Redo arbeitet mit den neu aufgebauten Seiten
            settings = OpenSettings(0, 0);
            settings.PortText = "3";
            settings.SwapPorts = true;
            Assert.IsNull(Confirm(0, 0, settings));
            Assert.AreEqual(before, Text);
        }

        [TestMethod]
        public void Tauschen_mit_neuem_Namen_ist_ein_gemeinsamer_Schritt()
        {
            string before = Text;
            var settings = OpenSettings(0, 0);
            settings.PortText = "5";
            settings.SwapPorts = true;
            settings.NameText = "Neu";

            Assert.IsNull(Confirm(0, 0, settings));

            Assert.AreEqual("Neu", Gate(0, 0).PortName);
            Assert.AreEqual("Taster Flur", Gate(1, 0).PortName);
            _editor.Undo();
            Assert.AreEqual(before, Text);
        }

        [TestMethod]
        [DataRow(0, 0, "256")]
        [DataRow(1, 2, "128")]
        [DataRow(0, 0, "-1")]
        [DataRow(0, 0, "")]
        [DataRow(0, 0, "I4")]
        [DataRow(0, 0, "99999999999")]
        public void Ungueltige_Portnummer_wird_abgelehnt(int page, int index, string port)
        {
            var settings = OpenSettings(page, index);
            settings.PortText = port;
            Assert.IsNotNull(settings.Validate());
        }

        [TestMethod]
        [DataRow(1, 2, "127")]
        [DataRow(0, 0, "255")]
        public void Hoechste_Portnummer_ist_zulaessig(int page, int index, string port)
        {
            var settings = OpenSettings(page, index);
            settings.PortText = port;
            Assert.IsNull(Confirm(page, index, settings));
        }

        [TestMethod]
        [DataRow(32, 0, true)]
        [DataRow(33, 0, false)]
        [DataRow(0, 16, true)]
        [DataRow(1, 16, false)] // 17 Zeichen, aber 33 Byte
        [DataRow(30, 1, true)]
        public void Grenze_zaehlt_Bytes_und_nicht_Zeichen(int ascii, int umlauts, bool isValid)
        {
            string name = new string('a', ascii) + new string('ä', umlauts);
            foreach (var (page, index) in new[] { (0, 0), (0, 1), (1, 2), (1, 3) })
            {
                Assert.AreEqual(isValid, SetName(page, index, name) == null);
                Assert.AreEqual(isValid, Gate(page, index).PortName == name);
            }
        }

        [TestMethod]
        public void Leerzeichen_am_Rand_zaehlen_nicht_mit()
        {
            var settings = OpenSettings(0, 0);
            settings.NameText = " " + new string('a', 32) + " ";
            Assert.AreEqual("32 von 32 Byte", settings.NameBytesText);
            Assert.IsNull(settings.Validate());
        }

        [TestMethod]
        public void Name_bleibt_nach_dem_Loeschen_von_Gatter_und_Seite_am_Port()
        {
            _editor.CurrentEditMode = EditMode.Remove;
            Click(Viewport(0).Canvas.Children.OfType<LogicGateBaseControl>().First());
            _editor.DeletePage(_editor.CurrentPage);

            Assert.AreEqual("Taster Flur", NameOf(GateType.DIn, 3));
            Assert.HasCount(3, _editor.ExportProject().IoNames);
        }

        [TestMethod]
        public void Lange_Namen_aendern_weder_Groesse_noch_Pins()
        {
            string[] names = ["WWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWW", "Deckenlampe Wohnzimmer Süd link"];
            foreach (var (page, index) in new[] { (0, 0), (0, 1), (1, 2), (1, 3) })
            {
                foreach (string name in names)
                {
                    Assert.IsNull(SetName(page, index, name));
                    var control = Viewport(page).Canvas.Children.OfType<LogicGateBaseControl>().ElementAt(index);
                    var size = new Size(double.PositiveInfinity, double.PositiveInfinity);
                    control.Measure(size);
                    control.Arrange(new Rect(control.DesiredSize));
                    control.UpdateLayout();

                    var label = (TextBlock)control.FindName("NameLabel");
                    Assert.AreEqual(name, label.Text);
                    Assert.IsGreaterThan(0, label.ActualHeight);
                    // Gatterkörper: x 10 bis 70, y 5 bis 95
                    Assert.IsLessThanOrEqualTo(70, Canvas.GetLeft(label) + label.ActualWidth);
                    Assert.IsLessThanOrEqualTo(95, Canvas.GetTop(label) + label.ActualHeight);
                    Assert.AreEqual(new Size(80, 108), control.DesiredSize);
                    Assert.AreEqual(40, control.ViewModel.Anchors.Single().Y);
                    StringAssert.Contains((string)control.ToolTip, name);
                }
            }
        }

        [TestMethod]
        [DataRow("K4.2", 1, 10.0, false)]
        [DataRow("Licht Bad", 1, 10.0, false)]
        [DataRow("K4.2 Drainagepumpe", 2, 8.0, false)]
        [DataRow("Rollladensteuerung", 1, 8.0, true)]
        [DataRow("Rollladensteuerung Süd", 2, 8.0, true)]
        public void Langes_Wort_wird_verkleinert_und_erst_dann_gekuerzt(string name, int lines, double fontSize, bool isTrimmed)
        {
            var label = ArrangedLabel(name);
            Assert.AreEqual(fontSize, label.FontSize);
            Assert.AreEqual(lines * fontSize * label.FontFamily.LineSpacing, label.ActualHeight, 0.1);
            Assert.AreEqual(isTrimmed, LongestWordWidth(label) > label.Width - label.Padding.Left - label.Padding.Right);
            Assert.AreEqual(TextTrimming.CharacterEllipsis, label.TextTrimming);
        }

        [TestMethod]
        public void Schrift_wird_nur_so_weit_wie_noetig_verkleinert_und_wieder_gross()
        {
            var label = ArrangedLabel("Taster Wohnzimmer");
            Assert.IsTrue(label.FontSize is > 8 and < 10);
            Assert.IsLessThanOrEqualTo(label.Width - label.Padding.Left - label.Padding.Right, LongestWordWidth(label));

            Assert.AreEqual(10, ArrangedLabel("Licht").FontSize);
        }

        private TextBlock ArrangedLabel(string name)
        {
            Assert.IsNull(SetName(0, 1, name));
            var control = Viewport(0).Canvas.Children.OfType<LogicGateBaseControl>().ElementAt(1);
            control.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            control.Arrange(new Rect(control.DesiredSize));
            control.UpdateLayout();
            return (TextBlock)control.FindName("NameLabel");
        }

        private static double LongestWordWidth(TextBlock label) => new FormattedText(label.Text, CultureInfo.CurrentCulture,
            label.FlowDirection, new Typeface(label.FontFamily, label.FontStyle, label.FontWeight, label.FontStretch),
            label.FontSize, Brushes.Black, 1.0).MinWidth;
    }
}
