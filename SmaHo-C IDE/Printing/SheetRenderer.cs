using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace SmaHo_C_IDE.Printing
{
    /// <summary>Zeichnet ein Blatt samt Schriftfeld. Vorschau, Druck und PDF verwenden genau diese Zeichnung.</summary>
    public static class SheetRenderer
    {
        private const double cLabelFontSize = 7;
        private const double cValueFontSize = 11;
        private const double cCellPadding = 1.5;
        private const double cLabelTop = 1;
        private const double cValueTop = 5;

        private static readonly Pen LinePen = CreatePen();
        private static readonly Typeface LabelTypeface = new("Segoe UI");
        private static readonly Typeface ValueTypeface = new(
            new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        /// <summary>Beschriftungen und Werte des Schriftfelds von links nach rechts, mit ihrem Anteil an der Breite.</summary>
        public static IReadOnlyList<(string Label, string Value, double Share)> GetTitleBlockCells(
            PrintSheet sheet, string projectName, DateTime date) =>
        [
            ("Projekt", projectName, 0.30),
            // Der Teil steht in der Beschriftung, weil ein langer Seitenname gekürzt wird
            (sheet.PartCount > 1 ? $"Zeichnung (Teil {sheet.Part} von {sheet.PartCount})" : "Zeichnung", sheet.Page.Label, 0.30),
            ("Blatt", $"{sheet.Number} von {sheet.Count}", 0.14),
            ("Maßstab", sheet.ScaleText, 0.11),
            ("Datum", date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture), 0.15)
        ];

        /// <summary>Eingefrorene Zeichnung in WPF-Einheiten, Ursprung in der Papierecke.</summary>
        public static DrawingGroup Render(PrintSheet sheet, string projectName, DateTime date)
        {
            var format = sheet.Format;
            var drawing = new DrawingGroup();
            using (var context = drawing.Open())
            {
                var area = ToDips(format.DrawingArea);
                bool isSplit = sheet.PartCount > 1;
                if (isSplit)
                    context.PushClip(Freeze(new RectangleGeometry(area)));

                double scale = SheetFormat.GetDipsPerUnit(sheet.ScaleDenominator);
                context.PushTransform(Freeze(new MatrixTransform(
                    scale, 0, 0, scale, area.X - sheet.Origin.X * scale, area.Y - sheet.Origin.Y * scale)));

                // Nur was auf diesem Blatt liegt: Sonst stünde der ganze Schaltplan samt Suchtext unsichtbar auf jedem Teil
                foreach (var element in sheet.Page.Elements.Where(e => !isSplit || e.Bounds.IntersectsWith(sheet.VisibleArea)))
                    context.DrawDrawing(element.Drawing);

                context.Pop();
                if (isSplit)
                    context.Pop();

                if (format.ShowTitleBlock)
                    DrawTitleBlock(context, format.TitleBlock, GetTitleBlockCells(sheet, projectName, date));
            }

            drawing.Freeze();
            return drawing;
        }

        private static void DrawTitleBlock(DrawingContext context, Rect block, IEnumerable<(string Label, string Value, double Share)> cells)
        {
            context.DrawRectangle(null, LinePen, ToDips(block));

            double x = block.X;
            foreach (var (label, value, share) in cells)
            {
                double width = block.Width * share;
                if (x > block.X)
                    context.DrawLine(LinePen, ToDips(new Point(x, block.Top)), ToDips(new Point(x, block.Bottom)));

                DrawText(label, LabelTypeface, cLabelFontSize, PrintColors.TitleBlockLabel, cLabelTop);
                DrawText(value, ValueTypeface, cValueFontSize, PrintColors.TitleBlockValue, cValueTop);
                x += width;

                void DrawText(string text, Typeface typeface, double size, Brush brush, double top)
                {
                    var formatted = new FormattedText(
                        text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, size, brush, 1.0)
                    {
                        MaxTextWidth = (width - 2 * cCellPadding) * SheetFormat.DipsPerMillimeter,
                        MaxLineCount = 1,
                        Trimming = TextTrimming.CharacterEllipsis
                    };
                    context.DrawText(formatted, ToDips(new Point(x + cCellPadding, block.Y + top)));
                }
            }
        }

        private static Point ToDips(Point point) => new(point.X * SheetFormat.DipsPerMillimeter, point.Y * SheetFormat.DipsPerMillimeter);

        private static Rect ToDips(Rect rect) => new(ToDips(rect.TopLeft), ToDips(rect.BottomRight));

        private static T Freeze<T>(T freezable) where T : Freezable
        {
            freezable.Freeze();
            return freezable;
        }

        private static Pen CreatePen() => Freeze(new Pen(PrintColors.TitleBlockLine, 0.25 * SheetFormat.DipsPerMillimeter));
    }
}
