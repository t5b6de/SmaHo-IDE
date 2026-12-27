namespace SmaHo_C_IDE.Helper
{
    /// <summary>Elemente zur Beschriftung. Sie sind keine Gatter und daher bewusst nicht Teil von <c>GateType</c>.</summary>
    public enum AnnotationType
    {
        Text,
        Frame
    }

    /// <summary>Anzeigenamen der Beschriftungen, Gegenstück zu <see cref="GateTypeInfo"/>.</summary>
    public static class AnnotationTypeInfo
    {
        public static string GetDisplayName(AnnotationType type) => type switch
        {
            AnnotationType.Text => "Text",
            AnnotationType.Frame => "Rahmen",
            _ => type.ToString(),
        };

        public static string GetToolTip(AnnotationType type) => type switch
        {
            AnnotationType.Text => "Text (Klick auf die Zeichenfläche öffnet die Eingabe)",
            AnnotationType.Frame => "Rahmen (auf der Zeichenfläche mit gedrückter Maustaste aufziehen)",
            _ => GetDisplayName(type),
        };
    }
}
