using SmaHo_C_IDE.Helper;
using System.Windows;

namespace SmaHo_C_IDE.Printing
{
    /// <summary>Papierformate. Die Namen stehen in der Einstellungsdatei, daher nicht umbenennen.</summary>
    public enum PaperFormat
    {
        A4,
        A3,
        A2,
        A1
    }

    /// <summary>Aufteilung eines Blattes: Papier, Ränder, Zeichnung und Schriftfeld. Alle Maße in mm.</summary>
    public sealed record SheetFormat(PaperFormat Paper, bool IsLandscape, bool ShowTitleBlock)
    {
        /// <summary>Rand ringsum; größer als der nicht bedruckbare Rand üblicher Drucker.</summary>
        public const double Margin = 10;

        public const double TitleBlockHeight = 12;
        private const double cTitleBlockMaxWidth = 277;
        private const double cTitleBlockGap = 3;

        /// <summary>WPF-Einheiten (1/96 Zoll) je mm.</summary>
        public const double DipsPerMillimeter = 96 / 25.4;

        public static Size GetPortraitSize(PaperFormat paper) => paper switch
        {
            PaperFormat.A4 => new Size(210, 297),
            PaperFormat.A3 => new Size(297, 420),
            PaperFormat.A2 => new Size(420, 594),
            PaperFormat.A1 => new Size(594, 841),
            _ => throw new ArgumentOutOfRangeException(nameof(paper))
        };

        public Size PaperSize
        {
            get
            {
                var size = GetPortraitSize(Paper);
                return IsLandscape ? new Size(size.Height, size.Width) : size;
            }
        }

        /// <summary>Papiergröße in WPF-Einheiten.</summary>
        public Size PaperSizeInDips => new(PaperSize.Width * DipsPerMillimeter, PaperSize.Height * DipsPerMillimeter);

        /// <summary>Bereich für die Zeichnung.</summary>
        public Rect DrawingArea => new(
            Margin,
            Margin,
            PaperSize.Width - 2 * Margin,
            PaperSize.Height - 2 * Margin - (ShowTitleBlock ? TitleBlockHeight + cTitleBlockGap : 0));

        /// <summary>Schriftfeld unten rechts; auf großen Blättern nicht über die ganze Breite.</summary>
        public Rect TitleBlock
        {
            get
            {
                if (!ShowTitleBlock)
                    return Rect.Empty;

                double width = Math.Min(PaperSize.Width - 2 * Margin, cTitleBlockMaxWidth);
                return new Rect(PaperSize.Width - Margin - width, PaperSize.Height - Margin - TitleBlockHeight, width, TitleBlockHeight);
            }
        }

        /// <summary>WPF-Einheiten je Zeicheneinheit bei einem Maßstab.</summary>
        public static double GetDipsPerUnit(double scaleDenominator) => DipsPerMillimeter / DrawingGrid.UnitsPerMillimeter / scaleDenominator;
    }
}
