namespace SmaHo_C_IDE.Protocol
{
    /// <summary>CRC-16/CCITT-FALSE am Ende jedes Pakets (<c>uart-protokoll.md</c>, §2.1).</summary>
    public static class Crc16
    {
        private const ushort Polynomial = 0x1021;

        /// <summary>Über Daten samt angehängter Prüfsumme (High-Byte zuerst) gerechnet ergibt sich 0.</summary>
        public static ushort Compute(ReadOnlySpan<byte> data)
        {
            ushort crc = 0xFFFF;
            foreach (byte value in data)
            {
                crc ^= (ushort)(value << 8);
                for (int bit = 0; bit < 8; bit++)
                    crc = (ushort)((crc & 0x8000) != 0 ? (crc << 1) ^ Polynomial : crc << 1);
            }

            return crc;
        }
    }
}
