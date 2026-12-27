using System.Windows.Media;

namespace SmaHo_C_IDE.Views
{
    /// <summary>Farben der Zeichenfläche und ihres Rasters.</summary>
    internal static class DrawingAreaBrushes
    {
        public static Brush Background { get; } = SelectionBrushes.CreateFrozen(Color.FromRgb(0xEF, 0xEF, 0xEF));

        public static Brush GridLine { get; } = SelectionBrushes.CreateFrozen(Color.FromRgb(0xE1, 0xE1, 0xE1));

        /// <summary>Dunkler als die Linien, weil ein Punkt viel weniger Fläche bedeckt.</summary>
        public static Brush GridDot { get; } = SelectionBrushes.CreateFrozen(Color.FromRgb(0xB4, 0xB4, 0xB4));
    }
}
