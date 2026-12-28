using SmaHo_C_IDE.Views.Coloring;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views.Controls
{
    /// <summary>Kanten, die beim Ändern der Größe wandern; an einer Ecke zwei zugleich.</summary>
    [Flags]
    public enum FrameEdges
    {
        None = 0,
        Left = 1,
        Top = 2,
        Right = 4,
        Bottom = 8
    }

    /// <summary>
    /// Griffe an Ecken und Kantenmitten, solange genau ein Rahmen ausgewählt ist. Reine Bedienhilfe; die Maus wertet
    /// <c>EditorPage</c> über <see cref="Find"/> aus.
    /// </summary>
    public sealed class FrameHandles : FrameworkElement
    {
        private const double cSize = 8.0;
        private const double cHitRadius = 7.0;

        private static readonly FrameEdges[] Handles =
        [
            FrameEdges.Left | FrameEdges.Top, FrameEdges.Right | FrameEdges.Top,
            FrameEdges.Left | FrameEdges.Bottom, FrameEdges.Right | FrameEdges.Bottom,
            FrameEdges.Left, FrameEdges.Top, FrameEdges.Right, FrameEdges.Bottom
        ];

        private Rect _bounds;
        private double _scale = 1.0;

        /// <summary>Rahmen, zu dem die Griffe gehören; null, wenn keine zu sehen sind.</summary>
        public FrameAnnotation? Frame { get; private set; }

        public FrameHandles()
        {
            IsHitTestVisible = false;
            Panel.SetZIndex(this, 7);
            this.RedrawOnSchemeChange();
        }

        /// <param name="scale">Zeicheneinheiten je Bildschirmeinheit.</param>
        public void Show(FrameAnnotation? frame, double scale)
        {
            var bounds = frame?.Bounds ?? Rect.Empty;
            if (ReferenceEquals(frame, Frame) && bounds == _bounds && scale == _scale)
                return;

            Frame = frame;
            _bounds = bounds;
            _scale = scale;
            InvalidateVisual();
        }

        /// <summary>
        /// Griff unter der Maus. Bei kleinen Rahmen schrumpft der Fangbereich, damit dazwischen Rand zum Verschieben bleibt.
        /// </summary>
        public FrameEdges Find(Point point)
        {
            if (Frame == null)
                return FrameEdges.None;

            double radius = Math.Min(cHitRadius * _scale, Math.Min(_bounds.Width, _bounds.Height) / 6);
            return Array.Find(Handles, h =>
            {
                Vector distance = point - GetPosition(h);
                return Math.Abs(distance.X) <= radius && Math.Abs(distance.Y) <= radius;
            });
        }

        internal Point GetPosition(FrameEdges handle) => new(
            handle.HasFlag(FrameEdges.Left) ? _bounds.Left : handle.HasFlag(FrameEdges.Right) ? _bounds.Right : (_bounds.Left + _bounds.Right) / 2,
            handle.HasFlag(FrameEdges.Top) ? _bounds.Top : handle.HasFlag(FrameEdges.Bottom) ? _bounds.Bottom : (_bounds.Top + _bounds.Bottom) / 2);

        protected override void OnRender(DrawingContext drawingContext)
        {
            if (Frame == null)
                return;

            double size = Math.Min(cSize * _scale, Math.Min(_bounds.Width, _bounds.Height) / 4);
            var pen = this.GetPen(SchemeColors.SelectionOutline, 1.5 * _scale);
            var fill = this.GetBrush(SchemeColors.FrameHandle);
            foreach (var handle in Handles)
                drawingContext.DrawRectangle(fill, pen, new Rect(GetPosition(handle) - new Vector(size, size) / 2, new Size(size, size)));
        }
    }
}
