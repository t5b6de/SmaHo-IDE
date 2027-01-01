namespace SmaHo_C_IDE.Protocol
{
    public enum ControllerError
    {
        /// <summary>Keine Verbindung zustande gekommen.</summary>
        Unreachable,

        /// <summary>Verbunden, aber alle Versuche blieben ohne vollständige Antwort.</summary>
        NoAnswer,

        /// <summary>Die Verbindung ist während der Arbeit abgebrochen.</summary>
        ConnectionLost,

        /// <summary>Die Daten kamen bei jedem Versuch mit falscher Prüfsumme an.</summary>
        WrongChecksum,

        /// <summary>Die Steuerung lehnt den Befehl ab.</summary>
        Rejected,

        /// <summary>Im EEPROM steht nach dem Schreiben bei jedem Versuch etwas anderes.</summary>
        WriteFailed
    }

    /// <summary>Fehler im Umgang mit der Steuerung. Die Meldung ist für den Benutzer bestimmt.</summary>
    public sealed class ControllerException(ControllerError error, string message, Exception? inner = null) : Exception(message, inner)
    {
        public ControllerError Error { get; } = error;
    }
}
