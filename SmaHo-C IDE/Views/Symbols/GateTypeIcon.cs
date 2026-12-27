using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Views.Controls;
using System.Windows;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views.Symbols
{
    /// <summary>
    /// Kleines Bild eines Gattertyps für Listen: das Symbol aus <see cref="GateSymbols"/>, bei Signal-Flaggen deren Umriss.
    /// Es wird auf die Größe des Elements verkleinert, aber nie vergrößert. Im Schaltplan gilt das nicht, dort zeichnet
    /// <see cref="GateSymbol"/> unverändert.
    /// </summary>
    public class GateTypeIcon : FrameworkElement
    {
        public static readonly DependencyProperty TypeProperty = DependencyProperty.Register(
            nameof(Type), typeof(GateType), typeof(GateTypeIcon),
            new FrameworkPropertyMetadata(GateType.None, FrameworkPropertyMetadataOptions.AffectsRender));

        public GateType Type
        {
            get => (GateType)GetValue(TypeProperty);
            set => SetValue(TypeProperty, value);
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            if (GetDrawing(Type) is not { } drawing || ActualWidth <= 0 || ActualHeight <= 0)
                return;

            var bounds = drawing.Bounds;
            double scale = Math.Min(1.0, Math.Min(ActualWidth / bounds.Width, ActualHeight / bounds.Height));
            var matrix = Matrix.Identity;
            matrix.Translate(-bounds.X - bounds.Width / 2, -bounds.Y - bounds.Height / 2);
            matrix.Scale(scale, scale);
            matrix.Translate(ActualWidth / 2, ActualHeight / 2);

            drawingContext.PushTransform(new MatrixTransform(matrix));
            drawingContext.DrawDrawing(drawing);
            drawingContext.Pop();
        }

        internal static Drawing? GetDrawing(GateType type) =>
            SignalFlagModel.IsSignalType(type) ? SignalFlagControl.GetOutlineDrawing(type) : GateSymbols.Get(type);
    }
}
