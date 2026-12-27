using SmaHo_C_IDE.Helper;
using System.Windows;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views.Symbols
{
    /// <summary>Kleine Bilder der Beschriftungen für die Gatter-Leiste.</summary>
    internal static class AnnotationIcons
    {
        // Strichstärke passend zu den verkleinerten Gattersymbolen
        private static readonly Drawing Text = Create(1.8, null, "M 0,4 V 0 H 14 V 4 M 7,0 V 16 M 4,16 H 10");
        private static readonly Drawing Frame = Create(1.4, AnnotationBrushes.Get(Models.Project.FrameColor.Gray).Fill, "M 2,0 H 26 A 2,2 0 0 1 28,2 V 16 A 2,2 0 0 1 26,18 H 2 A 2,2 0 0 1 0,16 V 2 A 2,2 0 0 1 2,0 Z M 0,6 H 14 V 0");

        public static Drawing Get(AnnotationType type) => type == AnnotationType.Text ? Text : Frame;

        private static Drawing Create(double thickness, Brush? fill, string path)
        {
            var drawing = new GeometryDrawing(fill, new Pen(Brushes.Black, thickness), Geometry.Parse(path));
            drawing.Freeze();
            return drawing;
        }
    }
}
