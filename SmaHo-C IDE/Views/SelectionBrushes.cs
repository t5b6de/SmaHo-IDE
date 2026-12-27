using System.Windows.Media;

namespace SmaHo_C_IDE.Views
{
    /// <summary>Farben der Auswahl, gemeinsam für Gatter, Leitungen und Auswahlrahmen.</summary>
    internal static class SelectionBrushes
    {
        public static Brush Outline { get; } = CreateFrozen(Color.FromRgb(0x1E, 0x6F, 0xD9));

        /// <summary>Hinterlegung ausgewählter Elemente; deckend, damit sich überlappende Leitungen nicht dunkler färben.</summary>
        public static Brush Halo { get; } = CreateFrozen(Color.FromRgb(0x9C, 0xC8, 0xFA));

        public static Brush BandFill { get; } = CreateFrozen(Color.FromArgb(0x28, 0x1E, 0x6F, 0xD9));

        internal static SolidColorBrush CreateFrozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }
}
