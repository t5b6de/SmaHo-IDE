using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.ViewModels.Routing;
using System.Diagnostics;
using System.Windows;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Lage der Bögen an Leitungskreuzungen, ohne Oberfläche.</summary>
    [TestClass]
    public class WireCrossingTests
    {
        private static WireRoute Wire(object net, params (double X, double Y)[] points) =>
            new(net, points.Select(p => new Point(p.X, p.Y)).ToList());

        private static WireRoute Horizontal(object net, double y, double from = 0, double to = 200) => Wire(net, (from, y), (to, y));

        private static WireRoute Vertical(object net, double x, double from = 0, double to = 200) => Wire(net, (x, from), (x, to));

        private static void AssertHops(IReadOnlyList<WireHop> actual, params WireHop[] expected) =>
            CollectionAssert.AreEqual(expected, actual.ToList(), string.Join("; ", actual));

        private static void AssertNone(params WireRoute[] wires) =>
            Assert.IsTrue(WireCrossings.FindHops(wires).All(h => h.Count == 0));

        [TestMethod]
        public void Nur_die_spaetere_Leitung_bekommt_den_Bogen()
        {
            var hops = WireCrossings.FindHops([Vertical(1, 50), Horizontal(2, 100)]);
            AssertHops(hops[0]);
            AssertHops(hops[1], new WireHop(0, 50, 50, 4));

            hops = WireCrossings.FindHops([Horizontal(2, 100), Vertical(1, 50)]);
            AssertHops(hops[0]);
            AssertHops(hops[1], new WireHop(0, 100, 100, 4));
        }

        [TestMethod]
        public void Dieselbe_Leitung_kann_unter_und_ueber_anderen_verlaufen()
        {
            var hops = WireCrossings.FindHops([Vertical(1, 50), Horizontal(2, 100), Vertical(3, 150)]);
            AssertHops(hops[1], new WireHop(0, 50, 50, 4));
            AssertHops(hops[2], new WireHop(0, 100, 100, 4));
        }

        [TestMethod]
        public void Kein_Bogen_im_selben_Netz()
        {
            AssertNone(Vertical(1, 50), Horizontal(1, 100));
        }

        [TestMethod]
        public void Kein_Bogen_an_Ecken_Enden_und_Verbindungspunkten()
        {
            // Ecke der einen Leitung auf der anderen, in beiden Reihenfolgen
            AssertNone(Horizontal(1, 100), Wire(2, (50, 0), (50, 100), (80, 100), (80, 200)));
            AssertNone(Wire(2, (50, 0), (50, 100), (20, 100)), Vertical(1, 50));

            // Ende auf der Leitung
            AssertNone(Horizontal(1, 100), Vertical(2, 50, 0, 100));
            AssertNone(Vertical(2, 50, 0, 100), Horizontal(1, 100));

            // Verbindungspunkt des anderen Netzes genau auf der Leitung
            AssertNone(Vertical(1, 50, 0, 100), Vertical(1, 50, 100, 200), Horizontal(1, 100, 50, 90), Horizontal(2, 100, 0, 50.0));
        }

        [TestMethod]
        public void Kreuzungen_im_Standardraster_behalten_eigene_Boegen()
        {
            var hops = WireCrossings.FindHops([Vertical(1, 50), Vertical(2, 60), Vertical(3, 70), Horizontal(4, 100)]);
            AssertHops(hops[3], new WireHop(0, 50, 50, 4), new WireHop(0, 60, 60, 4), new WireHop(0, 70, 70, 4));
        }

        [TestMethod]
        public void Dichte_Kreuzungen_teilen_sich_einen_Bogen()
        {
            var hops = WireCrossings.FindHops([Vertical(1, 50), Vertical(2, 59.9), Vertical(3, 65), Vertical(4, 100), Horizontal(5, 100)]);
            AssertHops(hops[4], new WireHop(0, 50, 65, 4), new WireHop(0, 100, 100, 4));
        }

        [TestMethod]
        [DataRow(6.0, 4.0)]
        [DataRow(5.9, 3.0)]
        [DataRow(5.0, 3.0)]
        [DataRow(4.9, 0.0)]
        [DataRow(1.0, 0.0)]
        public void Neben_einer_Ecke_wird_der_Bogen_kleiner_und_entfaellt_zuletzt(double distance, double expectedRadius)
        {
            foreach (var wire in new[]
            {
                Wire(2, (0, 100), (50 + distance, 100), (50 + distance, 0)),
                Wire(2, (200, 100), (50 - distance, 100), (50 - distance, 0))
            })
            {
                var hops = WireCrossings.FindHops([Vertical(1, 50), wire]);
                AssertHops(hops[1], expectedRadius == 0 ? [] : [new WireHop(0, 50, 50, expectedRadius)]);
            }
        }

        [TestMethod]
        public void Gemeinsamer_Bogen_verliert_nur_Kreuzungen_ohne_Platz()
        {
            // Die letzte Kreuzung liegt 2 vor der Ecke
            var hops = WireCrossings.FindHops([Vertical(1, 50), Vertical(2, 55), Vertical(3, 62), Wire(4, (0, 100), (64, 100), (64, 0))]);
            AssertHops(hops[3], new WireHop(0, 50, 55, 4));
        }

        [TestMethod]
        [DataRow(6.0, 4.0)]
        [DataRow(5.0, 3.0)]
        [DataRow(4.0, 0.0)]
        public void Bogen_beruehrt_keine_parallele_Leitung(double distance, double expectedRadius)
        {
            var hops = WireCrossings.FindHops([Vertical(1, 50), Horizontal(2, 100 - distance), Horizontal(3, 100)]);
            AssertHops(hops[2], expectedRadius == 0 ? [] : [new WireHop(0, 50, 50, expectedRadius)]);
        }

        [TestMethod]
        public void Zwischenpunkte_auf_gerader_Strecke_stoeren_nicht()
        {
            var points = WireCrossings.MergeStraightLegs([new(0, 100), new(50, 100), new(50, 100), new(200, 100), new(200, 0)]);
            CollectionAssert.AreEqual(new Point[] { new(0, 100), new(200, 100), new(200, 0) }, points.ToList());

            // Ein Stück zurück bleibt sichtbar
            Assert.HasCount(3, WireCrossings.MergeStraightLegs([new(0, 0), new(50, 0), new(20, 0)]));
        }

        /// <summary>Zufällige, sehr enge Leitungen: Kein Bogen darf einen anderen, eine Ecke oder eine nicht überbrückte Leitung berühren.</summary>
        [TestMethod]
        public void Boegen_beruehren_sich_nie()
        {
            var random = new Random(1);
            int count = 0;
            for (int run = 0; run < 200; run++)
            {
                var wires = Enumerable.Range(0, 12).Select(net =>
                {
                    double x1 = random.Next(40), y1 = random.Next(40), x2 = random.Next(40), y2 = random.Next(40), middle = random.Next(40);
                    return new WireRoute(net, WireCrossings.MergeStraightLegs([new(x1, y1), new(middle, y1), new(middle, y2), new(x2, y2)]));
                }).ToList();
                var hops = WireCrossings.FindHops(wires);

                var areas = new List<Rect>();
                for (int i = 0; i < wires.Count; i++)
                {
                    foreach (var hop in hops[i])
                    {
                        Point a = wires[i].Points[hop.LegIndex], b = wires[i].Points[hop.LegIndex + 1];
                        bool isHorizontal = a.Y == b.Y;
                        double length = hop.Last - hop.First + 2 * hop.Radius;
                        var area = isHorizontal
                            ? new Rect(hop.First - hop.Radius, a.Y - hop.Radius, length, hop.Radius)
                            : new Rect(a.X, hop.First - hop.Radius, hop.Radius, length);
                        areas.Add(area);

                        Assert.IsTrue(new Rect(a, b).Contains(isHorizontal ? area.BottomLeft : area.TopLeft));
                        Assert.IsTrue(new Rect(a, b).Contains(isHorizontal ? area.BottomRight : area.BottomLeft));

                        // Parallele Leitungen jeder Reihenfolge und spätere querende bleiben außerhalb
                        for (int j = 0; j < wires.Count; j++)
                        {
                            foreach (var (c, d) in wires[j].Points.Zip(wires[j].Points.Skip(1)))
                            {
                                if ((j == i && c == a) || (c.Y == d.Y != isHorizontal && j < i))
                                    continue;
                                Assert.IsFalse(area.IntersectsWith(new Rect(c, d)), $"Lauf {run}: {hop} von {i} berührt {j}");
                            }
                        }
                    }
                }

                for (int i = 0; i < areas.Count; i++)
                {
                    for (int j = 0; j < i; j++)
                        Assert.IsFalse(areas[i].IntersectsWith(areas[j]), $"Lauf {run}: {areas[i]} und {areas[j]}");
                }

                count += areas.Count;
            }

            Assert.IsGreaterThan(100, count);
        }

        [TestMethod]
        public void Viele_Leitungen_sind_schnell_berechnet()
        {
            var random = new Random(1);
            var wires = Enumerable.Range(0, 2000).Select(net =>
            {
                double x = random.Next(600) * 10, y = random.Next(600) * 10;
                double middle = x + random.Next(1, 20) * 10;
                double endY = y + random.Next(-40, 40) * 10;
                return Wire(net, (x, y), (middle, y), (middle, endY), (middle + 200, endY));
            }).ToList();
            WireCrossings.FindHops(wires);

            var watch = Stopwatch.StartNew();
            for (int i = 0; i < 10; i++)
                WireCrossings.FindHops(wires);

            Console.WriteLine($"{watch.ElapsedMilliseconds / 10.0} ms, {WireCrossings.FindHops(wires).Sum(h => h.Count)} Bögen");
            Assert.IsLessThan(100, watch.ElapsedMilliseconds / 10); // großzügig, damit langsame Rechner nicht stören
        }
    }
}
