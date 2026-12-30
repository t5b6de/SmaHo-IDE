using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Layout;
using SmaHo_C_IDE.Models;
using System.Windows;
using System.Windows.Controls;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Vergleicht die Anschlüsse der Gatter-Controls mit der Pin-Tabelle in SmaHo-C.Core.</summary>
    [STATestClass]
    public class GatePinLayoutTests
    {
        public static IEnumerable<object[]> GateTypes() =>
            Enum.GetValues<GateType>().Where(t => t != GateType.None).Select(t => new object[] { t });

        /// <summary>Ohne Signal-Flaggen, die in einem EEPROM-Abbild nicht vorkommen.</summary>
        public static IEnumerable<object[]> ControllerTypes() => GateTypes().Where(t => GatePool.Find((GateType)t[0]) != null);

        [TestMethod]
        [DynamicData(nameof(GateTypes))]
        public void Control_hat_die_Anschluesse_der_Pin_Tabelle(GateType type)
        {
            var layout = GatePinLayout.Get(type);
            var control = new GateFactory(new IdManager()).CreatePreview(type);
            var gate = control.ViewModel;
            var pins = gate.Anchors.Select((position, i) => (Position: position, gate.GetSpecificAnchorFromIndex(i).isInput)).ToList();
            var inputs = pins.Where(p => p.isInput).Select(p => p.Position).ToList();
            var outputs = pins.Where(p => !p.isInput).Select(p => p.Position).ToList();

            Assert.HasCount(layout.InputCount, inputs);
            Assert.HasCount(layout.OutputCount, outputs);

            // Eingänge links, Ausgänge rechts, jeweils von oben nach unten. Ein nicht gesetzter Anschluss läge bei (0, 0).
            Assert.IsTrue(inputs.All(p => p.X == 0 && p.Y > 0), "Eingang nicht am linken Rand.");
            Assert.IsTrue(outputs.All(p => p.X > 0 && p.Y > 0), "Ausgang nicht am rechten Rand.");
            CollectionAssert.AreEqual(inputs.OrderBy(p => p.Y).Distinct().ToList(), inputs);
            CollectionAssert.AreEqual(outputs.OrderBy(p => p.Y).Distinct().ToList(), outputs);
        }

        /// <summary>Die automatische Anordnung in SmaHo-C.Core kennt die Controls nicht und rechnet mit eigenen Maßen.</summary>
        [TestMethod]
        [DynamicData(nameof(ControllerTypes))]
        public void Control_hat_die_Masse_der_automatischen_Anordnung(GateType type)
        {
            var control = new GateFactory(new IdManager()).CreatePreview(type);

            Assert.AreEqual((GateGeometry.Width, GateGeometry.Height), (control.Width, control.Height));
            int inputs = GatePinLayout.Get(type).InputCount;
            for (int pin = 0; pin < control.ViewModel.Anchors.Count(); pin++)
                Assert.AreEqual(new Point(pin < inputs ? 0 : GateGeometry.Width, GateGeometry.GetPinOffset(type, pin)), control.ViewModel.Anchors[pin]);
        }

        /// <summary>Beschriftete Anschlüsse: Der Text neben dem Pin gehört zum Namen an dieser Stelle der Tabelle.</summary>
        [TestMethod]
        [DataRow(GateType.RSFlipFlop)]
        [DataRow(GateType.Mds)]
        [DataRow(GateType.DelayOn)]
        [DataRow(GateType.DelayOff)]
        [DataRow(GateType.DelayOnOff)]
        [DataRow(GateType.DelayStoreOn)]
        [DataRow(GateType.DelayPulse)]
        [DataRow(GateType.DelayTriggerPulse)]
        [DataRow(GateType.DelayStairLight)]
        public void Beschriftung_am_Control_folgt_der_Reihenfolge_der_Pin_Tabelle(GateType type)
        {
            var layout = GatePinLayout.Get(type);
            var control = new GateFactory(new IdManager()).CreatePreview(type);
            string[] names = [.. layout.Inputs, .. layout.Outputs];
            var labels = ((Panel)control.Content).Children.OfType<TextBlock>()
                .Where(t => t.FontSize == 9 && t.Visibility == Visibility.Visible)
                .ToList();

            for (int i = 0; i < names.Length; i++)
            {
                double y = control.ViewModel.Anchors[i].Y;
                bool isInput = i < layout.InputCount;
                var label = labels.Single(t => Canvas.GetTop(t) < y && Canvas.GetTop(t) + 14 > y
                    && isInput == (Canvas.GetLeft(t) == 13));

                StringAssert.EndsWith(names[i], label.Text);
            }
        }
    }
}
