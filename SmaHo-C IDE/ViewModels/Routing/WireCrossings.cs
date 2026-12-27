using System.Windows;

namespace SmaHo_C_IDE.ViewModels.Routing
{
    /// <summary>Linienführung einer Leitung und das Netz, zu dem sie gehört (nur zum Vergleichen).</summary>
    public readonly record struct WireRoute(object Net, IReadOnlyList<Point> Points);

    /// <summary>
    /// Bogen über eine oder mehrere dicht nebeneinander kreuzende Leitungen. Waagerechte Teillinien wölben sich nach oben,
    /// senkrechte nach rechts.
    /// </summary>
    /// <param name="LegIndex">Teillinie ab diesem Stützpunkt.</param>
    /// <param name="First">Kleinste überbrückte Kreuzung (X bei waagerechter, Y bei senkrechter Teillinie).</param>
    /// <param name="Last">Größte überbrückte Kreuzung; gleich <paramref name="First"/> beim einfachen Halbkreis.</param>
    /// <param name="Radius">Höhe des Bogens und Überstand auf beiden Seiten.</param>
    public readonly record struct WireHop(int LegIndex, double First, double Last, double Radius);

    /// <summary>
    /// Bestimmt, wo eine Leitung mit einem Bogen über eine fremde hinwegläuft. Reine Darstellung.
    /// <list type="bullet">
    /// <item>Den Bogen bekommt die später gezeichnete Leitung. Berühren sich Leitungen nur an einer Ecke, einem Ende oder
    /// Verbindungspunkt, gibt es keinen.</item>
    /// <item>Kreuzungen, deren Bögen ineinanderliefen, überspannt ein gemeinsamer flacher Bogen.</item>
    /// <item>Fehlt der Platz (Ecke, parallele Leitung oder anderer Bogen daneben), wird der Bogen kleiner und entfällt zuletzt.</item>
    /// </list>
    /// </summary>
    public static class WireCrossings
    {
        public const double Radius = 4.0;
        public const double SmallRadius = 3.0;

        /// <summary>Mindestabstand eines Bogens zu Ecken, anderen Leitungen und Bögen, gemessen zwischen den Linienmitten.</summary>
        public const double Gap = 2.0;

        private const double Epsilon = OrthogonalRouter.Epsilon;
        private const double CellSize = 64.0;

        private readonly record struct Leg(int Wire, int Index, double Position, double Min, double Max);

        private readonly record struct Crossing(Leg Leg, bool IsHorizontal, double At);

        /// <param name="wires">Alle Leitungen einer Seite, die zuletzt gezeichnete am Ende.</param>
        /// <returns>Bögen je Leitung, geordnet nach Teillinie und Koordinate.</returns>
        public static IReadOnlyList<WireHop>[] FindHops(IReadOnlyList<WireRoute> wires)
        {
            var horizontal = new List<Leg>();
            var vertical = new List<Leg>();
            for (int wire = 0; wire < wires.Count; wire++)
                AddLegs(wires[wire].Points, wire, horizontal, vertical);

            // Nach Lage sortiert bleiben je Teillinie nur die wenigen zu prüfen, die in ihrem Bereich liegen
            horizontal.Sort((a, b) => a.Position.CompareTo(b.Position));
            vertical.Sort((a, b) => a.Position.CompareTo(b.Position));

            var result = new IReadOnlyList<WireHop>[wires.Count];
            Array.Fill(result, []);

            var placement = new Placement(wires, horizontal, vertical);
            foreach (var group in GroupByArc(FindCrossings(wires, horizontal, vertical)))
                placement.Place(group);

            foreach (var hops in placement.Hops.GroupBy(h => h.Wire, h => h.Hop))
                result[hops.Key] = hops.OrderBy(h => h.LegIndex).ThenBy(h => h.First).ToList();

            return result;
        }

        /// <summary>
        /// Fasst Teillinien zusammen, die in gleicher Richtung weiterlaufen; beim Ziehen entstehen vorübergehend solche
        /// Zwischenpunkte. Sie sollen einen Bogen weder verhindern noch einengen.
        /// </summary>
        public static IReadOnlyList<Point> MergeStraightLegs(IReadOnlyList<Point> points)
        {
            var result = new List<Point>(points.Count);
            foreach (Point point in points)
            {
                if (result.Count > 0 && (point - result[^1]).Length < Epsilon)
                    continue;

                if (result.Count > 1 && ContinuesStraight(result[^2], result[^1], point))
                    result[^1] = point;
                else
                    result.Add(point);
            }

            return result;
        }

        private static bool ContinuesStraight(Point a, Point b, Point c) =>
            (Math.Abs(a.X - b.X) < Epsilon && Math.Abs(b.X - c.X) < Epsilon && (b.Y - a.Y) * (c.Y - b.Y) > 0)
            || (Math.Abs(a.Y - b.Y) < Epsilon && Math.Abs(b.Y - c.Y) < Epsilon && (b.X - a.X) * (c.X - b.X) > 0);

        private static void AddLegs(IReadOnlyList<Point> points, int wire, List<Leg> horizontal, List<Leg> vertical)
        {
            for (int i = 0; i < points.Count - 1; i++)
            {
                Point a = points[i];
                Point b = points[i + 1];
                bool sameX = Math.Abs(a.X - b.X) < Epsilon;
                bool sameY = Math.Abs(a.Y - b.Y) < Epsilon;
                if (sameY && !sameX)
                    horizontal.Add(new Leg(wire, i, a.Y, Math.Min(a.X, b.X), Math.Max(a.X, b.X)));
                else if (sameX && !sameY)
                    vertical.Add(new Leg(wire, i, a.X, Math.Min(a.Y, b.Y), Math.Max(a.Y, b.Y)));
            }
        }

        private static List<Crossing> FindCrossings(IReadOnlyList<WireRoute> wires, List<Leg> horizontal, List<Leg> vertical)
        {
            var crossings = new List<Crossing>();
            foreach (var h in horizontal)
            {
                for (int i = FindFirstFrom(vertical, h.Min + Epsilon); i < vertical.Count && vertical[i].Position < h.Max - Epsilon; i++)
                {
                    var v = vertical[i];
                    if (!Crosses(h, v) || wires[h.Wire].Net.Equals(wires[v.Wire].Net))
                        continue;

                    crossings.Add(h.Wire > v.Wire ? new Crossing(h, true, v.Position) : new Crossing(v, false, h.Position));
                }
            }

            return crossings;
        }

        /// <summary>Echte Kreuzung: Der Schnittpunkt liegt auf keiner der beiden Teillinien am Ende.</summary>
        private static bool Crosses(Leg a, Leg b) =>
            b.Position > a.Min + Epsilon && b.Position < a.Max - Epsilon
            && a.Position > b.Min + Epsilon && a.Position < b.Max - Epsilon;

        /// <summary>Teilt die Kreuzungen in Gruppen auf, die jeweils ein gemeinsamer Bogen überspannt; ältere Leitungen zuerst.</summary>
        private static IEnumerable<List<Crossing>> GroupByArc(List<Crossing> crossings)
        {
            crossings.Sort((a, b) =>
                a.Leg.Wire != b.Leg.Wire ? a.Leg.Wire.CompareTo(b.Leg.Wire)
                : a.Leg.Index != b.Leg.Index ? a.Leg.Index.CompareTo(b.Leg.Index)
                : a.At.CompareTo(b.At));

            var group = new List<Crossing>();
            foreach (var crossing in crossings)
            {
                if (group.Count > 0 && (group[^1].Leg != crossing.Leg || crossing.At - group[^1].At >= 2 * Radius + Gap - Epsilon))
                {
                    yield return group;
                    group = [];
                }

                group.Add(crossing);
            }

            if (group.Count > 0)
                yield return group;
        }

        /// <summary>Index der ersten Teillinie, deren Lage nicht kleiner ist als der angegebene Wert.</summary>
        private static int FindFirstFrom(List<Leg> sorted, double position)
        {
            int low = 0;
            int high = sorted.Count;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (sorted[middle].Position < position)
                    low = middle + 1;
                else
                    high = middle;
            }

            return low;
        }

        /// <summary>Setzt Bögen nacheinander dorthin, wo sie nichts anderes berühren.</summary>
        private sealed class Placement(IReadOnlyList<WireRoute> wires, List<Leg> horizontal, List<Leg> vertical)
        {
            private readonly Dictionary<(int, int), List<Rect>> _occupied = [];

            public List<(int Wire, WireHop Hop)> Hops { get; } = [];

            public void Place(List<Crossing> group)
            {
                var (leg, isHorizontal, first) = group[0];
                double last = group[^1].At;
                foreach (double radius in new[] { Radius, SmallRadius })
                {
                    if (!IsFree(leg, isHorizontal, first, last, radius))
                        continue;

                    Hops.Add((leg.Wire, new WireHop(leg.Index, first, last, radius)));
                    Occupy(GetArea(leg, isHorizontal, first, last, radius));
                    return;
                }

                if (group.Count == 1)
                    return;

                // Oft stört nur eine Seite (z. B. eine Ecke neben der letzten Kreuzung): an der größten Lücke teilen
                int split = Enumerable.Range(1, group.Count - 1).MaxBy(i => group[i].At - group[i - 1].At);
                Place(group.GetRange(0, split));
                Place(group.GetRange(split, group.Count - split));
            }

            private bool IsFree(Leg leg, bool isHorizontal, double first, double last, double radius)
            {
                double start = first - radius - Gap;
                double end = last + radius + Gap;
                if (start < leg.Min - Epsilon || end > leg.Max + Epsilon)
                    return false;

                // Quer zur Teillinie: Wölbung samt Abstand, siehe WireHop
                double near = isHorizontal ? leg.Position - radius - Gap : leg.Position;
                double far = isHorizontal ? leg.Position : leg.Position + radius + Gap;

                var parallel = isHorizontal ? horizontal : vertical;
                for (int i = FindFirstFrom(parallel, near + (isHorizontal ? Epsilon : -Epsilon)); i < parallel.Count; i++)
                {
                    var other = parallel[i];
                    if (other.Position > far + (isHorizontal ? Epsilon : -Epsilon))
                        break;
                    if (other != leg && other.Max > start + Epsilon && other.Min < end - Epsilon)
                        return false;
                }

                // Quer verlaufende Leitungen stören nur dann nicht, wenn genau dieser Bogen über sie hinwegführt
                var across = isHorizontal ? vertical : horizontal;
                for (int i = FindFirstFrom(across, start + Epsilon); i < across.Count && across[i].Position < end - Epsilon; i++)
                {
                    var other = across[i];
                    // Auch wer die Leitung unter dem Bogen nur berührt, stört
                    bool isOutside = isHorizontal
                        ? other.Max <= near + Epsilon || other.Min > far + Epsilon
                        : other.Max < near - Epsilon || other.Min >= far - Epsilon;
                    if (isOutside)
                        continue;

                    bool isBridged = other.Position > first - Epsilon && other.Position < last + Epsilon
                        && other.Wire < leg.Wire
                        && !wires[other.Wire].Net.Equals(wires[leg.Wire].Net)
                        && Crosses(leg, other);
                    if (!isBridged)
                        return false;
                }

                var area = GetArea(leg, isHorizontal, first, last, radius);
                area.Inflate(Gap - Epsilon, Gap - Epsilon);
                return !GetCells(area).Any(cell =>
                    _occupied.TryGetValue(cell, out var others) && others.Exists(area.IntersectsWith));
            }

            private static Rect GetArea(Leg leg, bool isHorizontal, double first, double last, double radius)
            {
                double length = last - first + 2 * radius;
                return isHorizontal
                    ? new Rect(first - radius, leg.Position - radius, length, radius)
                    : new Rect(leg.Position, first - radius, radius, length);
            }

            private void Occupy(Rect area)
            {
                foreach (var cell in GetCells(area))
                {
                    if (!_occupied.TryGetValue(cell, out var areas))
                        _occupied.Add(cell, areas = []);
                    areas.Add(area);
                }
            }

            private static IEnumerable<(int, int)> GetCells(Rect area)
            {
                for (int x = (int)Math.Floor(area.Left / CellSize); x <= (int)Math.Floor(area.Right / CellSize); x++)
                {
                    for (int y = (int)Math.Floor(area.Top / CellSize); y <= (int)Math.Floor(area.Bottom / CellSize); y++)
                        yield return (x, y);
                }
            }
        }
    }
}
