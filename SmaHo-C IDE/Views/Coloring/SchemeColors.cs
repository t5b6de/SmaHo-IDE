using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;
using System.Runtime.CompilerServices;
using System.Windows;

namespace SmaHo_C_IDE.Views.Coloring
{
    /// <summary>
    /// Schlüssel aller Farben, benannt nach ihrer Bedeutung. Die Farbwerte stehen nur in <c>LightScheme.xaml</c>,
    /// <c>DarkScheme.xaml</c> und <c>PrintScheme.xaml</c>. In XAML als <c>{DynamicResource {x:Static coloring:SchemeColors.X}}</c> verwenden, im Code über
    /// <see cref="SchemeBrushes"/>; nur dann folgt ein Element einem anderen Schema.
    /// </summary>
    public static class SchemeColors
    {
        // ---- Zeichenfläche ----

        /// <summary>Hintergrund der Zeichenfläche.</summary>
        public static ResourceKey DrawingArea { get; } = CreateKey();

        /// <summary>Raster als Linien.</summary>
        public static ResourceKey GridLine { get; } = CreateKey();

        /// <summary>Raster als Punkte; kräftiger als die Linien, weil ein Punkt viel weniger Fläche bedeckt.</summary>
        public static ResourceKey GridDot { get; } = CreateKey();

        // ---- Auswahl und Bedienhilfen auf der Zeichenfläche ----

        /// <summary>Umriss ausgewählter Elemente, Auswahlrahmen, Teilungsstellen und Einfügestelle eines Reiters.</summary>
        public static ResourceKey SelectionOutline { get; } = CreateKey();

        /// <summary>Hinterlegung ausgewählter Elemente; deckend, damit sich überlappende Leitungen nicht dunkler färben.</summary>
        public static ResourceKey SelectionHalo { get; } = CreateKey();

        /// <summary>Fläche des Auswahlrahmens.</summary>
        public static ResourceKey SelectionBand { get; } = CreateKey();

        /// <summary>Fläche der Griffe eines Rahmens.</summary>
        public static ResourceKey FrameHandle { get; } = CreateKey();

        /// <summary>Was ein Klick oder Ziehen gerade bewirkt: neue Leitung, Fangpunkt, erfasste Leitung.</summary>
        public static ResourceKey ActionPreview { get; } = CreateKey();

        /// <summary>Wie ActionPreview, aber an dieser Stelle nicht möglich.</summary>
        public static ResourceKey ActionRefused { get; } = CreateKey();

        /// <summary>Leitung, die ein Klick löschen würde.</summary>
        public static ResourceKey DeletionPreview { get; } = CreateKey();

        // ---- Leitungen ----

        /// <summary>Leitung mit Quelle.</summary>
        public static ResourceKey WireDriven { get; } = CreateKey();

        /// <summary>Leitung ohne Quelle.</summary>
        public static ResourceKey WireUndriven { get; } = CreateKey();

        /// <summary>Leitung in einer Rückkopplung ohne Speicherglied, auch als Vorschau.</summary>
        public static ResourceKey WireFeedback { get; } = CreateKey();

        // ---- Gatter ----

        /// <summary>Umriss und Anschlüsse.</summary>
        public static ResourceKey GateOutline { get; } = CreateKey();

        /// <summary>Linien des Symbols im Gatterkörper.</summary>
        public static ResourceKey GateSymbolLine { get; } = CreateKey();

        /// <summary>Fläche des Negationskreises.</summary>
        public static ResourceKey GateSymbolFill { get; } = CreateKey();

        /// <summary>Beschriftung im Gatterkörper.</summary>
        public static ResourceKey GateText { get; } = CreateKey();

        /// <summary>ID oder Port unter dem Gatter, liegt auf der Zeichenfläche.</summary>
        public static ResourceKey GateLabel { get; } = CreateKey();

        /// <summary>Körper der Grundfunktionen, Flipflops und physischen Ein-/Ausgänge.</summary>
        public static ResourceKey GateBodyStandard { get; } = CreateKey();

        /// <summary>Körper der Zeitfunktionen.</summary>
        public static ResourceKey GateBodyDelay { get; } = CreateKey();

        /// <summary>Körper des Modus-Schalters.</summary>
        public static ResourceKey GateBodyMds { get; } = CreateKey();

        /// <summary>Körper der virtuellen Ein-/Ausgänge.</summary>
        public static ResourceKey GateBodyVirtualIo { get; } = CreateKey();

        // ---- Farbliste für Gatterkörper (Einstellungen) ----

        /// <summary>Gelb.</summary>
        public static ResourceKey GateColorYellow { get; } = CreateKey();

        /// <summary>Orange.</summary>
        public static ResourceKey GateColorOrange { get; } = CreateKey();

        /// <summary>Rot.</summary>
        public static ResourceKey GateColorRed { get; } = CreateKey();

        /// <summary>Rosa.</summary>
        public static ResourceKey GateColorPink { get; } = CreateKey();

        /// <summary>Lila.</summary>
        public static ResourceKey GateColorPurple { get; } = CreateKey();

        /// <summary>Blau.</summary>
        public static ResourceKey GateColorBlue { get; } = CreateKey();

        /// <summary>Türkis.</summary>
        public static ResourceKey GateColorTurquoise { get; } = CreateKey();

        /// <summary>Grün.</summary>
        public static ResourceKey GateColorGreen { get; } = CreateKey();

        /// <summary>Grau.</summary>
        public static ResourceKey GateColorGray { get; } = CreateKey();

        // ---- Signal-Flaggen ----

        /// <summary>Fläche.</summary>
        public static ResourceKey SignalFlagBody { get; } = CreateKey();

        /// <summary>Fläche, wenn Name oder Gegenstelle fehlt.</summary>
        public static ResourceKey SignalFlagWarningBody { get; } = CreateKey();

        /// <summary>Umriss, wenn Name oder Gegenstelle fehlt.</summary>
        public static ResourceKey SignalFlagWarningOutline { get; } = CreateKey();

        /// <summary>Anklickbarer Name der Zeichnung mit der Gegenstelle.</summary>
        public static ResourceKey SignalFlagLink { get; } = CreateKey();

        /// <summary>Hinweis ohne Gegenstelle.</summary>
        public static ResourceKey SignalFlagNoLink { get; } = CreateKey();

        /// <summary>Hinweis, wenn Name oder Gegenstelle fehlt.</summary>
        public static ResourceKey SignalFlagWarningText { get; } = CreateKey();

        // ---- Texte und Rahmen ----

        /// <summary>Freie Texte ohne eigene Farbe und Titel der Rahmen.</summary>
        public static ResourceKey AnnotationText { get; } = CreateKey();

        /// <summary>Blauer Text.</summary>
        public static ResourceKey AnnotationTextBlue { get; } = CreateKey();

        /// <summary>Grüner Text.</summary>
        public static ResourceKey AnnotationTextGreen { get; } = CreateKey();

        /// <summary>Oranger Text.</summary>
        public static ResourceKey AnnotationTextOrange { get; } = CreateKey();

        /// <summary>Roter Text.</summary>
        public static ResourceKey AnnotationTextRed { get; } = CreateKey();

        /// <summary>Lila Text.</summary>
        public static ResourceKey AnnotationTextPurple { get; } = CreateKey();

        /// <summary>Grauer Rahmen: Umriss.</summary>
        public static ResourceKey FrameGrayOutline { get; } = CreateKey();

        /// <summary>Grauer Rahmen: Fläche, durchscheinend für Raster und innere Rahmen.</summary>
        public static ResourceKey FrameGrayFill { get; } = CreateKey();

        /// <summary>Grauer Rahmen: Hinterlegung des Titels.</summary>
        public static ResourceKey FrameGrayTitle { get; } = CreateKey();

        /// <summary>Blauer Rahmen: Umriss.</summary>
        public static ResourceKey FrameBlueOutline { get; } = CreateKey();

        /// <summary>Blauer Rahmen: Fläche, durchscheinend für Raster und innere Rahmen.</summary>
        public static ResourceKey FrameBlueFill { get; } = CreateKey();

        /// <summary>Blauer Rahmen: Hinterlegung des Titels.</summary>
        public static ResourceKey FrameBlueTitle { get; } = CreateKey();

        /// <summary>Grüner Rahmen: Umriss.</summary>
        public static ResourceKey FrameGreenOutline { get; } = CreateKey();

        /// <summary>Grüner Rahmen: Fläche, durchscheinend für Raster und innere Rahmen.</summary>
        public static ResourceKey FrameGreenFill { get; } = CreateKey();

        /// <summary>Grüner Rahmen: Hinterlegung des Titels.</summary>
        public static ResourceKey FrameGreenTitle { get; } = CreateKey();

        /// <summary>Gelber Rahmen: Umriss.</summary>
        public static ResourceKey FrameYellowOutline { get; } = CreateKey();

        /// <summary>Gelber Rahmen: Fläche, durchscheinend für Raster und innere Rahmen.</summary>
        public static ResourceKey FrameYellowFill { get; } = CreateKey();

        /// <summary>Gelber Rahmen: Hinterlegung des Titels.</summary>
        public static ResourceKey FrameYellowTitle { get; } = CreateKey();

        /// <summary>Roter Rahmen: Umriss.</summary>
        public static ResourceKey FrameRedOutline { get; } = CreateKey();

        /// <summary>Roter Rahmen: Fläche, durchscheinend für Raster und innere Rahmen.</summary>
        public static ResourceKey FrameRedFill { get; } = CreateKey();

        /// <summary>Roter Rahmen: Hinterlegung des Titels.</summary>
        public static ResourceKey FrameRedTitle { get; } = CreateKey();

        // ---- Symbole in Werkzeugleiste und Gatter-Leiste ----

        /// <summary>Linien und Schrift.</summary>
        public static ResourceKey IconLine { get; } = CreateKey();

        /// <summary>Fläche des Negationskreises.</summary>
        public static ResourceKey IconFill { get; } = CreateKey();

        /// <summary>Gatterkörper.</summary>
        public static ResourceKey IconGateBody { get; } = CreateKey();

        /// <summary>Leitung.</summary>
        public static ResourceKey IconWire { get; } = CreateKey();

        /// <summary>Kreuz des Löschwerkzeugs.</summary>
        public static ResourceKey IconDelete { get; } = CreateKey();

        // ---- Leisten und Listen ----

        /// <summary>Werkzeugleiste.</summary>
        public static ResourceKey ToolbarBackground { get; } = CreateKey();

        /// <summary>Statusleiste.</summary>
        public static ResourceKey StatusBarBackground { get; } = CreateKey();

        /// <summary>Inhalt der Gatter-Leiste und der Schaltplanprüfung.</summary>
        public static ResourceKey PanelBackground { get; } = CreateKey();

        /// <summary>Trennlinien der Statusleiste und der Schaltplanprüfung.</summary>
        public static ResourceKey PanelBorder { get; } = CreateKey();

        /// <summary>Streifen zum Ändern der Größe einer Leiste.</summary>
        public static ResourceKey Splitter { get; } = CreateKey();

        /// <summary>Aufklappbare Kopfzeile.</summary>
        public static ResourceKey HeaderBackground { get; } = CreateKey();

        /// <summary>Aufklappbare Kopfzeile unter der Maus.</summary>
        public static ResourceKey HeaderHover { get; } = CreateKey();

        /// <summary>Pfeil zum Auf- und Zuklappen.</summary>
        public static ResourceKey ExpanderArrow { get; } = CreateKey();

        /// <summary>Eintrag der Gatter-Leiste unter der Maus.</summary>
        public static ResourceKey PaletteHover { get; } = CreateKey();

        /// <summary>Eintrag der Gatter-Leiste, der gerade platziert wird.</summary>
        public static ResourceKey PaletteActive { get; } = CreateKey();

        /// <summary>Rahmen um das Element mit dem Tastaturfokus.</summary>
        public static ResourceKey FocusOutline { get; } = CreateKey();

        // ---- Texte und Meldungen der Oberfläche ----

        /// <summary>Haupttext der Statusleiste und der Gatter-Leiste.</summary>
        public static ResourceKey BarText { get; } = CreateKey();

        /// <summary>Erläuterungen, Hinweise und Nebenangaben.</summary>
        public static ResourceKey SecondaryText { get; } = CreateKey();

        /// <summary>Anklickbare Fundstelle.</summary>
        public static ResourceKey Link { get; } = CreateKey();

        /// <summary>Fehler und überschrittene Grenzen.</summary>
        public static ResourceKey ErrorText { get; } = CreateKey();

        /// <summary>Warnungen und veraltete Ergebnisse.</summary>
        public static ResourceKey WarningText { get; } = CreateKey();

        /// <summary>Prüfung ohne Befund.</summary>
        public static ResourceKey SuccessText { get; } = CreateKey();

        /// <summary>Hinweis auf einen bereits belegten Port.</summary>
        public static ResourceKey PortOccupiedText { get; } = CreateKey();

        /// <summary>Rahmen eines Eingabefelds mit ungültigem Inhalt.</summary>
        public static ResourceKey InvalidInputOutline { get; } = CreateKey();

        /// <summary>Tabellenzeile mit ungültigem Inhalt.</summary>
        public static ResourceKey InvalidRowBackground { get; } = CreateKey();

        // ---- Druckdialog ----

        /// <summary>Fläche hinter dem Blatt der Vorschau.</summary>
        public static ResourceKey PrintPreviewBackground { get; } = CreateKey();

        /// <summary>Rand dieser Fläche.</summary>
        public static ResourceKey PrintPreviewBorder { get; } = CreateKey();

        // ---- Nur Druck und PDF (PrintScheme.xaml) ----

        /// <summary>Blatt in der Vorschau; die Ausgabe selbst enthält es nicht.</summary>
        public static ResourceKey PrintPaper { get; } = CreateKey();

        /// <summary>Linien des Schriftfelds.</summary>
        public static ResourceKey PrintTitleBlockLine { get; } = CreateKey();

        /// <summary>Beschriftungen im Schriftfeld.</summary>
        public static ResourceKey PrintTitleBlockLabel { get; } = CreateKey();

        /// <summary>Werte im Schriftfeld.</summary>
        public static ResourceKey PrintTitleBlockValue { get; } = CreateKey();

        /// <summary>Schriftfarbe eines freien Textes.</summary>
        public static ResourceKey GetText(TextColor color) => color switch
        {
            TextColor.Blue => AnnotationTextBlue,
            TextColor.Green => AnnotationTextGreen,
            TextColor.Orange => AnnotationTextOrange,
            TextColor.Red => AnnotationTextRed,
            TextColor.Purple => AnnotationTextPurple,
            _ => AnnotationText
        };

        /// <summary>Umriss, Fläche und Titel eines Rahmens.</summary>
        public static (ResourceKey Outline, ResourceKey Fill, ResourceKey Title) GetFrame(FrameColor color) => color switch
        {
            FrameColor.Blue => (FrameBlueOutline, FrameBlueFill, FrameBlueTitle),
            FrameColor.Green => (FrameGreenOutline, FrameGreenFill, FrameGreenTitle),
            FrameColor.Yellow => (FrameYellowOutline, FrameYellowFill, FrameYellowTitle),
            FrameColor.Red => (FrameRedOutline, FrameRedFill, FrameRedTitle),
            _ => (FrameGrayOutline, FrameGrayFill, FrameGrayTitle)
        };

        /// <summary>Körperfarbe eines Eintrags der Farbliste.</summary>
        public static ResourceKey GetGate(GateColor color) => color switch
        {
            GateColor.Yellow => GateColorYellow,
            GateColor.Orange => GateColorOrange,
            GateColor.Red => GateColorRed,
            GateColor.Pink => GateColorPink,
            GateColor.Purple => GateColorPurple,
            GateColor.Blue => GateColorBlue,
            GateColor.Turquoise => GateColorTurquoise,
            GateColor.Green => GateColorGreen,
            GateColor.Gray => GateColorGray,
            _ => throw new ArgumentOutOfRangeException(nameof(color), color, null)
        };

        private static ResourceKey CreateKey([CallerMemberName] string name = "") => new ComponentResourceKey(typeof(SchemeColors), name);
    }
}
