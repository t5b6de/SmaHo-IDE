namespace SmaHo_C_IDE.Protocol
{
    /// <summary>
    /// Findet Pakete im Datenstrom der Steuerung. Die Stücke dürfen beliebig geteilt sein. Es gibt kein Escaping und keine
    /// Prüfsumme über das Paket: Nach verlorenen Bytes kann ein 0x5A in den Daten wie ein Anfang aussehen. Ein unmöglicher
    /// Anfang wird daher übersprungen und gleich dahinter weitergesucht.
    /// </summary>
    public sealed class PacketParser
    {
        private readonly List<byte> _buffer = [];

        public IReadOnlyList<Packet> Push(ReadOnlySpan<byte> bytes)
        {
            _buffer.AddRange(bytes);
            var packets = new List<Packet>();
            int start = 0;
            while (true)
            {
                while (start < _buffer.Count && _buffer[start] != Packet.Sync)
                    start++;

                int available = _buffer.Count - start;
                if (available < 2)
                    break;

                int length = _buffer[start + 1];
                if (length is < 1 or > Packet.MaxLength || (available > 2 && !IsPlausible(_buffer[start + 2], length)))
                {
                    start++;
                    continue;
                }

                if (available < 2 + length)
                    break;

                packets.Add(new Packet(_buffer[start + 2], _buffer.GetRange(start + 3, length - 1).ToArray()));
                start += 2 + length;
            }

            _buffer.RemoveRange(0, start);
            return packets;
        }

        /// <summary>Verwirft ein angefangenes Paket, dessen Rest nicht mehr kommt.</summary>
        public void Reset() => _buffer.Clear();

        /// <summary>Pakete mit fester Länge. Unbekannte Befehle sind erlaubt, neuere Firmware darf mehr senden.</summary>
        private static bool IsPlausible(byte command, int length) => (ControllerPacket)command switch
        {
            ControllerPacket.Status => length == 2,
            ControllerPacket.InputChanged or ControllerPacket.OutputChanged or ControllerPacket.VirtualOutputChanged => length == 3,
            ControllerPacket.ExpanderState or ControllerPacket.InfoResult => length == 5,
            ControllerPacket.EepromData => length == 1 + 2 + ControllerConnection.PageSize + 1,
            _ => true
        };
    }
}
