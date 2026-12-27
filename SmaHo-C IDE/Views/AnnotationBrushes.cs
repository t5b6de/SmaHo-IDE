using SmaHo_C_IDE.Models.Project;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views
{
    /// <summary>Farben eines Rahmens. Die Füllungen sind durchscheinend, damit Raster und innere Rahmen sichtbar bleiben.</summary>
    public sealed record FrameBrushes(Brush Stroke, Brush Fill, Brush TitleFill);

    /// <summary>Farben der Texte und Rahmen auf der Zeichenfläche.</summary>
    internal static class AnnotationBrushes
    {
        public static Brush Text { get; } = SelectionBrushes.CreateFrozen(Color.FromRgb(0x33, 0x33, 0x33));

        private static readonly Dictionary<FrameColor, FrameBrushes> Frames = new()
        {
            [FrameColor.Gray] = CreateFrame(0x8E, 0x8E, 0x8E),
            [FrameColor.Blue] = CreateFrame(0x6C, 0x9A, 0xC8),
            [FrameColor.Green] = CreateFrame(0x74, 0xAA, 0x74),
            [FrameColor.Yellow] = CreateFrame(0xC9, 0xA6, 0x3C),
            [FrameColor.Red] = CreateFrame(0xC9, 0x80, 0x80)
        };

        public static FrameBrushes Get(FrameColor color) => Frames[color];

        private static FrameBrushes CreateFrame(byte r, byte g, byte b) => new(
            SelectionBrushes.CreateFrozen(Color.FromRgb(r, g, b)),
            SelectionBrushes.CreateFrozen(Color.FromArgb(0x26, r, g, b)),
            SelectionBrushes.CreateFrozen(Color.FromArgb(0x70, r, g, b)));
    }
}
