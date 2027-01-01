namespace SmaHo_C_IDE.Protocol
{
    /// <summary>
    /// Befehle, die diese Bibliothek sendet: Lesen und Übertragen der Konfiguration. Schaltende Befehle (<c>OUT</c>,
    /// <c>VINP_SET</c>, <c>LED_CTR</c>) fehlen bewusst.
    /// </summary>
    public enum HostCommand : byte
    {
        Ping = 0x01,
        InfoRequest = 0x05,
        ReadEeprom = 0x0A,

        /// <summary>Beendet den Programmiermodus und startet die Logik neu. Nicht wiederholbar.</summary>
        Commit = 0x0F,

        /// <summary>Nur im Programmiermodus.</summary>
        WriteEeprom = 0xBA,

        /// <summary>Nicht wiederholbar: Im Programmiermodus wird der Befehl abgelehnt.</summary>
        EnterConfigMode = 0xCC
    }

    /// <summary>Pakete der Steuerung, als Antwort oder von sich aus.</summary>
    public enum ControllerPacket : byte
    {
        InputChanged = 0x03,
        SmartMeterData = 0x53,
        OutputChanged = 0xA2,
        ExpanderState = 0xA4,
        InfoResult = 0xA5,
        EepromData = 0xAA,
        VirtualOutputChanged = 0xB2,
        VirtualIoState = 0xB4,
        Text = 0xFE,
        Status = 0xFF
    }

    /// <summary>Inhalt von <see cref="ControllerPacket.Status"/>.</summary>
    public enum StatusCode : byte
    {
        Ok = (byte)'G',

        /// <summary>Unbekannt oder im Programmiermodus nicht erlaubt.</summary>
        InvalidCommand = (byte)'I',

        MissingData = (byte)'M',
        /// <summary>Bei den hier benutzten Befehlen nur: CRC-8 der Seite falsch. Beschädigte Pakete beantwortet die Firmware gar nicht.</summary>
        InvalidParameter = (byte)'P',

        /// <summary>Kommt auch von sich aus, wenn ein Expander ausfällt.</summary>
        ExpanderFailure = (byte)'F',

        /// <summary>Kommt von sich aus nach jedem Neustart und zu Beginn der Antwort auf <see cref="HostCommand.Commit"/>.</summary>
        Restarted = (byte)'R'
    }
}
