namespace SmaHo_C_IDE.Protocol
{
    /// <summary>Ein Paket in beide Richtungen: <c>0x5A, Länge, Befehl, Daten</c>; die Länge zählt Befehl und Daten.</summary>
    public sealed class Packet
    {
        public const byte Sync = 0x5A;

        /// <summary>Größter Wert des Längenfelds, den die Firmware annimmt.</summary>
        public const int MaxLength = 149;

        /// <exception cref="ArgumentException">Zu viele Daten für ein Paket.</exception>
        public Packet(byte command, byte[] data)
        {
            if (1 + data.Length > MaxLength)
                throw new ArgumentException($"Ein Paket fasst höchstens {MaxLength - 1} Datenbytes, nicht {data.Length}.", nameof(data));

            Command = command;
            Data = data;
        }

        public byte Command { get; }

        public byte[] Data { get; }

        public bool Is(ControllerPacket kind) => Command == (byte)kind;

        public byte[] ToBytes() => [Sync, (byte)(1 + Data.Length), Command, .. Data];
    }
}
