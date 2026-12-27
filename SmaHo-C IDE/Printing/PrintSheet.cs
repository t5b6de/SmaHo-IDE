using SmaHo_C_IDE.Helper;
using System.Windows;

namespace SmaHo_C_IDE.Printing
{
    /// <summary>Ein Blatt Papier mit einer Seite des Schaltplans oder einem Teil davon.</summary>
    /// <param name="Number">Blattnummer in der gesamten Ausgabe, ab 1.</param>
    /// <param name="Count">Anzahl aller Blätter der Ausgabe.</param>
    /// <param name="Part">Teil der Seite ab 1, zeilenweise von links oben gezählt.</param>
    /// <param name="ScaleDenominator">n im Maßstab 1:n.</param>
    /// <param name="Origin">Zeichenkoordinate in der linken oberen Ecke der <see cref="SheetFormat.DrawingArea"/>.</param>
    public sealed record PrintSheet(
        PrintPage Page, SheetFormat Format, int Number, int Count, int Part, int PartCount, double ScaleDenominator, Point Origin)
    {
        public string ScaleText => GetScaleText(ScaleDenominator);

        /// <summary>Sichtbarer Ausschnitt in Zeichenkoordinaten.</summary>
        public Rect VisibleArea => new(Origin, SheetLayout.GetVisibleSize(Format, ScaleDenominator));

        public static string GetScaleText(double denominator) => $"1:{denominator:0.##}";
    }

    /// <summary>Verteilt Seiten auf Blätter; dieselbe Aufteilung gilt für Vorschau, Druck und PDF.</summary>
    public static class SheetLayout
    {
        /// <summary>Feste Maßstäbe (n in 1:n), aus denen der Benutzer wählt.</summary>
        public static IReadOnlyList<double> ScaleDenominators { get; } = [1, 1.5, 2, 2.5, 4, 5, 10];

        /// <summary>Schützt vor versehentlich riesigen Ausgaben, z. B. weil ein Gatter weit abseits liegt.</summary>
        public const int MaxSheetCount = 500;

        /// <summary>Kleiner Überstand durch Rundung soll kein weiteres Blatt kosten.</summary>
        private const double cTolerance = 1e-6;

        /// <summary>Leere Seiten ergeben kein Blatt.</summary>
        /// <param name="fixedScaleDenominator">n in 1:n; null = jede Seite für sich auf ein Blatt einpassen, höchstens 1:1.</param>
        /// <exception cref="InvalidOperationException">Es wären mehr als <see cref="MaxSheetCount"/> Blätter.</exception>
        public static IReadOnlyList<PrintSheet> Create(IEnumerable<PrintPage> pages, SheetFormat format, double? fixedScaleDenominator)
        {
            var tiles = pages.Where(p => !p.IsEmpty).Select(page =>
            {
                double denominator = fixedScaleDenominator ?? GetFittingDenominator(page.Bounds.Size, format);
                var area = GetVisibleSize(format, denominator);
                return (Page: page, Denominator: denominator, Area: area,
                    Columns: GetTileCount(page.Bounds.Width, area.Width),
                    Rows: GetTileCount(page.Bounds.Height, area.Height));
            }).ToList();

            double count = tiles.Sum(t => t.Columns * t.Rows);
            if (count > MaxSheetCount)
                throw new InvalidOperationException(
                    $"Das ergäbe {count:N0} Blätter, möglich sind {MaxSheetCount}. Bitte einen kleineren Maßstab, ein größeres Papierformat oder weniger Zeichnungen wählen.");

            var sheets = new List<PrintSheet>();
            foreach (var (page, denominator, area, columns, rows) in tiles)
            {
                // Der Inhalt steht mittig auf der gesamten Fläche aller Blätter dieser Seite
                var start = new Point(
                    page.Bounds.X + (page.Bounds.Width - columns * area.Width) / 2,
                    page.Bounds.Y + (page.Bounds.Height - rows * area.Height) / 2);
                int partCount = (int)(columns * rows);
                for (int part = 0; part < partCount; part++)
                {
                    int column = part % (int)columns;
                    int row = part / (int)columns;
                    sheets.Add(new PrintSheet(
                        page, format, sheets.Count + 1, (int)count, part + 1, partCount, denominator,
                        start + new Vector(column * area.Width, row * area.Height)));
                }
            }

            return sheets;
        }

        /// <summary>Größe des Ausschnitts, der auf ein Blatt passt, in Zeicheneinheiten.</summary>
        internal static Size GetVisibleSize(SheetFormat format, double denominator) => new(
            format.DrawingArea.Width * DrawingGrid.UnitsPerMillimeter * denominator,
            format.DrawingArea.Height * DrawingGrid.UnitsPerMillimeter * denominator);

        private static double GetFittingDenominator(Size content, SheetFormat format)
        {
            var area = GetVisibleSize(format, 1);
            double denominator = Math.Max(1, Math.Max(content.Width / area.Width, content.Height / area.Height));

            // Aufgerundet auf die angezeigten zwei Stellen, damit der Maßstab im Schriftfeld genau stimmt
            return Math.Ceiling(denominator * 100 - cTolerance) / 100;
        }

        // double, weil abwegige Inhalte die Grenzen von int sprengen können
        private static double GetTileCount(double content, double area) => Math.Max(1, Math.Ceiling(content / area - cTolerance));
    }
}
