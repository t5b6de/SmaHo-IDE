using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Layout;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.Core.Tests
{
    /// <summary>Prüft eine angeordnete Zeichnung darauf, dass sich jede Leitung eindeutig verfolgen lässt.</summary>
    internal static class DrawingAssert
    {
        /// <summary>Die Zeichenfläche der IDE reicht so weit in jede Richtung.</summary>
        private const double WorldLimit = 100000;

        /// <summary>Waagerechtes oder senkrechtes Stück; <paramref name="Line"/> ist die feste, From und To die laufende Koordinate.</summary>
        private sealed record Piece(int Net, int Segment, int Index, bool IsHorizontal, double Line, double From, double To);

        public static void IsClean(PageDocument page)
        {
            Assert.HasCount(page.Gates.Count, page.Gates.Select(g => g.Key).Distinct());
            Assert.IsTrue(page.Gates.All(g => g.X % 20 == 0 && g.Y % 20 == 0), "Gatter neben dem Raster");
            Assert.IsTrue(page.Gates.All(g => g.X >= 0 && g.Y >= 0 && g.X < WorldLimit && g.Y < WorldLimit), "Gatter außerhalb der Zeichenfläche");

            CheckGates(page);
            CheckEnds(page);
            var pieces = GetPieces(page);
            CheckWiresAndGates(page, pieces);
            CheckCollinear(pieces);
            CheckContacts(page, pieces);
        }

        /// <summary>Kreuzungen verschiedener Netze.</summary>
        public static int CountCrossings(PageDocument page)
        {
            var pieces = GetPieces(page);
            return GetContacts(pieces).Count(c => c.Horizontal.Net != c.Vertical.Net);
        }

        /// <summary>Gatter einschließlich der Beschriftung darunter.</summary>
        private static void CheckGates(PageDocument page)
        {
            var gates = page.Gates.OrderBy(g => g.X).ToList();
            for (int a = 0; a < gates.Count; a++)
            {
                for (int b = a + 1; b < gates.Count && gates[b].X <= gates[a].X + GateGeometry.Width; b++)
                {
                    Assert.IsGreaterThan((double)GateGeometry.Height, Math.Abs(gates[a].Y - gates[b].Y),
                        $"{Name(gates[a])} und {Name(gates[b])} überlappen sich");
                }
            }
        }

        /// <summary>Jedes Leitungsstück beginnt und endet am Anschluss oder Verzweigungspunkt; Verzweigungspunkte sind sichtbar.</summary>
        private static void CheckEnds(PageDocument page)
        {
            var gates = page.Gates.ToDictionary(g => g.Key);
            foreach (var net in page.Nets)
            {
                var junctions = net.Junctions.ToDictionary(j => j.Key);
                var degrees = junctions.Keys.ToDictionary(k => k, _ => 0);
                foreach (var segment in net.Segments)
                {
                    Assert.IsGreaterThan(1, segment.Points.Count);
                    CheckEnd(segment.From, segment.Points[0]);
                    CheckEnd(segment.To, segment.Points[^1]);
                }

                // Mit weniger als drei Leitungen zeichnet der Editor keinen Punkt
                Assert.IsTrue(degrees.Values.All(d => d >= 3), "Verzweigungspunkt ohne Verzweigung");
                Assert.HasCount(junctions.Count, junctions.Values.Select(j => (j.X, j.Y)).Distinct());

                void CheckEnd(EndpointDocument end, PointDocument point)
                {
                    PointDocument expected;
                    if (end.Junction is { } key)
                    {
                        degrees[key]++;
                        expected = new PointDocument(junctions[key].X, junctions[key].Y);
                    }
                    else
                    {
                        var gate = gates[end.Gate!.Value];
                        bool isInput = end.Pin < GatePinLayout.Get(gate.Type).InputCount;
                        expected = new PointDocument(gate.X + (isInput ? 0 : GateGeometry.Width), gate.Y + GateGeometry.GetPinOffset(gate.Type, end.Pin!.Value));
                    }

                    Assert.AreEqual(expected, point);
                }
            }
        }

        private static List<Piece> GetPieces(PageDocument page)
        {
            var result = new List<Piece>();
            for (int net = 0; net < page.Nets.Count; net++)
            {
                for (int segment = 0; segment < page.Nets[net].Segments.Count; segment++)
                {
                    var points = page.Nets[net].Segments[segment].Points;
                    for (int i = 1; i < points.Count; i++)
                    {
                        var (a, b) = (points[i - 1], points[i]);
                        Assert.IsTrue((a.X == b.X) != (a.Y == b.Y), $"Leitung nicht rechtwinklig oder ohne Länge: {a} - {b}");
                        var piece = a.Y == b.Y
                            ? new Piece(net, segment, i, true, a.Y, Math.Min(a.X, b.X), Math.Max(a.X, b.X))
                            : new Piece(net, segment, i, false, a.X, Math.Min(a.Y, b.Y), Math.Max(a.Y, b.Y));
                        Assert.IsTrue(i == 1 || result[^1].IsHorizontal != piece.IsHorizontal, "Überflüssiger Zwischenpunkt");
                        result.Add(piece);
                    }
                }
            }

            return result;
        }

        /// <summary>Leitungen berühren Gatter und Beschriftungen nur waagerecht an einem Anschluss.</summary>
        private static void CheckWiresAndGates(PageDocument page, List<Piece> pieces)
        {
            var gates = page.Gates.OrderBy(g => g.X).ToList();
            foreach (var piece in pieces)
            {
                var (left, right) = piece.IsHorizontal ? (piece.From, piece.To) : (piece.Line, piece.Line);
                var (top, bottom) = piece.IsHorizontal ? (piece.Line, piece.Line) : (piece.From, piece.To);
                foreach (var gate in gates.SkipWhile(g => g.X + GateGeometry.Width < left).TakeWhile(g => g.X <= right))
                {
                    if (bottom < gate.Y || top > gate.Y + GateGeometry.Height || gate.X + GateGeometry.Width < left)
                        continue;

                    bool isAtPin = piece.IsHorizontal && Enumerable.Range(0, GatePinLayout.Get(gate.Type).InputCount + GatePinLayout.Get(gate.Type).OutputCount).Any(pin =>
                        gate.Y + GateGeometry.GetPinOffset(gate.Type, pin) == piece.Line
                        && (pin < GatePinLayout.Get(gate.Type).InputCount ? right == gate.X : left == gate.X + GateGeometry.Width));
                    Assert.IsTrue(isAtPin, $"Leitung durch {Name(gate)}: {piece}");
                }
            }
        }

        /// <summary>Stücke auf derselben Linie: Verschiedene Netze berühren sich nie, dasselbe Netz nur mit den Enden.</summary>
        private static void CheckCollinear(List<Piece> pieces)
        {
            foreach (var line in pieces.GroupBy(p => (p.IsHorizontal, p.Line)))
            {
                Piece? last = null;
                foreach (var piece in line.OrderBy(p => p.From).ThenBy(p => p.To))
                {
                    if (last != null)
                        Assert.IsTrue(last.Net == piece.Net ? piece.From >= last.To : piece.From > last.To, $"Leitungen übereinander: {last} und {piece}");
                    if (last == null || piece.To > last.To)
                        last = piece;
                }
            }
        }

        /// <summary>
        /// Verschiedene Netze kreuzen sich nur mitten im Verlauf, sonst sähe es nach einer Verbindung aus. Dasselbe Netz
        /// trifft sich nur an Ecken und Verzweigungspunkten.
        /// </summary>
        private static void CheckContacts(PageDocument page, List<Piece> pieces)
        {
            var junctions = page.Nets.Select(n => n.Junctions.Select(j => (j.X, j.Y)).ToHashSet()).ToList();
            foreach (var (horizontal, vertical) in GetContacts(pieces))
            {
                bool isAllowed = horizontal.Net != vertical.Net
                    ? vertical.Line > horizontal.From && vertical.Line < horizontal.To && horizontal.Line > vertical.From && horizontal.Line < vertical.To
                    : (horizontal.Segment == vertical.Segment && Math.Abs(horizontal.Index - vertical.Index) == 1)
                        || junctions[horizontal.Net].Contains((vertical.Line, horizontal.Line));
                Assert.IsTrue(isAllowed, $"Missverständliche Berührung: {horizontal} und {vertical}");
            }
        }

        private static IEnumerable<(Piece Horizontal, Piece Vertical)> GetContacts(List<Piece> pieces)
        {
            var rows = pieces.Where(p => p.IsHorizontal).GroupBy(p => p.Line).OrderBy(g => g.Key).Select(g => (Y: g.Key, Pieces: g.ToList())).ToList();
            var heights = rows.Select(r => r.Y).ToList();
            foreach (var vertical in pieces.Where(p => !p.IsHorizontal))
            {
                int first = heights.BinarySearch(vertical.From);
                for (int i = first < 0 ? ~first : first; i < rows.Count && rows[i].Y <= vertical.To; i++)
                {
                    foreach (var horizontal in rows[i].Pieces.Where(h => h.From <= vertical.Line && h.To >= vertical.Line))
                        yield return (horizontal, vertical);
                }
            }
        }

        private static string Name(GateDocument gate) => $"{gate.Type}{gate.Id}";
    }
}
