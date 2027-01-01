namespace SmaHo_C_IDE.Protocol
{
    /// <summary>
    /// Befehle, die diese Bibliothek sendet. Hier stehen bewusst nur lesende; alles, was die Steuerung verändert, kommt erst
    /// mit dem Übertragen dazu.
    /// </summary>
    public enum HostCommand : byte
    {
        Ping = 0x01,
        InfoRequest = 0x05,
        ReadEeprom = 0x0A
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
        InvalidParameter = (byte)'P',

        /// <summary>Kommt auch von sich aus, wenn ein Expander ausfällt.</summary>
        ExpanderFailure = (byte)'F',

        /// <summary>Kommt von sich aus nach jedem Neustart, nie als Antwort.</summary>
        Restarted = (byte)'R'
    }
}
