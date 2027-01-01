namespace SmaHo_C_IDE.Protocol
{
    /// <summary>Versionen von Hardware und Firmware laut <c>INFO_RES</c>.</summary>
    public sealed record ControllerInfo(Version Hardware, Version Firmware)
    {
        /// <summary>
        /// Älteste Firmware mit CRC-16 in jedem Paket. Frühe Stände von 2.3 melden dieselbe Nummer, haben sie aber noch nicht;
        /// die erkennt nur <see cref="ControllerConnection.PingAsync"/>. Zum Aufbau des EEPROM sagt diese Version nichts.
        /// </summary>
        public static Version MinFirmware { get; } = new(2, 3);

        /// <summary>Was bei zu alter Firmware zu tun ist, für Meldungen.</summary>
        public const string FirmwareHint =
            "Zum Lesen und Übertragen ist der aktuelle Stand der Firmware 2.3 nötig; frühe Stände von 2.3 genügen nicht, obwohl sie dieselbe " +
            "Nummer melden. Bitte die Firmware der Steuerung aktualisieren.";
    }

    /// <param name="IsFormatRejected">
    /// Die Firmware erwartet ein anderes Format des EEPROM (<c>EEP FMT ERR</c>): Die Logik läuft leer, alle Ausgänge sind aus.
    /// </param>
    public sealed record CommitResult(ControllerInfo Info, bool IsFormatRejected);
}
