using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Views.Coloring;
using SmaHo_C_IDE.Views.Controls;
using System.Windows;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views.Symbols
{
    /// <summary>
    /// Kleines Bild eines Gattertyps für Listen: das Symbol aus <see cref="GateSymbols"/>, bei Signal-Flaggen deren Umriss,
    /// bei Beschriftungen aus <see cref="AnnotationIcons"/>.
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

        public static readonly DependencyProperty AnnotationProperty = DependencyProperty.Register(
            nameof(Annotation), typeof(AnnotationType?), typeof(GateTypeIcon),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>Beschriftung statt eines Gattertyps; hat Vorrang vor <see cref="Type"/>.</summary>
        public AnnotationType? Annotation
        {
            get => (AnnotationType?)GetValue(AnnotationProperty);
            set => SetValue(AnnotationProperty, value);
        }

        public GateTypeIcon() => this.RedrawOnSchemeChange();

        protected override void OnRender(DrawingContext drawingContext)
        {
            var line = this.GetBrush(SchemeColors.IconLine);
            var symbol = Annotation is { } annotation
                ? AnnotationIcons.Get(annotation, line, this.GetBrush(SchemeColors.FrameGrayFill))
                : GetDrawing(Type, line, this.GetBrush(SchemeColors.IconFill));
            if (symbol is not { } drawing || ActualWidth <= 0 || ActualHeight <= 0)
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

        internal static Drawing? GetDrawing(GateType type, Brush line, Brush fill)
        {
            if (SignalFlagModel.IsSignalType(type))
                return SignalFlagControl.GetOutlineDrawing(type, line);

            // Mit dem Blinksignal darunter wäre die LED verkleinert nicht mehr zu erkennen
            var symbol = GateSymbols.Get(type, line, fill);
            return type == GateType.Led && symbol is DrawingGroup group ? group.Children[0] : symbol;
        }
    }
}
