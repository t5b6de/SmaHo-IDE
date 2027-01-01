namespace SmaHo_C_IDE.Protocol
{
    /// <summary>
    /// Ein Paket in beide Richtungen: <c>0x5A, Länge, Befehl, Daten, CRC-16</c>. Die Länge zählt alles nach ihr, auch die
    /// CRC-16. Diese gehört zur Übertragung und steht nicht in <see cref="Data"/>.
    /// </summary>
    public sealed class Packet
    {
        public const byte Sync = 0x5A;

        public const int CrcSize = 2;

        /// <summary>Kleinster Wert des Längenfelds: Befehl ohne Daten.</summary>
        public const int MinLength = 1 + CrcSize;

        /// <summary>Größter Wert des Längenfelds, den die Firmware annimmt und sendet.</summary>
        public const int MaxLength = MinLength + MaxDataSize;

        /// <summary>Seitennummer, 128 Byte und CRC-8 beim Lesen und Schreiben des EEPROM.</summary>
        public const int MaxDataSize = 131;

        /// <exception cref="ArgumentException">Zu viele Daten für ein Paket.</exception>
        public Packet(byte command, byte[] data)
        {
            if (data.Length > MaxDataSize)
                throw new ArgumentException($"Ein Paket fasst höchstens {MaxDataSize} Datenbytes, nicht {data.Length}.", nameof(data));

            Command = command;
            Data = data;
        }

        public byte Command { get; }

        public byte[] Data { get; }

        public bool Is(ControllerPacket kind) => Command == (byte)kind;

        public byte[] ToBytes()
        {
            byte[] content = [(byte)(MinLength + Data.Length), Command, .. Data];
            ushort crc = Crc16.Compute(content);
            return [Sync, .. content, (byte)(crc >> 8), (byte)crc];
        }
    }
}
