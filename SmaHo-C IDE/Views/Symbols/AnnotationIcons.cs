using SmaHo_C_IDE.Helper;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views.Symbols
{
    /// <summary>Kleine Bilder der Beschriftungen für die Gatter-Leiste.</summary>
    internal static class AnnotationIcons
    {
        private static readonly Geometry Text = Geometry.Parse("M 0,4 V 0 H 14 V 4 M 7,0 V 16 M 4,16 H 10");
        private static readonly Geometry Frame = Geometry.Parse("M 2,0 H 26 A 2,2 0 0 1 28,2 V 16 A 2,2 0 0 1 26,18 H 2 A 2,2 0 0 1 0,16 V 2 A 2,2 0 0 1 2,0 Z M 0,6 H 14 V 0");

        /// <param name="frameFill">Fläche des Rahmens; der Text hat keine.</param>
        public static Drawing Get(AnnotationType type, Brush line, Brush frameFill)
        {
            // Strichstärke passend zu den verkleinerten Gattersymbolen
            var drawing = type == AnnotationType.Text
                ? new GeometryDrawing(null, new Pen(line, 1.8), Text)
                : new GeometryDrawing(frameFill, new Pen(line, 1.4), Frame);
            drawing.Freeze();
            return drawing;
        }
    }
}
