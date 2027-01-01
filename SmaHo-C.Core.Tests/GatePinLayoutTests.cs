using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Models;

namespace SmaHo_C_IDE.Core.Tests
{
    [TestClass]
    public class GatePinLayoutTests
    {
        /// <summary>Erwartete Werte aus der Firmware-Doku (eeprom-speicherlayout.md, "Pinbelegung je Gattertyp").</summary>
        [TestMethod]
        [DataRow(GateType.DIn, "", "Out")]
        [DataRow(GateType.DOut, "In", "")]
        [DataRow(GateType.VIn, "", "Out")]
        [DataRow(GateType.VOut, "In", "")]
        [DataRow(GateType.Led, "Enable,Modus", "")]
        [DataRow(GateType.And, "E1,E2,E3,E4", "Q")]
        [DataRow(GateType.Nand, "E1,E2,E3,E4", "Q")]
        [DataRow(GateType.Or, "E1,E2,E3,E4", "Q")]
        [DataRow(GateType.Nor, "E1,E2,E3,E4", "Q")]
        [DataRow(GateType.Xor, "E1,E2", "Q")]
        [DataRow(GateType.Not, "E", "Q")]
        [DataRow(GateType.RSFlipFlop, "S,R", "Q")]
        [DataRow(GateType.TFlipFlop, "T", "Q")]
        [DataRow(GateType.Mds, "In,Modus +,Modus −", "Out,Off,On")]
        [DataRow(GateType.DelayOn, "Trg", "Q")]
        [DataRow(GateType.DelayOff, "Trg,R", "Q")]
        [DataRow(GateType.DelayOnOff, "Trg", "Q")]
        [DataRow(GateType.DelayStoreOn, "Trg,R", "Q")]
        [DataRow(GateType.DelayPulse, "Trg", "Q")]
        [DataRow(GateType.DelayTriggerPulse, "Trg,R", "Q")]
        [DataRow(GateType.DelayStairLight, "Trg", "Q")]
        [DataRow(GateType.SignalSource, "In", "")]
        [DataRow(GateType.SignalTarget, "", "Out")]
        public void Anschluesse_entsprechen_der_Firmware_Doku(GateType type, string inputs, string outputs)
        {
            var layout = GatePinLayout.Get(type);

            Assert.AreEqual(inputs, string.Join(",", layout.Inputs));
            Assert.AreEqual(outputs, string.Join(",", layout.Outputs));
        }

        [TestMethod]
        public void Jeder_Gattertyp_hat_Anschluesse()
        {
            foreach (var type in Enum.GetValues<GateType>().Where(t => t != GateType.None))
                Assert.IsGreaterThan(0, GatePinLayout.Get(type).InputCount + GatePinLayout.Get(type).OutputCount, type.ToString());

            Assert.ThrowsExactly<ArgumentException>(() => GatePinLayout.Get(GateType.None));
        }

        [TestMethod]
        public void Reset_Eingang_passt_zum_Modell_der_Verzoegerungsglieder()
        {
            foreach (var type in Enum.GetValues<GateType>().Where(DelayGateModel.IsDelayType))
                Assert.AreEqual(new DelayGateModel(0, type).HasResetInput, GatePinLayout.Get(type).Inputs.Contains("R"), type.ToString());
        }
    }
}
