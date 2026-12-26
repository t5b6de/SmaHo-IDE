using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Application;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.ViewModels;

namespace SmaHo_C_IDE.Tests
{
    [TestClass]
    public class GateGraphTests
    {
        private static LogicGateBaseViewModel Gate(int id, bool isSequential = false) =>
            new StandardGateViewModel(new StandardGateModel(id, isSequential ? GateType.RSFlipFlop : GateType.Or));

        [TestMethod]
        [DataRow(false, true)]
        [DataRow(true, false)]
        public void Schleife_zaehlt_nur_ohne_Speicherglied(bool isSequential, bool expected)
        {
            LogicGateBaseViewModel a = Gate(0), b = Gate(1, isSequential), outside = Gate(2);
            var graph = new GateGraph();
            graph.Add(a, b);
            graph.Add(b, a);
            graph.Add(b, outside);

            Assert.AreEqual(expected, graph.IsInCycle(a, [b]));
            Assert.AreEqual(expected, graph.IsInCycle(b, [outside, a]));
            Assert.IsFalse(graph.IsInCycle(b, [outside]));
        }

        [TestMethod]
        public void Spaeter_eingetragene_Verbindung_wird_beruecksichtigt()
        {
            LogicGateBaseViewModel a = Gate(0), b = Gate(1);
            var graph = new GateGraph();
            graph.Add(a, b);
            Assert.IsFalse(graph.IsInCycle(a, [b]));

            graph.Add(b, a);
            Assert.IsTrue(graph.IsInCycle(a, [b]));
        }

        /// <summary>Der gemeinsame Durchlauf muss für jede Verbindung dasselbe ergeben wie die Einzelsuche.</summary>
        [TestMethod]
        public void Gemeinsame_Suche_stimmt_mit_der_Einzelsuche_ueberein()
        {
            var random = new Random(1);
            int inCycle = 0, notInCycle = 0;
            for (int run = 0; run < 200; run++)
            {
                var gates = Enumerable.Range(0, 12).Select(i => Gate(i, isSequential: random.Next(4) == 0)).ToList();
                var graph = new GateGraph();
                var wires = Enumerable.Range(0, random.Next(5, 25)).Select(_ => (From: gates[random.Next(12)], To: gates[random.Next(12)])).ToList();
                foreach (var (from, to) in wires)
                    graph.Add(from, to);

                foreach (var (from, to) in wires)
                {
                    bool expected = graph.ClosesCycle(from, [to]);
                    Assert.AreEqual(expected, graph.IsInCycle(from, [to]), $"Lauf {run}: {from.Model.Id} -> {to.Model.Id}");
                    _ = expected ? inCycle++ : notInCycle++;
                }
            }

            Assert.IsGreaterThan(100, inCycle);
            Assert.IsGreaterThan(100, notInCycle);
        }
    }
}
