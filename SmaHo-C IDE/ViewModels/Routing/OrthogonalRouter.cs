using SmaHo_C_IDE.Helper;
using System.Windows;

namespace SmaHo_C_IDE.ViewModels.Routing
{
    /// <summary>
    /// Ausrichtung der ersten bzw. letzten Teillinie eines orthogonalen Leitungssegments an einem Knoten.
    /// </summary>
    public enum LegOrientation
    {
        Horizontal,
        Vertical
    }

    /// <summary>
    /// Hinweis für das Routing an einem Segment-Ende (z. B. Pins verlassen das Gatter horizontal zur Außenseite).
    /// </summary>
    public readonly record struct RouteEndHint(bool IsPin, double PreferredDirectionX)
    {
        public static RouteEndHint Free => new(false, 0);
        public static RouteEndHint ForPin(bool isOutput) => new(true, isOutput ? 1.0 : -1.0);
    }

    /// <summary>
    /// Anschluss, der nicht zur verlegten Leitung gehört. Läuft ein senkrechtes Stück dicht daran vorbei, wirkt er verbunden.
    /// </summary>
    /// <param name="OutwardX">Richtung vom Gatter weg: -1 bei Eingängen (links), +1 bei Ausgängen (rechts).</param>
    public readonly record struct ForeignPin(Point Position, double OutwardX);

    /// <summary>
    /// Einfacher orthogonaler Router: wählt zwischen den Varianten H-V-H, V-H-V, H-V (L) und V-H (L)
    /// diejenige, die keine bestehenden Leitungen überdeckt (kollineare Überlappung) und Pins horizontal verlässt.
    /// Dadurch treffen Abzweige rechtwinklig (T-förmig) auf bestehende Leitungen und Verbindungspunkte bleiben sichtbar.
    /// </summary>
    public static class OrthogonalRouter
    {
        /// <summary>Halbe Grundauflösung: Punkte mit kleinerem Abstand gelten als identisch.</summary>
        public const double Epsilon = DrawingGrid.Resolution / 2.0;

        /// <summary>Parallele Leitungen unterhalb dieses Abstands sehen wie eine einzige aus.</summary>
        private const double ParallelOverlapDistance = 0.5;

        /// <summary>Abstand, den senkrechte Teillinien von fremden Pins halten sollen (halber Pinabstand).</summary>
        public const double PinClearance = 10.0;

        // Zusammen kleiner als PinVerticalPenalty: Der eigene Pin wird dafür nicht senkrecht verlassen
        private const double PinProximityBasePenalty = 50.0;
        private const double PinProximityPenalty = 100.0;

        private const int MaxShiftSteps = 3;
        private const int MaxShiftedRoutes = 16;

        private const double OverlapBasePenalty = 1000.0;
        private const double OverlapLengthPenalty = 10.0;
        private const double SharedStubPenalty = 100.0;
        private const double PinVerticalPenalty = 200.0;
        private const double PinWrongSidePenalty = 50.0;
        private const double PreferredOrientationPenalty = 30.0;
        private const double BendPenalty = 5.0;
        private const double LengthPenalty = 0.01;

        private static readonly (LegOrientation Start, LegOrientation End)[] Variants =
        [
            (LegOrientation.Horizontal, LegOrientation.Horizontal),
            (LegOrientation.Horizontal, LegOrientation.Vertical),
            (LegOrientation.Vertical, LegOrientation.Horizontal),
            (LegOrientation.Vertical, LegOrientation.Vertical)
        ];

        /// <summary>
        /// Baut eine orthogonale Linienführung mit vorgegebener Ausrichtung an Start und Ende.
        /// Das Mittelstück liegt auf dem Raster, die Enden bleiben exakt auf den angegebenen Punkten.
        /// </summary>
        public static List<Point> Build(Point start, Point end, LegOrientation startOrientation, LegOrientation endOrientation, DrawingGrid grid)
        {
            if (Math.Abs(start.X - end.X) < Epsilon || Math.Abs(start.Y - end.Y) < Epsilon)
                return [start, end];

            return (startOrientation, endOrientation) switch
            {
                (LegOrientation.Horizontal, LegOrientation.Horizontal) =>
                [
                    start,
                    new Point(grid.Midpoint(start.X, end.X), start.Y),
                    new Point(grid.Midpoint(start.X, end.X), end.Y),
                    end
                ],
                (LegOrientation.Vertical, LegOrientation.Vertical) =>
                [
                    start,
                    new Point(start.X, grid.Midpoint(start.Y, end.Y)),
                    new Point(end.X, grid.Midpoint(start.Y, end.Y)),
                    end
                ],
                (LegOrientation.Horizontal, LegOrientation.Vertical) =>
                [
                    start,
                    new Point(end.X, start.Y),
                    end
                ],
                _ =>
                [
                    start,
                    new Point(start.X, end.Y),
                    end
                ]
            };
        }

        /// <summary>
        /// Ermittelt die beste orthogonale Route zwischen zwei Punkten unter Berücksichtigung vorhandener Leitungen.
        /// Läge das senkrechte Mittelstück dicht an einem fremden Pin, rückt es zur nächsten freien Stelle daneben.
        /// </summary>
        /// <param name="foreignPins">Pins, zu denen senkrechte Teillinien möglichst Abstand halten; null = nicht beachten.</param>
        public static List<Point> Route(
            Point start,
            RouteEndHint startHint,
            Point end,
            RouteEndHint endHint,
            IEnumerable<IReadOnlyList<Point>> existingWires,
            DrawingGrid grid,
            IReadOnlyCollection<ForeignPin>? foreignPins = null)
        {
            var wires = existingWires.ToList();
            var pins = foreignPins ?? [];
            List<Point>? best = null;
            double bestScore = double.MaxValue;

            foreach (var (so, eo) in Variants)
                Consider(Build(start, end, so, eo, grid), 0);

            var direct = Build(start, end, LegOrientation.Horizontal, LegOrientation.Horizontal, grid);
            if (direct.Count == 4 && IsNearForeignPin(direct, pins))
            {
                double middle = direct[1].X;
                foreach (double x in GetShiftedMiddles(start, end, middle, pins, grid))
                    Consider([start, new Point(x, start.Y), new Point(x, end.Y), end], Math.Abs(x - middle) * LengthPenalty);
            }

            return best ?? [start, end];

            void Consider(List<Point> candidate, double extraPenalty)
            {
                double score = Score(candidate, startHint, endHint, wires) + GetPinProximityPenalty(candidate, pins) + extraPenalty;
                if (score < bestScore - 1e-6)
                {
                    bestScore = score;
                    best = candidate;
                }
            }
        }

        /// <summary>True, wenn eine senkrechte Teillinie einem fremden Pin näher kommt als <see cref="PinClearance"/>.</summary>
        public static bool IsNearForeignPin(IReadOnlyList<Point> route, IReadOnlyCollection<ForeignPin> foreignPins) =>
            GetPinProximityPenalty(route, foreignPins) > 0;

        /// <summary>
        /// Ausweichstellen für das senkrechte Mittelstück, die nächstgelegenen zuerst: an den Pins dazwischen jeweils auf der
        /// dem Gatter abgewandten Seite, dazu weitere Schritte nach außen, falls dort schon Leitungen verlaufen.
        /// </summary>
        private static IEnumerable<double> GetShiftedMiddles(Point start, Point end, double middle, IReadOnlyCollection<ForeignPin> pins, DrawingGrid grid)
        {
            double min = Math.Min(start.X, end.X) + PinClearance - Epsilon;
            double max = Math.Max(start.X, end.X) - PinClearance + Epsilon;
            double top = Math.Min(start.Y, end.Y) - PinClearance;
            double bottom = Math.Max(start.Y, end.Y) + PinClearance;
            double step = Math.Max(grid.Step, PinClearance);

            var result = new HashSet<double>();
            foreach (var (pin, outward) in pins)
            {
                if (pin.Y <= top || pin.Y >= bottom)
                    continue;

                double edge = pin.X + outward * PinClearance;
                double first = outward < 0 ? grid.SnapDown(edge) : grid.SnapUp(edge);
                if (first < min || first > max)
                    first = DrawingGrid.SnapToResolution(edge);

                for (int i = 0; i <= MaxShiftSteps; i++)
                {
                    double x = DrawingGrid.SnapToResolution(first + outward * i * step);
                    if (x >= min && x <= max)
                        result.Add(x);
                }
            }

            return result.OrderBy(x => Math.Abs(x - middle)).ThenBy(x => x).Take(MaxShiftedRoutes);
        }

        /// <summary>Bewertet nur den kleinsten Abstand, damit viele Pins nicht schwerer wiegen als eine Überdeckung.</summary>
        private static double GetPinProximityPenalty(IReadOnlyList<Point> route, IReadOnlyCollection<ForeignPin> pins)
        {
            double nearest = PinClearance;
            for (int i = 0; i < route.Count - 1; i++)
            {
                Point a = route[i];
                Point b = route[i + 1];
                if (Math.Abs(a.X - b.X) >= Epsilon || Math.Abs(a.Y - b.Y) < Epsilon)
                    continue;

                double top = Math.Min(a.Y, b.Y);
                double bottom = Math.Max(a.Y, b.Y);
                foreach (var pin in pins)
                {
                    double dx = pin.Position.X - a.X;
                    if (Math.Abs(dx) >= nearest)
                        continue;

                    double dy = Math.Max(0, Math.Max(top - pin.Position.Y, pin.Position.Y - bottom));
                    nearest = Math.Min(nearest, Math.Sqrt(dx * dx + dy * dy));
                }
            }

            return nearest < PinClearance - Epsilon
                ? PinProximityBasePenalty + PinProximityPenalty * (1 - nearest / PinClearance)
                : 0;
        }

        /// <summary>
        /// Rechtwinkliger Verbinder mit höchstens einer Ecke (L-Form) für das Zeichnen per Klick.
        /// Bevorzugt die angegebene Ausrichtung der ersten Teillinie und vermeidet Überdeckungen.
        /// </summary>
        public static List<Point> RouteElbow(
            Point start,
            LegOrientation? preferredFirst,
            Point end,
            RouteEndHint endHint,
            IEnumerable<IReadOnlyList<Point>> existingWires,
            DrawingGrid grid)
        {
            var wires = existingWires.ToList();
            List<Point>? best = null;
            double bestScore = double.MaxValue;

            foreach (var first in new[] { LegOrientation.Horizontal, LegOrientation.Vertical })
            {
                var second = first == LegOrientation.Horizontal ? LegOrientation.Vertical : LegOrientation.Horizontal;
                var candidate = Build(start, end, first, second, grid);
                double score = Score(candidate, RouteEndHint.Free, endHint, wires);

                var actualFirst = GetEndOrientation(candidate, fromEnd: false);
                if (preferredFirst != null && actualFirst != null && actualFirst != preferredFirst)
                    score += PreferredOrientationPenalty;

                if (score < bestScore - 1e-6)
                {
                    bestScore = score;
                    best = candidate;
                }
            }

            return best ?? [start, end];
        }

        private static double Score(List<Point> route, RouteEndHint startHint, RouteEndHint endHint, List<IReadOnlyList<Point>> wires)
        {
            double score = 0;

            // "Harte" Überlappung: Leitung liegt irgendwo auf einer fremden/anderen Leitung (wirkt wie Verbindung).
            // "Weiche" Überlappung: gemeinsames Anfangs-/Endstück mit einer Leitung, die am selben Knoten beginnt;
            // diese wird nach dem Routing in einen echten Abzweig (Verbindungspunkt) umgewandelt.
            double hardOverlap = 0;
            double softOverlap = 0;
            var reversed = route.AsEnumerable().Reverse().ToList();

            foreach (var wire in wires)
            {
                double overlap = OverlapLength(route, wire);
                if (overlap <= Epsilon)
                    continue;

                double shared = SharedWithWireAt(route, wire) + SharedWithWireAt(reversed, wire);
                softOverlap += Math.Min(shared, overlap);
                hardOverlap += Math.Max(0, overlap - shared);
            }

            if (hardOverlap > Epsilon)
                score += OverlapBasePenalty + hardOverlap * OverlapLengthPenalty;
            if (softOverlap > Epsilon)
                score += SharedStubPenalty + softOverlap * LengthPenalty;

            score += PinPenalty(route[0], route[1], startHint);
            score += PinPenalty(route[^1], route[^2], endHint);

            score += (route.Count - 2) * BendPenalty;
            score += Length(route) * LengthPenalty;
            return score;
        }

        private static double SharedWithWireAt(IReadOnlyList<Point> route, IReadOnlyList<Point> wire)
        {
            Point start = route[0];
            if ((wire[0] - start).Length <= Epsilon)
                return SharedPrefixLength(route, wire);
            if ((wire[^1] - start).Length <= Epsilon)
                return SharedPrefixLength(route, wire.Reverse().ToList());
            return 0;
        }

        private static double PinPenalty(Point pin, Point next, RouteEndHint hint)
        {
            if (!hint.IsPin)
                return 0;

            double dx = next.X - pin.X;
            double dy = next.Y - pin.Y;
            if (Math.Abs(dy) > Epsilon && Math.Abs(dx) < Epsilon)
                return PinVerticalPenalty;
            if (hint.PreferredDirectionX != 0 && dx * hint.PreferredDirectionX < 0)
                return PinWrongSidePenalty;
            return 0;
        }

        /// <summary>
        /// Summe der kollinearen Überlappungslängen zweier orthogonaler Polylinien (reine Berührungspunkte zählen nicht).
        /// </summary>
        public static double OverlapLength(IReadOnlyList<Point> a, IReadOnlyList<Point> b)
        {
            double total = 0;
            for (int i = 0; i < a.Count - 1; i++)
            {
                for (int j = 0; j < b.Count - 1; j++)
                {
                    total += LegOverlap(a[i], a[i + 1], b[j], b[j + 1]);
                }
            }

            return total;
        }

        private static double LegOverlap(Point a1, Point a2, Point b1, Point b2)
        {
            bool aHoriz = Math.Abs(a1.Y - a2.Y) < Epsilon;
            bool aVert = Math.Abs(a1.X - a2.X) < Epsilon;
            bool bHoriz = Math.Abs(b1.Y - b2.Y) < Epsilon;
            bool bVert = Math.Abs(b1.X - b2.X) < Epsilon;

            if (aHoriz && bHoriz && !(aVert && bVert) && Math.Abs(a1.Y - b1.Y) < ParallelOverlapDistance)
            {
                double lo = Math.Max(Math.Min(a1.X, a2.X), Math.Min(b1.X, b2.X));
                double hi = Math.Min(Math.Max(a1.X, a2.X), Math.Max(b1.X, b2.X));
                return Math.Max(0, hi - lo);
            }

            if (aVert && bVert && !(aHoriz && bHoriz) && Math.Abs(a1.X - b1.X) < ParallelOverlapDistance)
            {
                double lo = Math.Max(Math.Min(a1.Y, a2.Y), Math.Min(b1.Y, b2.Y));
                double hi = Math.Min(Math.Max(a1.Y, a2.Y), Math.Max(b1.Y, b2.Y));
                return Math.Max(0, hi - lo);
            }

            return 0;
        }

        /// <summary>
        /// Länge des gemeinsamen Anfangsstücks zweier Polylinien, die am selben Punkt beginnen
        /// (beide laufen deckungsgleich in dieselbe Richtung).
        /// </summary>
        public static double SharedPrefixLength(IReadOnlyList<Point> a, IReadOnlyList<Point> b)
        {
            if (a.Count < 2 || b.Count < 2 || (a[0] - b[0]).Length > Epsilon)
                return 0;

            double shared = 0;
            int i = 0, j = 0;
            Point pa = a[0], pb = b[0];

            while (i < a.Count - 1 && j < b.Count - 1)
            {
                Vector da = a[i + 1] - pa;
                Vector db = b[j + 1] - pb;
                double la = da.Length;
                double lb = db.Length;

                if (la < Epsilon) { i++; pa = a[i]; continue; }
                if (lb < Epsilon) { j++; pb = b[j]; continue; }

                Vector ua = da / la;
                Vector ub = db / lb;
                if ((ua - ub).Length > 1e-3)
                    break;

                double step = Math.Min(la, lb);
                shared += step;
                pa += ua * step;
                pb += ub * step;

                if (la - step < Epsilon) { i++; pa = a[i]; }
                if (lb - step < Epsilon) { j++; pb = b[j]; }
            }

            return shared;
        }

        public static double Length(IReadOnlyList<Point> points)
        {
            double len = 0;
            for (int i = 0; i < points.Count - 1; i++)
                len += (points[i + 1] - points[i]).Length;
            return len;
        }

        public static Point PointAtDistance(IReadOnlyList<Point> points, double distance)
        {
            double remaining = distance;
            for (int i = 0; i < points.Count - 1; i++)
            {
                Vector d = points[i + 1] - points[i];
                double len = d.Length;
                if (remaining <= len)
                    return len < 1e-9 ? points[i] : points[i] + d * (remaining / len);
                remaining -= len;
            }

            return points[^1];
        }

        /// <summary>
        /// Schneidet die ersten <paramref name="distance"/> Längeneinheiten einer Polyline ab.
        /// </summary>
        public static List<Point> TrimStart(IReadOnlyList<Point> points, double distance)
        {
            double remaining = distance;
            for (int i = 0; i < points.Count - 1; i++)
            {
                Vector d = points[i + 1] - points[i];
                double len = d.Length;
                if (remaining < len - Epsilon)
                {
                    var result = new List<Point> { len < 1e-9 ? points[i] : points[i] + d * (remaining / len) };
                    for (int k = i + 1; k < points.Count; k++)
                        result.Add(points[k]);
                    return result;
                }

                remaining -= len;
            }

            return [points[^1]];
        }

        /// <summary>
        /// Entfernt deckungsgleiche und kollineare Zwischenpunkte (Endpunkte bleiben erhalten).
        /// </summary>
        /// <param name="splits">Vom Benutzer gesetzte Teilungsstellen; sie bleiben, solange die Leitung dort gerade weiterläuft.</param>
        public static void Simplify(List<Point> points, IReadOnlyCollection<Point>? splits = null)
        {
            if (points.Count <= 2)
                return;

            for (int i = points.Count - 2; i >= 1; i--)
            {
                if ((points[i] - points[i + 1]).Length < Epsilon || (points[i] - points[i - 1]).Length < Epsilon)
                    points.RemoveAt(i);
            }

            bool removed;
            do
            {
                removed = false;
                for (int i = 1; i < points.Count - 1; i++)
                {
                    Point prev = points[i - 1];
                    Point curr = points[i];
                    Point next = points[i + 1];

                    bool sameX = Math.Abs(prev.X - curr.X) < Epsilon && Math.Abs(curr.X - next.X) < Epsilon;
                    bool sameY = Math.Abs(prev.Y - curr.Y) < Epsilon && Math.Abs(curr.Y - next.Y) < Epsilon;

                    bool isKept = splits != null && ContainsPoint(splits, curr) && IsStrictlyBetween(prev, curr, next);
                    if ((sameX || sameY) && !isKept)
                    {
                        points.RemoveAt(i);
                        removed = true;
                        break;
                    }
                }
            } while (removed && points.Count > 2);
        }

        /// <summary>True, wenn der Punkt mit merklichem Abstand zu beiden Enden auf der waagerechten oder senkrechten Strecke liegt.</summary>
        public static bool IsStrictlyBetween(Point a, Point point, Point b)
        {
            return (Math.Abs(a.Y - b.Y) < Epsilon && Math.Abs(a.Y - point.Y) < Epsilon && IsInside(a.X, point.X, b.X))
                || (Math.Abs(a.X - b.X) < Epsilon && Math.Abs(a.X - point.X) < Epsilon && IsInside(a.Y, point.Y, b.Y));

            static bool IsInside(double a, double value, double b) =>
                value >= Math.Min(a, b) + Epsilon && value <= Math.Max(a, b) - Epsilon;
        }

        public static bool ContainsPoint(IEnumerable<Point> points, Point point) => points.Any(p => (p - point).Length < Epsilon);

        /// <summary>
        /// Zwischenpunkte, an denen die Leitung gerade weiterläuft. In einer gespeicherten Linienführung sind das
        /// die Teilungsstellen, andere überflüssige Punkte werden nie gespeichert.
        /// </summary>
        public static List<Point> FindStraightPoints(IReadOnlyList<Point> points) =>
            Enumerable.Range(1, Math.Max(0, points.Count - 2))
                .Where(i => IsStrictlyBetween(points[i - 1], points[i], points[i + 1]))
                .Select(i => points[i])
                .ToList();

        /// <summary>
        /// Ausrichtung der ersten nicht-degenerierten Teillinie (vom Anfang oder vom Ende her betrachtet).
        /// </summary>
        public static LegOrientation? GetEndOrientation(IReadOnlyList<Point> points, bool fromEnd)
        {
            for (int k = 0; k < points.Count - 1; k++)
            {
                Point a = fromEnd ? points[points.Count - 1 - k] : points[k];
                Point b = fromEnd ? points[points.Count - 2 - k] : points[k + 1];
                double dx = Math.Abs(a.X - b.X);
                double dy = Math.Abs(a.Y - b.Y);
                if (dx < Epsilon && dy < Epsilon)
                    continue;
                return dy <= dx ? LegOrientation.Horizontal : LegOrientation.Vertical;
            }

            return null;
        }

        public static bool AreEqual(IReadOnlyList<Point> a, IReadOnlyList<Point> b)
        {
            if (a.Count != b.Count)
                return false;
            for (int i = 0; i < a.Count; i++)
            {
                if ((a[i] - b[i]).Length > Epsilon)
                    return false;
            }
            return true;
        }
    }
}
