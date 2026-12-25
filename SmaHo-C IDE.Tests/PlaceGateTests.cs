using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.Views.Controls;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Klicks auf Gatter und freie Stellen in den Bearbeitungsmodi, vor allem beim Platzieren.</summary>
    [STATestClass]
    public class PlaceGateTests
    {
        private readonly TabControl _tabs = new();
        private readonly SchematicEditor _editor;
        private int _dialogCount;

        /// <summary>Eine Verzögerung (mit Einstellungen) und ein UND (ohne), Platzieren-Modus aktiv.</summary>
        public PlaceGateTests()
        {
            _editor = new SchematicEditor(_tabs);
            _editor.LoadProject(new ProjectDocument
            {
                Pages =
                [
                    new PageDocument
                    {
                        Title = "Seite",
                        Gates =
                        [
                            new GateDocument { Key = 0, Type = GateType.DelayOn, Id = 0, X = 1000, Y = 1000, Time1 = 10 },
                            new GateDocument { Key = 1, Type = GateType.And, Id = 0, X = 1200, Y = 1000 }
                        ]
                    }
                ]
            });
            _editor.CurrentPage.ShowSettingsDialog = (_, _) =>
            {
                _dialogCount++;
                return false;
            };
            _editor.AddGateType(GateType.DelayOff);
            _editor.CurrentEditMode = EditMode.AddGate;
        }

        private SchematicViewport Viewport => _editor.CurrentPage.Viewport;
        private List<LogicGateBaseControl> Controls => Viewport.Canvas.Children.OfType<LogicGateBaseControl>().ToList();
        private LogicGateBaseControl? Preview => Controls.SingleOrDefault(c => !c.IsHitTestVisible);
        private LogicGateBaseControl Delay => Controls[0];
        private LogicGateBaseControl And => Controls[1];

        /// <summary>Drückt die linke Maustaste; <paramref name="clickCount"/> = 2 ist der zweite Klick eines Doppelklicks.</summary>
        private static void Press(UIElement element, int clickCount = 1)
        {
            var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent };

            // Der Setter ist nicht öffentlich, WPF zählt die Klicks sonst nur bei echten Eingaben
            typeof(MouseButtonEventArgs).GetProperty(nameof(args.ClickCount))!.SetValue(args, clickCount);
            element.RaiseEvent(args);
        }

        private static void Move(UIElement element) =>
            element.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseMoveEvent });

        [TestMethod]
        public void Klick_auf_Gatter_platziert_keines()
        {
            Press(Delay);
            Press(And);
            Press(And, 2);

            Assert.AreEqual(2, _editor.CurrentPage.GateCount);
            Assert.AreEqual(0, _dialogCount);
            Assert.IsFalse(_editor.CanUndo);
        }

        [TestMethod]
        public void Doppelklick_auf_Gatter_oeffnet_den_Dialog()
        {
            Press(Delay);
            Assert.AreEqual(0, _dialogCount);
            Press(Delay, 2);

            Assert.AreEqual(1, _dialogCount);
            Assert.AreEqual(2, _editor.CurrentPage.GateCount);
            Assert.AreEqual(EditMode.AddGate, _editor.CurrentEditMode);
        }

        [TestMethod]
        public void Doppelklick_auf_freie_Stelle_platziert_genau_ein_Gatter_ohne_Dialog()
        {
            Press(Viewport.Surface);
            Assert.AreEqual(3, _editor.CurrentPage.GateCount);

            // Weitere Klicks der Folge treffen das neue Gatter
            var placed = Controls[2];
            Press(placed, 2);
            Press(placed, 3);
            Assert.AreEqual(3, _editor.CurrentPage.GateCount);
            Assert.AreEqual(0, _dialogCount);

            // Ein neuer Doppelklick öffnet den Dialog
            Press(placed);
            Press(placed, 2);
            Assert.AreEqual(1, _dialogCount);
        }

        [TestMethod]
        public void Zweiter_Klick_neben_dem_neuen_Gatter_platziert_keines()
        {
            Press(Viewport.Surface);
            Press(Viewport.Surface, 2);
            Assert.AreEqual(3, _editor.CurrentPage.GateCount);

            Press(Viewport.Surface);
            Assert.AreEqual(4, _editor.CurrentPage.GateCount);
        }

        [TestMethod]
        public void Doppelklick_ueber_zwei_Ziele_oeffnet_keinen_Dialog()
        {
            // Früher angeklicktes Gatter, danach beginnt der Doppelklick auf freier Fläche
            Press(Delay);
            Press(Viewport.Surface);
            Press(Delay, 2);
            Assert.AreEqual(0, _dialogCount);
        }

        [TestMethod]
        public void Vorschau_verschwindet_ueber_vorhandenen_Gattern()
        {
            Move(Viewport.Surface);
            Assert.IsNotNull(Preview);

            Move(Delay);
            Assert.IsNull(Preview);

            Move(Viewport.Surface);
            Assert.IsNotNull(Preview);
        }

        [TestMethod]
        public void Vorschau_faengt_keine_Klicks_ab()
        {
            using var window = new HwndSource(new HwndSourceParameters("Test", 800, 600) { WindowStyle = 0 }) { RootVisual = _tabs };
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

            Move(Viewport.Surface);
            var preview = Preview!;
            preview.SetPosition(Delay.ViewModel.CurrentPosition.X, Delay.ViewModel.CurrentPosition.Y);
            Viewport.UpdateLayout();

            var center = Delay.TranslatePoint(new Point(Delay.Width / 2, Delay.Height / 2), Viewport.Surface);
            var hit = Viewport.Surface.InputHitTest(center) as DependencyObject;
            Assert.IsNotNull(hit);
            Assert.IsTrue(Delay.IsAncestorOf(hit));
        }

        [TestMethod]
        public void Verdrahten_oeffnet_den_Dialog_per_Doppelklick()
        {
            _editor.CurrentEditMode = EditMode.Connect;
            Press(Delay);
            Assert.AreEqual(0, _dialogCount);
            Press(Delay, 2);
            Assert.AreEqual(1, _dialogCount);
            Assert.AreEqual(EditMode.Connect, _editor.CurrentEditMode);

            Press(And);
            Press(And, 2);
            Assert.AreEqual(1, _dialogCount);
        }

        [TestMethod]
        public void Verdrahten_Doppelklick_auf_Pin_oeffnet_keinen_Dialog()
        {
            _editor.CurrentEditMode = EditMode.Connect;

            // Eingangspin unter den Mauszeiger legen
            var mouse = Mouse.GetPosition(Viewport.Canvas);
            Delay.SetPosition(mouse.X, mouse.Y - 20);

            Press(Delay);
            Assert.AreEqual(1, Viewport.Canvas.Children.OfType<Polyline>().Count(), "Leitung begonnen");
            Viewport.Surface.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseUpEvent });
            Press(Delay, 2);

            Assert.AreEqual(0, _dialogCount);
            Assert.AreEqual(0, Viewport.Canvas.Children.OfType<Polyline>().Count(), "Leitung verworfen");
        }

        [TestMethod]
        public void Loeschen_oeffnet_keinen_Dialog()
        {
            _editor.CurrentEditMode = EditMode.Remove;
            Press(Delay);
            Assert.AreEqual(1, _editor.CurrentPage.GateCount);
            Assert.AreEqual(0, _dialogCount);
        }

        [TestMethod]
        public void Auswahlmodus_oeffnet_den_Dialog_weiterhin_per_Doppelklick()
        {
            _editor.CurrentEditMode = EditMode.Select;
            Press(Delay);
            Press(Delay, 2);
            Assert.AreEqual(1, _dialogCount);
            Assert.AreEqual(2, _editor.CurrentPage.GateCount);
        }
    }
}
