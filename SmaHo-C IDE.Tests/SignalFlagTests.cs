using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.ViewModels.Settings;
using SmaHo_C_IDE.Views.Controls;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Seitenübergreifende Signale über den tatsächlichen Editor (ohne Fenster).</summary>
    [STATestClass]
    public class SignalFlagTests
    {
        private readonly TabControl _tabs = new();
        private readonly SchematicEditor _editor;

        public SignalFlagTests()
        {
            _editor = new SchematicEditor(_tabs);
            LoadSample(GateType.And);
        }

        private string Text => ProjectSerializer.Serialize(_editor.ExportProject());

        /// <summary>
        /// Drei Seiten, zwei davon gleichnamig. Seite 1: Gatter -> Quelle "Licht", dazu ein Ziel "Rück" am Gattereingang.
        /// Seite 2: Ziel "Licht" -> NOT -> Quelle ohne Namen. Seite 3: weiteres Ziel "licht".
        /// </summary>
        private void LoadSample(GateType gateOnFirstPage)
        {
            static GateDocument Flag(int key, GateType type, string? signal, double x) => new() { Key = key, Type = type, Signal = signal, X = x };
            static NetDocument Wire(int fromGate, int fromPin, int toGate, int toPin) => new()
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
            int outputPin = gateOnFirstPage == GateType.And ? 4 : 2;

            _editor.LoadProject(new ProjectDocument
            {
                Pages =
                [
                    new PageDocument
                    {
                        Title = "Flur",
                        Gates =
                        [
                            Flag(0, GateType.SignalTarget, "Rück", 0),
                            new GateDocument { Key = 1, Type = gateOnFirstPage, Id = 0, X = 200 },
                            Flag(2, GateType.SignalSource, "Licht", 400)
                        ],
                        Nets = [Wire(0, 0, 1, 0), Wire(1, outputPin, 2, 0)]
                    },
                    new PageDocument
                    {
                        Title = "Bad",
                        Gates =
                        [
                            Flag(0, GateType.SignalTarget, "Licht", 0),
                            new GateDocument { Key = 1, Type = GateType.Not, Id = 1, X = 200 },
                            Flag(2, GateType.SignalSource, null, 400)
                        ],
                        Nets = [Wire(0, 0, 1, 0), Wire(1, 1, 2, 0)]
                    },
                    new PageDocument { Title = "Bad", Gates = [Flag(0, GateType.SignalTarget, "licht", 0)] }
                ]
            });
        }

        private List<SignalFlagControl> FlagControls(int page) =>
            ((SchematicViewport)((TabItem)_tabs.Items[page]).Content).Canvas.Children.OfType<SignalFlagControl>().ToList();

        private SignalFlagViewModel Flag(int page, int index) => (SignalFlagViewModel)FlagControls(page)[index].ViewModel;

        private string?[] SignalNames => _editor.ExportProject().Pages.SelectMany(p => p.Gates)
            .Where(g => SignalFlagModel.IsSignalType(g.Type)).Select(g => g.Signal).ToArray();

        /// <summary>Wie Doppelklick, Eingabe und OK. Gibt die Fehlermeldung zurück, wenn der Dialog offen bliebe.</summary>
        private string? SetSignal(int page, int index, string name)
        {
            _tabs.SelectedIndex = page;
            var flag = Flag(page, index);
            var settings = flag.CreateSettingsViewModel()!;
            if (settings is SignalSourceSettingsViewModel source)
                source.NameText = name;
            else if (settings is SignalTargetSettingsViewModel target)
                target.SelectedSignal = target.Signals.FirstOrDefault(s => s.Name == name);

            string? error = settings.Validate();
            if (error == null)
                _editor.CurrentPage.ApplyGateSettings(flag, settings);
            return error;
        }

        private static void Click(UIElement element) =>
            element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });

        private static TextBlock Link(SignalFlagControl control) =>
            ((Canvas)control.Content).Children.OfType<TextBlock>().Last();

        [TestMethod]
        public void Flaggen_zeigen_die_Seiten_der_Gegenstellen()
        {
            Assert.AreEqual("→ Bad, Bad", Flag(0, 1).LinkText);
            StringAssert.Contains(Flag(0, 1).ToolTipText, "2: Bad\n3: Bad");
            Assert.AreEqual("← Flur", Flag(1, 0).LinkText);
            Assert.AreEqual("← Flur", Flag(2, 0).LinkText);
            Assert.IsFalse(Flag(0, 1).HasWarning);
            Assert.IsFalse(Flag(1, 0).HasWarning);
        }

        [TestMethod]
        public void Umbenannte_Seite_erscheint_an_den_Flaggen()
        {
            var header = (PageTabHeader)((TabItem)_tabs.Items[0]).Header;
            header.BeginEdit();
            header.TitleBox.Text = "Keller";
            header.FinishEdit();
            Assert.AreEqual("← Keller", Flag(1, 0).LinkText);

            _editor.Undo();
            Assert.AreEqual("← Flur", Flag(1, 0).LinkText);
        }

        [TestMethod]
        public void Ziel_ohne_Quelle_wird_als_Warnung_angezeigt()
        {
            Assert.IsTrue(Flag(0, 0).HasWarning);
            Assert.AreEqual("keine Quelle", Flag(0, 0).LinkText);
            StringAssert.Contains(_editor.PageStatsText, "Offene Signale: 1");
        }

        [TestMethod]
        public void Quelle_umbenennen_nimmt_Ziele_aller_Seiten_in_einem_Schritt_mit()
        {
            string before = Text;

            Assert.IsNull(SetSignal(0, 1, "  Lampe_1 "));

            CollectionAssert.AreEqual(new[] { "Rück", "Lampe_1", "Lampe_1", null, "Lampe_1" }, SignalNames);
            Assert.AreEqual("Lampe_1", Flag(2, 0).NameText);
            string after = Text;

            _editor.Undo();
            Assert.AreEqual(before, Text);
            Assert.IsFalse(_editor.CanUndo);
            Assert.AreEqual("← Flur", Flag(2, 0).LinkText);

            _editor.Redo();
            Assert.AreEqual(after, Text);
            Assert.IsFalse(Flag(2, 0).HasWarning);
        }

        [TestMethod]
        public void Umbenennen_nach_Undo_erreicht_die_neu_aufgebauten_Seiten()
        {
            SetSignal(0, 1, "A");
            _editor.Undo();

            SetSignal(0, 1, "B");

            CollectionAssert.AreEqual(new[] { "Rück", "B", "B", null, "B" }, SignalNames);
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("   ")]
        [DataRow("LICHT")]
        public void Leerer_oder_vergebener_Name_wird_abgelehnt(string name)
        {
            Assert.IsNotNull(SetSignal(1, 1, name));
            Assert.IsFalse(_editor.CanUndo);
        }

        [TestMethod]
        public void Schreibweise_des_eigenen_Namens_laesst_sich_aendern()
        {
            Assert.IsNull(SetSignal(0, 1, "LICHT"));
            CollectionAssert.AreEqual(new[] { "Rück", "LICHT", "LICHT", null, "LICHT" }, SignalNames);
        }

        [TestMethod]
        public void Ziel_waehlt_aus_den_benannten_Quellen()
        {
            var settings = (SignalTargetSettingsViewModel)Flag(0, 0).CreateSettingsViewModel()!;
            CollectionAssert.AreEqual(new[] { "Licht" }, settings.Signals.Select(s => s.Name).ToList());
            Assert.IsNull(settings.SelectedSignal);
            Assert.IsNotNull(settings.Validate());

            Assert.IsNull(SetSignal(0, 0, "Licht"));

            Assert.IsFalse(Flag(0, 0).HasWarning);
            Assert.HasCount(3, Flag(0, 1).Counterparts);
        }

        [TestMethod]
        public void Rueckkopplung_ueber_zwei_Seiten_wird_auf_beiden_erkannt()
        {
            Assert.AreEqual(0, _editor.CurrentPage.FeedbackNetCount);

            // Schließt den Kreis UND -> Licht -> NOT -> Rück -> UND allein durch den Namen
            Assert.IsNull(SetSignal(1, 1, "Rück"));

            Assert.AreEqual(StatusSeverity.Warning, _editor.StatusSeverity);
            Assert.AreEqual(2, _editor.CurrentPage.FeedbackNetCount);
            _tabs.SelectedIndex = 0;
            Assert.AreEqual(2, _editor.CurrentPage.FeedbackNetCount);

            _editor.Undo();
            Assert.AreEqual(0, _editor.CurrentPage.FeedbackNetCount);
            _tabs.SelectedIndex = 0;
            Assert.AreEqual(0, _editor.CurrentPage.FeedbackNetCount);
        }

        [TestMethod]
        public void Rueckkopplung_ueber_Speicherglied_ist_unkritisch()
        {
            LoadSample(GateType.RSFlipFlop);

            SetSignal(1, 1, "Rück");

            Assert.AreEqual(StatusSeverity.Info, _editor.StatusSeverity);
            Assert.AreEqual(0, _editor.CurrentPage.FeedbackNetCount);
        }

        [TestMethod]
        public void Geloeschte_Quelle_warnt_und_Undo_verbindet_die_Ziele_wieder()
        {
            string before = Text;
            _editor.CurrentEditMode = EditMode.Remove;

            Click(FlagControls(0)[1]);

            Assert.AreEqual(StatusSeverity.Warning, _editor.StatusSeverity);
            StringAssert.Contains(_editor.StatusText, "2: Bad, 3: Bad");
            Assert.IsTrue(Flag(1, 0).HasWarning);
            Assert.AreEqual("Licht", Flag(1, 0).SignalName);

            _editor.Undo();
            Assert.AreEqual(before, Text);
            Assert.IsFalse(Flag(1, 0).HasWarning);
        }

        [TestMethod]
        public void Klick_auf_die_Seitenangabe_springt_zur_Gegenstelle()
        {
            _tabs.SelectedIndex = 2;

            Click(Link(FlagControls(2)[0]));

            Assert.AreEqual(0, _tabs.SelectedIndex);
            StringAssert.Contains(_editor.StatusText, "1: Flur");
        }

        [TestMethod]
        public void Klick_auf_die_Seitenangabe_loescht_im_Loeschmodus_statt_zu_springen()
        {
            _tabs.SelectedIndex = 2;
            _editor.CurrentEditMode = EditMode.Remove;

            Click(Link(FlagControls(2)[0]));

            Assert.AreEqual(2, _tabs.SelectedIndex);
            Assert.IsEmpty(FlagControls(2));
        }

        [TestMethod]
        [DataRow(GateType.SignalSource)]
        [DataRow(GateType.SignalTarget)]
        public void Platzierte_Flagge_hat_keine_ID_und_ist_ein_Schritt(GateType type)
        {
            string before = Text;
            _editor.AddGateType(type);
            _editor.CurrentEditMode = EditMode.AddGate;

            for (int i = 0; i < 2; i++)
                Click(_editor.CurrentPage.Viewport.Surface);

            var placed = _editor.ExportProject().Pages[0].Gates.TakeLast(2).ToList();
            Assert.IsTrue(placed.All(g => g.Type == type && g.Id == null && g.Signal == null));
            Assert.IsTrue(Flag(0, 2).HasWarning);

            _editor.Undo();
            _editor.Undo();
            Assert.AreEqual(before, Text);
        }
    }
}
