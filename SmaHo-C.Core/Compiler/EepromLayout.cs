using SmaHo_C_IDE.Models;

namespace SmaHo_C_IDE.Compiler
{
    /// <summary>
    /// Speicherkarte und ID-Schema des Controllers ab Firmware 2.2 (<c>eeprom-speicherlayout.md</c>, §3 bis §5).
    /// </summary>
    public static class EepromLayout
    {
        /// <summary>Älteste Firmware, zu der das Abbild passt.</summary>
        public const string MinFirmwareVersion = "2.2";

        public const int Size = 0x10000;

        /// <summary>Kleinste Einheit beim Übertragen.</summary>
        public const int PageSize = 128;

        /// <summary>Wert aller unbenutzten Bytes.</summary>
        public const byte Unused = 0xFF;

        /// <summary>Ziel einer Quelle ohne Senke.</summary>
        public const ushort NotConnected = 0xFFFF;

        /// <summary><c>GATE_COUNT_LIST</c></summary>
        public const int ListCount = 45;

        /// <summary><c>GATE_LIST_ENTRIES</c></summary>
        public const int ListEntries = 16;

        private const int InputSize = 2;
        private const int StandardSize = 3;
        private const int DelaySize = 7;
        private const int MdsSize = 6;
        private const int ListSize = 1 + (2 * ListEntries);

        private const int VirtualInputNameBase = 0xA000;
        private const int VirtualOutputNameBase = 0xB000;
        private const int InputNameBase = 0xC000;
        private const int OutputNameBase = 0xE000;

        private const int VirtualOutputIdBase = 0xF800;
        private const int OutputIdBase = 0xFC00;

        // Die Bereiche liegen lückenlos hintereinander, ebenso die globalen Gatternummern
        private static readonly int StandardCount = GatePool.Get(GateType.And).Count;
        private static readonly int DelayCount = GatePool.Get(GateType.DelayOn).Count;
        private static readonly int MdsCount = GatePool.Get(GateType.Mds).Count;

        private static readonly int VirtualInputBase = InputSize * IoPort.GetCount(GateType.DIn);
        private static readonly int StandardBase = VirtualInputBase + (InputSize * IoPort.GetCount(GateType.VIn));
        private static readonly int DelayBase = StandardBase + (StandardSize * StandardCount);
        private static readonly int MdsBase = DelayBase + (DelaySize * DelayCount);
        private static readonly int ListBase = MdsBase + (MdsSize * MdsCount);

        /// <summary>Adresse der Struktur eines Eingangs oder Gatters.</summary>
        /// <exception cref="ArgumentException">Typ ohne eigene Struktur (Ausgänge, Signal-Flaggen).</exception>
        public static int GetAddress(GateType type, int id)
        {
            if (type == GateType.DIn)
                return InputSize * id;
            if (type == GateType.VIn)
                return VirtualInputBase + (InputSize * id);
            if (StandardGateModel.IsStandardType(type))
                return StandardBase + (StandardSize * id);
            if (DelayGateModel.IsDelayType(type))
                return DelayBase + (DelaySize * id);

            return type == GateType.Mds
                ? MdsBase + (MdsSize * id)
                : throw new ArgumentException($"{type} hat keine Struktur im EEPROM.", nameof(type));
        }

        public static int GetListAddress(int list) => ListBase + (ListSize * list);

        /// <summary>Adresse des Namens eines Ein-/Ausgangs.</summary>
        public static int GetNameAddress(GateType type, int id) => (IoPort.MaxNameBytes * id) + type switch
        {
            GateType.DIn => InputNameBase,
            GateType.DOut => OutputNameBase,
            GateType.VIn => VirtualInputNameBase,
            GateType.VOut => VirtualOutputNameBase,
            _ => throw new ArgumentException($"{type} ist kein Ein-/Ausgang.", nameof(type))
        };

        /// <summary><c>gateInputId</c>, unter der eine Quelle diese Senke anspricht.</summary>
        /// <exception cref="ArgumentException">Typ ohne Eingang auf dem Controller.</exception>
        public static ushort GetInputId(NetlistPin sink)
        {
            var type = sink.GateType;
            if (type == GateType.DOut)
                return (ushort)(OutputIdBase + sink.GateId);
            if (type == GateType.VOut)
                return (ushort)(VirtualOutputIdBase + sink.GateId);
            if (StandardGateModel.IsStandardType(type))
                return Combine(sink.GateId, sink.Pin);
            if (DelayGateModel.IsDelayType(type))
                return Combine(StandardCount + sink.GateId, sink.Pin);

            return type == GateType.Mds
                ? Combine(StandardCount + DelayCount + sink.GateId, sink.Pin)
                : throw new ArgumentException($"{type} hat keinen Eingang auf dem Controller.", nameof(sink));
        }

        public static ushort GetListInputId(int list) => Combine(StandardCount + DelayCount + MdsCount + list, 0);

        private static ushort Combine(int gateId, int pin) => (ushort)((gateId << 2) | pin);
    }
}
