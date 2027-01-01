using System.Runtime.InteropServices;

namespace SmaHo_C_IDE.Protocol
{
    /// <summary>
    /// Findet Pakete im Datenstrom der Steuerung. Die Stücke dürfen beliebig geteilt sein. Es gibt kein Escaping: Nach
    /// verlorenen Bytes kann ein 0x5A in Länge, Daten oder CRC wie ein Anfang aussehen. Nach einem ungültigen Paket wird
    /// daher ab dem Längenbyte weitergesucht. Was ein Befehl an Daten haben muss, prüft erst der Empfänger.
    /// </summary>
    public sealed class PacketParser
    {
        /// <summary>
        /// <c>ST G</c> der Firmware bis 2.2 und früher Stände von 2.3, ohne CRC. Im neuen Format ist die Länge 2 ungültig.
        /// </summary>
        private static ReadOnlySpan<byte> LegacyOk => [Packet.Sync, 0x02, (byte)ControllerPacket.Status, (byte)StatusCode.Ok];

        private readonly List<byte> _buffer = [];
        private volatile int _legacyOkCount;

        /// <summary>Es liegt ein angefangenes Paket vor. Kommt nichts mehr nach, ist <see cref="Flush"/> nötig.</summary>
        public bool HasPendingBytes => _buffer.Count > 0;

        /// <summary>So oft kam außerhalb gültiger Pakete ein OK im alten Format vor. Auch aus einem anderen Thread lesbar.</summary>
        public int LegacyOkCount => _legacyOkCount;

        public IReadOnlyList<Packet> Push(ReadOnlySpan<byte> bytes)
        {
            _buffer.AddRange(bytes);
            return Scan(isComplete: false);
        }

        /// <summary>
        /// Nach einer Empfangspause: Angefangene Pakete sind abgerissen oder waren keine. Liefert, was hinter ihnen vollständig
        /// angekommen ist, und verwirft den Rest.
        /// </summary>
        public IReadOnlyList<Packet> Flush() => Scan(isComplete: true);

        /// <param name="isComplete">Es kommt nichts mehr nach: Unvollständiges ist ungültig.</param>
        private List<Packet> Scan(bool isComplete)
        {
            var packets = new List<Packet>();
            var buffer = CollectionsMarshal.AsSpan(_buffer);
            int start = 0;
            while (true)
            {
                int offset = buffer[start..].IndexOf(Packet.Sync);
                if (offset < 0)
                {
                    start = buffer.Length;
                    break;
                }

                start += offset;
                var rest = buffer[start..];
                int? size = GetSize(rest);
                if (size > rest.Length)
                {
                    if (!isComplete)
                        break;
                    size = null;
                }

                if (size is not { } count)
                {
                    start++;
                }
                else if (count == LegacyOk.Length)
                {
                    _legacyOkCount++;
                    start += count;
                }
                else if (Crc16.Compute(rest[1..count]) == 0)
                {
                    packets.Add(new Packet(rest[2], rest[3..(count - Packet.CrcSize)].ToArray()));
                    start += count;
                }
                else
                {
                    start++;
                }
            }

            _buffer.RemoveRange(0, start);
            return packets;
        }

        /// <returns>
        /// Länge des Pakets am Anfang einschließlich Sync, soweit schon bekannt; null = hier kann keins anfangen. Die Länge von
        /// <see cref="LegacyOk"/> ist eindeutig, weil gültige Pakete größer sind.
        /// </returns>
        private static int? GetSize(ReadOnlySpan<byte> bytes)
        {
            if (bytes.Length < 2)
                return 2;
            if (bytes[1] is >= Packet.MinLength and <= Packet.MaxLength)
                return 2 + bytes[1];

            int known = Math.Min(bytes.Length, LegacyOk.Length);
            return bytes[..known].SequenceEqual(LegacyOk[..known]) ? LegacyOk.Length : null;
        }
    }
}
