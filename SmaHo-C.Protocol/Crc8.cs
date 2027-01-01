namespace SmaHo_C_IDE.Protocol
{
    /// <summary>CRC-8/MAXIM der EEPROM-Datenblöcke (<c>uart-protokoll.md</c>, §8).</summary>
    public static class Crc8
    {
        private const byte Polynomial = 0x8C;

        public static byte Compute(ReadOnlySpan<byte> data)
        {
            byte crc = 0;
            foreach (byte value in data)
            {
                crc ^= value;
                for (int bit = 0; bit < 8; bit++)
                    crc = (byte)((crc & 1) != 0 ? (crc >> 1) ^ Polynomial : crc >> 1);
            }

            return crc;
        }
    }
}
