namespace SmaHo_C_IDE.Models.Project
{
    /// <summary>
    /// Kopierter Teil einer Seite, Inhalt der Zwischenablage. Er besteht aus denselben Bausteinen wie eine Projektdatei
    /// und trägt deshalb deren Formatversion (<see cref="ProjectDocument.CurrentFormatVersion"/>).
    /// </summary>
    public class FragmentDocument
    {
        /// <summary>Betrag, den keine Koordinate überschreiten darf; weit außerhalb der erreichbaren Zeichenfläche.</summary>
        public const double MaxCoordinate = 1_000_000;

        public int FormatVersion { get; set; } = ProjectDocument.CurrentFormatVersion;

        /// <summary>
        /// Kennung des Ausschneidens, null bei einer Kopie. Damit erkennt der Editor das erste Einfügen in dasselbe Projekt.
        /// </summary>
        public Guid? CutId { get; set; }

        /// <summary>
        /// Gatter mit ihren ursprünglichen IDs, Signalnamen und Positionen, die Leitungen dazwischen sowie Texte und Rahmen.
        /// Titel und Beschreibung der Seite bleiben leer, Portnamen fehlen.
        /// </summary>
        public PageDocument? Content { get; set; }
    }
}
