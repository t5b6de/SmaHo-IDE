using SmaHo_C_IDE.V1;
using System.Text;

namespace SmaHo_C_IDE.Core.Tests.V1
{
    /// <summary>Baut ein EEPROM der Firmware 1.20 mit erfundenem Inhalt.</summary>
    internal sealed class V1DumpBuilder
    {
        public V1DumpBuilder()
        {
            Array.Fill(Data, (byte)0xFF);
        }

        public byte[] Data { get; } = new byte[V1Dump.Size];

        public V1DumpBuilder Input(int index, V1InputType type, int target, string? name = null)
        {
            Data[2 * index] = (byte)type;
            Data[(2 * index) + 1] = (byte)target;
            return Name(0xC000, index, name);
        }

        public V1DumpBuilder Group(int index, int[] outputs, ushort onTime = 0xFFFF, ushort offTime = 0xFFFF, string? name = null)
        {
            int address = 0x0100 + (16 * index);
            Data[address] = (byte)outputs.Length;
            for (int i = 0; i < outputs.Length; i++)
                Data[address + 1 + i] = (byte)outputs[i];
            BitConverter.TryWriteBytes(Data.AsSpan(address + 12), onTime);
            BitConverter.TryWriteBytes(Data.AsSpan(address + 14), offTime);
            return Name(0x4000, index, name);
        }

        public V1DumpBuilder Mds(int index, int output, int ledA, int ledB, byte startMode = 0)
        {
            new[] { startMode, (byte)output, (byte)ledA, (byte)ledB }.CopyTo(Data, 0x1200 + (4 * index));
            return this;
        }

        public V1DumpBuilder OutputName(int index, string name) => Name(0x8000, index, name);

        public V1DumpBuilder InputName(int index, string name) => Name(0xC000, index, name);

        public V1Dump Build() => new([.. Data]);

        private V1DumpBuilder Name(int address, int index, string? name)
        {
            if (name != null)
                Encoding.UTF8.GetBytes(name + "\0").AsSpan().CopyTo(Data.AsSpan(address + (64 * index), 64));
            return this;
        }
    }
}
