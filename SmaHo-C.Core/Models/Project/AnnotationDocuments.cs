namespace SmaHo_C_IDE.Models.Project
{
    /// <summary>Schriftgrößen eines Textes. Die Namen stehen in der Projektdatei, daher nicht umbenennen.</summary>
    public enum TextSize
    {
        Small,
        Normal,
        Large,
        Huge
    }

    /// <summary>Farben eines Rahmens. Die Namen stehen in der Projektdatei, daher nicht umbenennen.</summary>
    public enum FrameColor
    {
        Gray,
        Blue,
        Green,
        Yellow,
        Red
    }

    /// <summary>
    /// Freier Text auf der Zeichenfläche. Dient nur der Dokumentation: ohne ID, ohne Verweise, vom Compiler ignoriert.
    /// </summary>
    public record TextDocument
    {
        /// <summary>Linke obere Ecke; die Größe ergibt sich aus Inhalt und Schrift.</summary>
        public double X { get; set; }
        public double Y { get; set; }

        /// <summary>Nie leer, Zeilen durch "\n" getrennt (<see cref="AnnotationRules"/>).</summary>
        public string Text { get; set; } = string.Empty;

        public TextSize Size { get; set; } = TextSize.Normal;
        public bool IsBold { get; set; }
    }

    /// <summary>
    /// Rechteck hinter Gattern und Leitungen, das zusammengehörige Teile zeigt. Was darin liegt, ergibt sich allein aus der
    /// Lage und steht nicht in der Datei. Der Compiler ignoriert Rahmen.
    /// </summary>
    public record FrameDocument
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }

        /// <summary>Einzeilig; null, wenn der Rahmen keinen Titel hat.</summary>
        public string? Title { get; set; }

        public FrameColor Color { get; set; } = FrameColor.Gray;
    }
}
