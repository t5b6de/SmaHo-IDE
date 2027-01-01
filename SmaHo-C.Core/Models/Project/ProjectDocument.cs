namespace SmaHo_C_IDE.Models.Project
{
    /// <summary>
    /// Vollständiger, von der Oberfläche unabhängiger Zustand eines Projekts und zugleich der Inhalt der Projektdatei.
    /// Alles, was zum Schaltplan gehört, muss hier stehen; auf diesem Stand bauen auch Undo/Redo und Compiler auf.
    /// Koordinaten in Zeicheneinheiten: 4 Einheiten = 1 mm (<c>DrawingGrid.UnitsPerMillimeter</c> in der IDE).
    /// </summary>
    public class ProjectDocument
    {
        /// <summary>
        /// Bei jeder Erweiterung des Formats erhöhen: Ältere Programmversionen lehnen die Datei dann ab,
        /// statt unbekannte Angaben beim Speichern stillschweigend zu verlieren.
        /// Version 2: Signal-Flaggen (<see cref="GateDocument.Signal"/>, Gatter ohne ID).
        /// Version 3: Namen der Ein-/Ausgänge (<see cref="IoNames"/>).
        /// Version 4: Teilungsstellen von Leitungen als Zwischenpunkte auf einer Geraden (<see cref="SegmentDocument.Points"/>).
        /// Version 5: Texte und Rahmen (<see cref="PageDocument.Texts"/>, <see cref="PageDocument.Frames"/>).
        /// Version 6: Lage und Umbruch des Rahmentitels, Titel mit mehreren Zeilen (<see cref="FrameDocument.TitlePosition"/>,
        /// <see cref="FrameDocument.WrapTitle"/>).
        /// Version 7: Schriftfarbe, Umriss und Fläche eines Textes (<see cref="TextDocument.Color"/>, <see cref="TextDocument.HasFrame"/>,
        /// <see cref="TextDocument.HasBackground"/>, <see cref="TextDocument.FrameColor"/>).
        /// Version 8: Benutzer-LEDs (<see cref="GateType.Led"/>).
        /// </summary>
        public const int CurrentFormatVersion = 8;

        public int FormatVersion { get; set; } = CurrentFormatVersion;
        public ProjectSettings Settings { get; set; } = new();

        /// <summary>Namen der Ein-/Ausgänge, auch nicht platzierter; Ports ohne Namen fehlen.</summary>
        public List<IoNameDocument> IoNames { get; set; } = [];

        public List<PageDocument> Pages { get; set; } = [];

        public static ProjectDocument CreateEmpty(ProjectSettings? settings = null) => new()
        {
            Settings = settings ?? new ProjectSettings(),
            Pages = [new PageDocument { Title = GetNewPageTitle(0) }]
        };

        /// <summary>Name einer neuen Seite. Namen müssen nicht eindeutig sein und taugen daher nicht als Verweis.</summary>
        public static string GetNewPageTitle(int existingPageCount) => $"Neue Zeichnung {existingPageCount + 1}";
    }

    /// <summary>
    /// Einstellungen, die im Projekt gespeichert werden. Dieselbe Klasse enthält die Vorgaben des Benutzers für neue
    /// Projekte; die Startwerte gelten, solange er nichts eingestellt hat.
    /// </summary>
    public record ProjectSettings
    {
        /// <summary>Standardraster in mm.</summary>
        public const double DefaultGridStepMillimeters = 2.5;

        public double GridStepMillimeters { get; set; } = DefaultGridStepMillimeters;
    }

    /// <summary>Name eines Ein-/Ausgangs. Er gehört zum Port (Art und ID), nicht zu einem Gatter.</summary>
    public record IoNameDocument
    {
        /// <summary>Nur <see cref="GateType.DIn"/>, <see cref="GateType.DOut"/>, <see cref="GateType.VIn"/> oder <see cref="GateType.VOut"/>.</summary>
        public GateType Type { get; init; }

        public int Id { get; init; }

        /// <summary>Höchstens <see cref="IoPort.MaxNameBytes"/> Byte in UTF-8.</summary>
        public string Name { get; init; } = string.Empty;
    }

    public class PageDocument
    {
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public List<GateDocument> Gates { get; set; } = [];
        public List<NetDocument> Nets { get; set; } = [];

        /// <summary>Rahmen in Zeichenreihenfolge, der letzte liegt vorn.</summary>
        public List<FrameDocument> Frames { get; set; } = [];

        /// <summary>Freie Texte in Zeichenreihenfolge.</summary>
        public List<TextDocument> Texts { get; set; } = [];
    }

    public class GateDocument
    {
        /// <summary>Nur innerhalb der Seite gültiger Verweis für Leitungen; unabhängig von der Controller-ID.</summary>
        public int Key { get; set; }

        public GateType Type { get; set; }

        /// <summary>ID auf dem Controller, eindeutig je ID-Pool (<c>IdManager</c> in der IDE). Fehlt nur bei Signal-Flaggen.</summary>
        public int? Id { get; set; }

        public double X { get; set; }
        public double Y { get; set; }

        /// <summary>Nur Verzögerungsglieder, in 100 ms.</summary>
        public ushort? Time1 { get; set; }

        /// <summary>Nur Verzögerungsglieder mit zweiter Zeit, in 100 ms.</summary>
        public ushort? Time2 { get; set; }

        /// <summary>
        /// Nur Signal-Flaggen: Name, der eine Quelle mit ihren Zielen auf beliebigen Seiten verbindet.
        /// Fehlt, solange noch kein Name vergeben ist.
        /// </summary>
        public string? Signal { get; set; }
    }

    public class NetDocument
    {
        public List<JunctionDocument> Junctions { get; set; } = [];
        public List<SegmentDocument> Segments { get; set; } = [];
    }

    public class JunctionDocument
    {
        /// <summary>Nur innerhalb des Netzes gültiger Verweis.</summary>
        public int Key { get; set; }

        public double X { get; set; }
        public double Y { get; set; }
    }

    public class SegmentDocument
    {
        public EndpointDocument From { get; set; } = new();
        public EndpointDocument To { get; set; } = new();

        /// <summary>
        /// Linienführung einschließlich Endpunkten; leer = automatisch verlegen. Ein Zwischenpunkt, an dem es gerade
        /// weitergeht, teilt das Stück in zwei getrennt verschiebbare.
        /// </summary>
        public List<PointDocument> Points { get; set; } = [];
    }

    /// <summary>Entweder ein Gatter-Pin (<see cref="Gate"/> und <see cref="Pin"/>) oder ein Verzweigungspunkt.</summary>
    public class EndpointDocument
    {
        public int? Gate { get; set; }

        /// <summary>Globaler Anschlussindex des Gatters: erst alle Eingänge, dann die Ausgänge.</summary>
        public int? Pin { get; set; }

        public int? Junction { get; set; }
    }

    public readonly record struct PointDocument(double X, double Y);
}
