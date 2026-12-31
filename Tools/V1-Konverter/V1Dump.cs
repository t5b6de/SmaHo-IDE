using System.Buffers.Binary;
using System.Text;

namespace SmaHo_C_IDE.V1
{
    /// <summary>Funktion eines Eingangs in Firmware 1.20 (<c>SHCFG_INTYPE_*</c>).</summary>
    public enum V1InputType : byte
    {
        Switch = 0x01,
        Button = 0x02,
        NButton = 0x03,
        OffButton = 0x04,
        OnButton = 0x05,
        NSwitch = 0x06,
        MdsMode = 0x08,
        MdsSignal = 0x09,
        BlinkButton = 0x0A,
        BlinkSwitch = 0x0B,
        DelayButton = 0x0C,
        Unconfigured = 0xFF,
    }

    /// <param name="Target">Gruppe, bei den MDS-Funktionen die Nummer des MDS.</param>
    public sealed record V1Input(int Index, V1InputType Type, int Target, string? Name);

    /// <param name="Outputs">Null, wenn die Gruppe nicht eingerichtet ist (Anzahl über 10).</param>
    /// <param name="OnTime">In 100 ms, nur bei den Zeitfunktionen von Bedeutung.</param>
    public sealed record V1Group(int Index, IReadOnlyList<int>? Outputs, ushort OnTime, ushort OffTime, string? Name);

    /// <param name="Output">Gruppe, ebenso <paramref name="LedA"/> und <paramref name="LedB"/>.</param>
    public sealed record V1Mds(int Index, byte StartMode, int Output, int LedA, int LedB, string? Name)
    {
        public bool IsConfigured => StartMode != 0xFF;
    }

    /// <summary>EEPROM-Inhalt der Firmware 1.20 (<c>shcfg.h</c>).</summary>
    public sealed class V1Dump
    {
        public const int Size = 0x10000;

        /// <summary>Ab Eingang 128 überschneiden sich die Einträge mit den Gruppen 0 bis 15.</summary>
        public const int InputCount = 128;

        public const int GroupCount = 256;
        public const int MdsCount = 16;
        public const int MaxGroupOutputs = 10;

        private const int GroupBase = 0x0100;
        private const int MdsBase = 0x1200;
        private const int MdsNameBase = 0x3C00;
        private const int GroupNameBase = 0x4000;

        // In den Daten umgekehrt wie in shcfg.h
        private const int OutputNameBase = 0x8000;
        private const int InputNameBase = 0xC000;

        private const int NameLength = 64;

        private readonly byte[] _data;

        /// <exception cref="InvalidDataException">Kein vollständiges EEPROM.</exception>
        public V1Dump(byte[] data)
        {
            if (data.Length != Size)
                throw new InvalidDataException($"Die Datei hat {data.Length} Byte, ein vollständiges EEPROM hat {Size}.");

            _data = data;
            Inputs = Enumerable.Range(0, InputCount)
                .Select(i => new V1Input(i, (V1InputType)data[2 * i], data[(2 * i) + 1], ReadName(InputNameBase, i)))
                .ToList();
            Groups = Enumerable.Range(0, GroupCount).Select(ReadGroup).ToList();
            Mds = Enumerable.Range(0, MdsCount).Select(ReadMds).ToList();
            OutputNames = Enumerable.Range(0, 256).Select(i => ReadName(OutputNameBase, i)).ToList();
            UnusedInputNames = Enumerable.Range(InputCount, 256 - InputCount)
                .Select(i => (i, ReadName(InputNameBase, i)))
                .Where(n => n.Item2 != null)
                .ToList()!;
        }

        public IReadOnlyList<V1Input> Inputs { get; }

        public IReadOnlyList<V1Group> Groups { get; }

        public IReadOnlyList<V1Mds> Mds { get; }

        /// <summary>Für alle 256 Ausgänge, null = ohne Namen.</summary>
        public IReadOnlyList<string?> OutputNames { get; }

        /// <summary>Namen von Eingängen ab <see cref="InputCount"/>, nur für den Bericht.</summary>
        public IReadOnlyList<(int Index, string Name)> UnusedInputNames { get; }

        private V1Group ReadGroup(int index)
        {
            var bytes = _data.AsSpan(GroupBase + (16 * index), 16);
            var outputs = bytes[0] <= MaxGroupOutputs ? bytes.Slice(1, bytes[0]).ToArray().Select(o => (int)o).ToList() : null;
            return new V1Group(index, outputs, BinaryPrimitives.ReadUInt16LittleEndian(bytes[12..]),
                BinaryPrimitives.ReadUInt16LittleEndian(bytes[14..]), ReadName(GroupNameBase, index));
        }

        private V1Mds ReadMds(int index)
        {
            var bytes = _data.AsSpan(MdsBase + (4 * index), 4);
            return new V1Mds(index, bytes[0], bytes[1], bytes[2], bytes[3], ReadName(MdsNameBase, index));
        }

        private string? ReadName(int address, int index)
        {
            var bytes = _data.AsSpan(address + (NameLength * index), NameLength);
            if (bytes.IndexOf((byte)0) is >= 0 and int end)
                bytes = bytes[..end];
            bytes = bytes.TrimEnd((byte)0xFF);

            // Ein Name in voller Länge kann mitten in einem Umlaut enden
            string name = Encoding.UTF8.GetString(bytes).TrimEnd('\uFFFD');
            name = string.Concat(name.Select(c => char.IsControl(c) ? ' ' : c)).Trim();
            return name.Length == 0 ? null : name;
        }
    }
}
