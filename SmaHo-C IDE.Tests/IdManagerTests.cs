using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;

namespace SmaHo_C_IDE.Tests
{
    [TestClass]
    public class IdManagerTests
    {
        /// <summary>Die Größen stehen bewusst als Zahlen hier (Konstanten der Firmware).</summary>
        [TestMethod]
        [DataRow(GateType.DIn, 256)]
        [DataRow(GateType.DOut, 256)]
        [DataRow(GateType.VIn, 64)]
        [DataRow(GateType.VOut, 64)]
        [DataRow(GateType.Xor, 250)]
        [DataRow(GateType.DelayPulse, 30)]
        [DataRow(GateType.Mds, 20)]
        public void Pool_hat_die_Groesse_des_Controllers(GateType type, int count)
        {
            var ids = new IdManager();
            Assert.AreEqual(-1, ids.GetId(count, type));

            CollectionAssert.AreEqual(Enumerable.Range(0, count).ToArray(), Enumerable.Range(0, count).Select(_ => ids.GetId(-1, type)).ToArray());
            Assert.AreEqual(-1, ids.GetId(-1, type));

            Assert.IsTrue(ids.FreeId(3, type));
            Assert.IsFalse(ids.FreeId(3, type));
            Assert.AreEqual(3, ids.GetId(-1, type));
        }

        [TestMethod]
        public void Gatter_eines_Pools_teilen_sich_die_IDs()
        {
            var ids = new IdManager();
            Assert.AreEqual(0, ids.GetId(-1, GateType.And));
            Assert.AreEqual(1, ids.GetId(-1, GateType.TFlipFlop));
            Assert.AreEqual(0, ids.GetId(-1, GateType.DelayOn));
        }
    }
}
