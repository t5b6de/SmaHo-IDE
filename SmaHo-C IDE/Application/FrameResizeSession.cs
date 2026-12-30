using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Views.Controls;
using System.Windows;

namespace SmaHo_C_IDE.Application
{
    /// <summary>
    /// Ändert die Größe eines Rahmens an einer Kante oder Ecke. Gezogene Kanten rasten ein, die übrigen bleiben stehen;
    /// der Inhalt bewegt sich nicht.
    /// </summary>
    internal sealed class FrameResizeSession(FrameAnnotation frame, FrameEdges edges, DrawingGrid grid)
    {
        private readonly Rect _start = frame.Bounds;
        private readonly bool _startWrapsTitle = frame.WrapsTitle;

        public bool HasChanged => frame.Bounds != _start;

        /// <param name="distance">Mausweg seit dem Beginn, nicht seit dem letzten Aufruf.</param>
        public void Move(Vector distance)
        {
            double left = _start.Left, top = _start.Top, right = _start.Right, bottom = _start.Bottom;

            if (edges.HasFlag(FrameEdges.Left))
                left = Math.Min(grid.Snap(left + distance.X), grid.SnapDown(right - AnnotationRules.MinFrameSize));
            else if (edges.HasFlag(FrameEdges.Right))
                right = Math.Max(grid.Snap(right + distance.X), grid.SnapUp(left + AnnotationRules.MinFrameSize));

            if (edges.HasFlag(FrameEdges.Top))
                top = Math.Min(grid.Snap(top + distance.Y), grid.SnapDown(bottom - AnnotationRules.MinFrameSize));
            else if (edges.HasFlag(FrameEdges.Bottom))
                bottom = Math.Max(grid.Snap(bottom + distance.Y), grid.SnapUp(top + AnnotationRules.MinFrameSize));

            // Größe von Rundungsresten befreien, sie steht so in der Projektdatei
            Point size = DrawingGrid.Clean(new Point(right - left, bottom - top));
            var bounds = new Rect(left, top, size.X, size.Y);

            // Titel aus älteren Dateien brechen ab der ersten Größenänderung um, zurück am Anfang ist nichts geändert
            frame.WrapsTitle = _startWrapsTitle || bounds != _start;
            frame.SetBounds(bounds);
        }
    }
}
