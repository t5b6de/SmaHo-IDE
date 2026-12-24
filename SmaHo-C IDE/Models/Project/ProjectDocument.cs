using SmaHo_C_IDE.Helper;

namespace SmaHo_C_IDE.Models.Project
{
    /// <summary>
    /// Vollständiger, von der Oberfläche unabhängiger Zustand eines Projekts und zugleich der Inhalt der Projektdatei.
    /// Alles, was zum Schaltplan gehört, muss hier stehen; auf diesem Stand bauen auch Undo/Redo und Compiler auf.
    /// Koordinaten in Zeicheneinheiten (siehe <see cref="DrawingGrid.UnitsPerMillimeter"/>).
    /// </summary>
    public class ProjectDocument
    {
        /// <summary>
        /// Bei jeder Erweiterung des Formats erhöhen: Ältere Programmversionen lehnen die Datei dann ab,
        /// statt unbekannte Angaben beim Speichern stillschweigend zu verlieren.
        /// Version 2: Signal-Flaggen (<see cref="GateDocument.Signal"/>, Gatter ohne ID).
        /// </summary>
        public const int CurrentFormatVersion = 2;

        public int FormatVersion { get; set; } = CurrentFormatVersion;
        public ProjectSettings Settings { get; set; } = new();
        public List<PageDocument> Pages { get; set; } = [];

        public static ProjectDocument CreateEmpty(ProjectSettings? settings = null) => new()
        {
            Settings = settings ?? new ProjectSettings(),
            Pages = [new PageDocument { Title = GetNewPageTitle(0) }]
        };

        /// <summary>Name einer neuen Seite. Namen müssen nicht eindeutig sein und taugen daher nicht als Verweis.</summary>
        public static string GetNewPageTitle(int existingPageCount) => $"Neuer Schaltplan {existingPageCount + 1}";
    }

    /// <summary>Einstellungen, die im Projekt gespeichert werden. Die Startwerte gelten für neue Projekte.</summary>
    public class ProjectSettings
    {
        public double GridStepMillimeters { get; set; } = DrawingGrid.DefaultStepMillimeters;
    }

    public class PageDocument
    {
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public List<GateDocument> Gates { get; set; } = [];
        public List<NetDocument> Nets { get; set; } = [];
    }

    public class GateDocument
    {
        /// <summary>Nur innerhalb der Seite gültiger Verweis für Leitungen; unabhängig von der Controller-ID.</summary>
        public int Key { get; set; }

        public GateType Type { get; set; }

        /// <summary>ID auf dem Controller, eindeutig je ID-Pool (siehe <see cref="IdManager"/>). Fehlt nur bei Signal-Flaggen.</summary>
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

        /// <summary>Linienführung einschließlich Endpunkten; leer = automatisch verlegen.</summary>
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
