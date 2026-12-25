using SmaHo_C_IDE.Models;
using System.Windows;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views.Symbols
{
    /// <summary>
    /// Zeichnet das Symbol eines Gattertyps aus <see cref="GateSymbols"/> in den Koordinaten des Gatter-Controls.
    /// Ein einziges Element ohne Unterelemente, damit große Schaltpläne flüssig bleiben.
    /// </summary>
    public class GateSymbol : FrameworkElement
    {
        public static readonly DependencyProperty TypeProperty = DependencyProperty.Register(
            nameof(Type), typeof(GateType), typeof(GateSymbol),
            new FrameworkPropertyMetadata(GateType.None, FrameworkPropertyMetadataOptions.AffectsRender));

        public GateType Type
        {
            get => (GateType)GetValue(TypeProperty);
            set => SetValue(TypeProperty, value);
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            if (GateSymbols.Get(Type) is Drawing symbol)
                drawingContext.DrawDrawing(symbol);
        }
    }
}
