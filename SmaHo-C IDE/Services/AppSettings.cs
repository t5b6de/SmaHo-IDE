using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Printing;

namespace SmaHo_C_IDE.Services
{
    /// <summary>Aussehen des Programms. Die Namen stehen in der Einstellungsdatei, daher nicht umbenennen.</summary>
    public enum AppTheme
    {
        Light,
        Dark,

        /// <summary>Wie in Windows für Apps gewählt, auch wenn sich das während der Laufzeit ändert.</summary>
        System
    }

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

    /// <summary>Umfang der Ausgabe. Die Namen stehen in der Einstellungsdatei, daher nicht umbenennen.</summary>
    public enum PrintScope
    {
        CurrentPage,
        AllPages,
        SelectedPages
    }

    /// <summary>
    /// Zuletzt beim Drucken oder PDF-Export gewählte Optionen. Sie ändern sich durch den Druckdialog, nicht über den
    /// Einstellungsdialog.
    /// </summary>
    public sealed record PrintSettings
    {
        public PrintScope Scope { get; init; } = PrintScope.CurrentPage;
        public PaperFormat Paper { get; init; } = PaperFormat.A4;
        public bool IsLandscape { get; init; } = true;

        /// <summary>n im Maßstab 1:n; null = auf eine Seite einpassen.</summary>
        public double? FixedScaleDenominator { get; init; }

        public bool ShowTitleBlock { get; init; } = true;

        /// <summary>null = Standarddrucker.</summary>
        public string? PrinterName { get; init; }

        internal bool IsValid => FixedScaleDenominator is not { } denominator || SheetLayout.ScaleDenominators.Contains(denominator);
    }

    /// <summary>
    /// Farbliste für Gatterkörper. Jede Farbe ist ein Farbton; seine Helligkeit legt das Farbschema fest.
    /// Die Namen stehen in der Einstellungsdatei, daher nicht umbenennen.
    /// </summary>
    public enum GateColor
    {
        Yellow,
        Orange,
        Red,
        Pink,
        Purple,
        Blue,
        Turquoise,
        Green,
        Gray
    }

    /// <summary>Farben der Gatter auf dem Bildschirm. Druck und PDF behalten die Standardfarben.</summary>
    public sealed record GateColorSettings
    {
        /// <summary>Grundfunktionen, Flipflops und physische Ein-/Ausgänge.</summary>
        public GateColor Standard { get; init; } = GateColor.Yellow;

        public GateColor Delay { get; init; } = GateColor.Blue;
        public GateColor Mds { get; init; } = GateColor.Green;
        public GateColor VirtualIo { get; init; } = GateColor.Purple;
    }

    /// <summary>Automatische Sicherung des offenen Projekts.</summary>
    public sealed record BackupSettings
    {
        public const int MinIntervalMinutes = 1;
        public const int MaxIntervalMinutes = 120;

        public bool IsEnabled { get; init; } = true;
        public int IntervalMinutes { get; init; } = 5;

        internal bool IsValid => IntervalMinutes is >= MinIntervalMinutes and <= MaxIntervalMinutes;
    }

    /// <summary>Netzwerkmodul der Steuerung. Verbunden wird nur auf einen Befehl des Benutzers, nie beim Programmstart.</summary>
    public sealed record ControllerSettings
    {
        public const int MinPort = 1;
        public const int MaxPort = 65535;

        /// <summary>IP-Adresse oder Name; leer = noch nicht eingetragen.</summary>
        public string Address { get; init; } = string.Empty;

        public int Port { get; init; } = 8234;

        internal bool IsValid => Address != null && IsValidAddress(Address) && Port is >= MinPort and <= MaxPort;

        internal static bool IsValidAddress(string address) => address.Length == 0 || Uri.CheckHostName(address) != UriHostNameType.Unknown;
    }

    /// <summary>
    /// Programmeinstellungen eines Benutzers, unabhängig von Projekten. Die Startwerte sind die Standardwerte;
    /// sie gelten auch für Angaben, die in einer älteren Einstellungsdatei noch fehlen.
    /// </summary>
    public sealed record AppSettings
    {
        /// <summary>Hell, dunkel oder wie Windows. Druck und PDF sind immer hell.</summary>
        public AppTheme Theme { get; init; } = AppTheme.Light;

        public GridDisplaySettings GridDisplay { get; init; } = new();

        public GateColorSettings GateColors { get; init; } = new();

        public GatePaletteSettings GatePalette { get; init; } = new();

        public PrintSettings Print { get; init; } = new();

        public BackupSettings Backup { get; init; } = new();

        public ControllerSettings Controller { get; init; } = new();

        /// <summary>Vorgaben für neue Projekte.</summary>
        public ProjectSettings NewProject { get; init; } = new();
    }
}
