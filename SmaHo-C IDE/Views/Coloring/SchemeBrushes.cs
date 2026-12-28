using System.Windows;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views.Coloring
{
    /// <summary>
    /// Farben für Elemente, die sich in <c>OnRender</c> selbst zeichnen. Pinsel und Stifte nie in statischen Feldern merken:
    /// Bildschirm und Druck können zur selben Zeit verschiedene Farben haben.
    /// </summary>
    internal static class SchemeBrushes
    {
        // Der Wert selbst ist unwichtig: Jedes Schema bringt eigene Pinsel mit, ein Wechsel löst daher das Neuzeichnen aus
        private static readonly DependencyProperty RedrawTriggerProperty = DependencyProperty.RegisterAttached(
            "RedrawTrigger", typeof(Brush), typeof(SchemeBrushes),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>Zeichnet das Element neu, sobald ein anderes Farbschema gilt. Einmal im Konstruktor aufrufen.</summary>
        public static void RedrawOnSchemeChange(this FrameworkElement element) =>
            element.SetResourceReference(RedrawTriggerProperty, SchemeColors.DrawingArea);

        /// <summary>Pinsel des Farbschemas, das an dieser Stelle der Oberfläche oder des Drucks gilt.</summary>
        public static Brush GetBrush(this FrameworkElement element, ResourceKey color) => (Brush)element.FindResource(color);

        public static Pen GetPen(this FrameworkElement element, ResourceKey color, double thickness)
        {
            var pen = new Pen(element.GetBrush(color), thickness);
            pen.Freeze();
            return pen;
        }
    }
}
