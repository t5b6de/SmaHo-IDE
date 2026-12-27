using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.Services
{
    public enum GridDisplayStyle
    {
        Dots,
        Lines
    }

    /// <summary>Darstellung des Rasters. Das Rastermaß selbst gehört zum Projekt (<see cref="ProjectSettings"/>).</summary>
    public sealed record GridDisplaySettings
    {
        public bool IsVisible { get; init; } = true;
        public GridDisplayStyle Style { get; init; } = GridDisplayStyle.Dots;
    }

    /// <summary>Anzeige der Gatter-Leiste. Sie ändert sich durch ihre Bedienung, nicht über den Einstellungsdialog.</summary>
    public sealed record GatePaletteSettings
    {
        public const double MinWidth = 120;
        public const double MaxWidth = 600;

        public bool IsVisible { get; init; } = true;
        public double Width { get; init; } = 285;
        public GatePaletteGroups ExpandedGroups { get; init; } = GatePaletteGroups.All;

        internal bool IsValid => Width is >= MinWidth and <= MaxWidth && (ExpandedGroups & ~GatePaletteGroups.All) == 0;
    }

    /// <summary>
    /// Programmeinstellungen eines Benutzers, unabhängig von Projekten. Die Startwerte sind die Standardwerte;
    /// sie gelten auch für Angaben, die in einer älteren Einstellungsdatei noch fehlen.
    /// </summary>
    public sealed record AppSettings
    {
        public GridDisplaySettings GridDisplay { get; init; } = new();

        public GatePaletteSettings GatePalette { get; init; } = new();

        /// <summary>Vorgaben für neue Projekte.</summary>
        public ProjectSettings NewProject { get; init; } = new();
    }
}
