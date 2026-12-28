using System.Runtime.CompilerServices;
using System.Windows;

namespace SmaHo_C_IDE.Views.Coloring
{
    /// <summary>
    /// Schlüssel für das dunkle Aussehen der Standardelemente (Schaltflächen, Menüs, Tabellen usw.). Es gibt sie nur im dunklen
    /// Design: Im hellen und bei einem Kontrastdesign von Windows zeichnet WPF diese Elemente unverändert selbst. Deshalb nur in
    /// <c>DarkControls.xaml</c> verwenden; alles andere nimmt <see cref="SchemeColors"/>.
    /// </summary>
    public static class ControlKeys
    {
        /// <summary>
        /// Stil jedes Fensters: <c>Style="{DynamicResource {x:Static coloring:ControlKeys.WindowStyle}}"</c>. WPF wendet einen Stil
        /// ohne Schlüssel nicht auf abgeleitete Klassen an, und jedes Fenster ist eine.
        /// </summary>
        public static ResourceKey WindowStyle { get; } = CreateKey();

        /// <summary>
        /// Vorlage der Zeilen einer Tabelle (<c>ListView</c> mit <c>GridView</c>), in <c>ItemContainerStyle</c> per Trigger auf
        /// <see cref="WindowFrame.IsDarkProperty"/> zu setzen. Nicht als einfacher Setter: Ohne Wert bekämen die Zeilen im hellen
        /// Design ihre Vorlage zu spät, und Enter fände das nächste Eingabefeld nicht.
        /// </summary>
        public static ResourceKey TableRowTemplate { get; } = CreateKey();

        /// <summary>
        /// Vorlage der Zeilen eines <c>ListBox</c>. Nur bei eigenem <c>ItemContainerStyle</c> einzutragen, wie <see cref="TableRowTemplate"/>.
        /// </summary>
        public static ResourceKey ListRowTemplate { get; } = CreateKey();

        // ---- Fenster und Texte ----

        public static ResourceKey WindowBackground { get; } = CreateKey();
        public static ResourceKey Text { get; } = CreateKey();
        public static ResourceKey DisabledText { get; } = CreateKey();

        // ---- Schaltflächen, Auswahllisten, Reiter und Tabellenköpfe ----

        public static ResourceKey ButtonBackground { get; } = CreateKey();
        public static ResourceKey ButtonBorder { get; } = CreateKey();
        public static ResourceKey HoverBackground { get; } = CreateKey();
        public static ResourceKey PressedBackground { get; } = CreateKey();
        public static ResourceKey CheckedBackground { get; } = CreateKey();

        /// <summary>Rand unter der Maus, gedrückt, eingeschaltet und der Schaltfläche, die Enter auslöst.</summary>
        public static ResourceKey ActiveBorder { get; } = CreateKey();

        public static ResourceKey DisabledBackground { get; } = CreateKey();
        public static ResourceKey DisabledBorder { get; } = CreateKey();

        // ---- Eingabefelder, Listen, Kästchen ----

        public static ResourceKey InputBackground { get; } = CreateKey();
        public static ResourceKey InputBorder { get; } = CreateKey();

        // ---- Gliederung: Gruppenrahmen, Tabellenköpfe, Trennlinien ----

        public static ResourceKey GroupBorder { get; } = CreateKey();

        // ---- Menüs und Tooltips ----

        public static ResourceKey MenuBarBackground { get; } = CreateKey();
        public static ResourceKey PopupBackground { get; } = CreateKey();
        public static ResourceKey PopupBorder { get; } = CreateKey();

        // ---- Bildlaufleisten ----

        public static ResourceKey ScrollTrack { get; } = CreateKey();
        public static ResourceKey ScrollThumb { get; } = CreateKey();
        public static ResourceKey ScrollThumbHover { get; } = CreateKey();
        public static ResourceKey ScrollThumbPressed { get; } = CreateKey();
        public static ResourceKey ScrollArrow { get; } = CreateKey();

        // ---- Fortschritt ----

        public static ResourceKey ProgressIndicator { get; } = CreateKey();

        private static ResourceKey CreateKey([CallerMemberName] string name = "") => new ComponentResourceKey(typeof(ControlKeys), name);
    }
}
