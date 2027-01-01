using SmaHo_C_IDE.Models;

namespace SmaHo_C_IDE.Compiler
{
    internal enum EepromTargetKind
    {
        NotConnected,

        /// <summary>Außerhalb aller Bereiche, die Firmware verwirft solche Ziele.</summary>
        Invalid,

        Standard,
        Delay,
        Mds,
        List,
        Output,
        VirtualOutput,
        Led,
    }

    /// <summary>Zerlegte <c>gateInputId</c>; <paramref name="Index"/> zählt innerhalb der Art.</summary>
    internal readonly record struct EepromTarget(EepromTargetKind Kind, int Index = 0, int Pin = 0);

    /// <summary>
    /// Speicherkarte und ID-Schema des Controllers im Format 2.3 (<c>eeprom-speicherlayout.md</c>, §3 bis §5). Was die letzte Seite
    /// bedeutet, steht in <see cref="EepromFormat"/>.
    /// </summary>
    public static class EepromLayout
    {
        /// <summary>
        /// Firmware, zu der das Abbild passt, und zwar ihr aktueller Stand. Frühe Stände von 2.3 melden dieselbe Nummer, daher lässt
        /// sich das nicht abfragen. Sie und 2.2 führen die Logik zwar aus, kennen aber die Formatseite, die neue Adresse der
        /// Namen Q252 bis Q255 und Benutzer-LEDs noch nicht. Nicht zu verwechseln mit <see cref="EepromFormat.Current"/>.
        /// </summary>
        public const string MinFirmwareVersion = "2.3";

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

        // Felder innerhalb der Strukturen; die Ziele stehen immer am Anfang, beim MDS drei hintereinander
        internal const int TargetSize = 2;
        internal const int StandardTypeOffset = 2;
        internal const int DelayTime1Offset = 2;
        internal const int DelayTime2Offset = 4;
        internal const int DelayTypeOffset = 6;
        internal const int ListMembersOffset = 1;

        private const int InputSize = 2;
        private const int StandardSize = 3;
        private const int DelaySize = 7;
        private const int MdsSize = 6;
        private const int ListSize = 1 + (2 * ListEntries);

        /// <summary>Letzte Seite, <see cref="EepromFormat"/>.</summary>
        internal const int FormatPageStart = Size - PageSize;

        // Die Formatseite liegt dort, wo nach dem Schema die Namen der letzten vier Ausgänge stünden
        private const int FirstMovedOutput = 252;
        private const int MovedOutputNameBase = 0x9F80;
        private const int VirtualInputNameBase = 0xA000;
        private const int VirtualOutputNameBase = 0xB000;
        private const int InputNameBase = 0xC000;
        private const int OutputNameBase = 0xE000;

        private const int LedIdBase = 0xF400;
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

        // Grenzen für das Übertragen; davor liegen nur Eingänge, hinter der Logik der freie Bereich, dann die Namen und die Formatseite
        internal static int GatesStart => StandardBase;
        internal static int DelaysStart => DelayBase;
        internal static int DelaysEnd => MdsBase;
        internal static int LogicEnd => ListBase + (ListSize * ListCount);
        internal static int NamesStart => MovedOutputNameBase;

        /// <summary>Adresse der Struktur eines Eingangs oder Gatters.</summary>
        /// <exception cref="ArgumentException">Typ ohne eigene Struktur (Ausgänge, LEDs, Signal-Flaggen).</exception>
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
            GateType.DOut when id >= FirstMovedOutput => MovedOutputNameBase - (IoPort.MaxNameBytes * FirstMovedOutput),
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
            if (type == GateType.Led)
                return (ushort)(LedIdBase + Combine(sink.GateId, sink.Pin));
            if (StandardGateModel.IsStandardType(type))
                return Combine(sink.GateId, sink.Pin);
            if (DelayGateModel.IsDelayType(type))
                return Combine(StandardCount + sink.GateId, sink.Pin);

            return type == GateType.Mds
                ? Combine(StandardCount + DelayCount + sink.GateId, sink.Pin)
                : throw new ArgumentException($"{type} hat keinen Eingang auf dem Controller.", nameof(sink));
        }

        public static ushort GetListInputId(int list) => Combine(StandardCount + DelayCount + MdsCount + list, 0);

        /// <summary>
        /// Umkehrung von <see cref="GetInputId"/> und <see cref="GetListInputId"/>. Prüft nur die Bereiche; ob das Gatter
        /// belegt ist und den Pin hat, geht aus der ID nicht hervor.
        /// </summary>
        internal static EepromTarget ParseInputId(ushort inputId)
        {
            if (inputId == NotConnected)
                return new EepromTarget(EepromTargetKind.NotConnected);
            if (inputId >= OutputIdBase)
                return GetIo(EepromTargetKind.Output, GateType.DOut, inputId - OutputIdBase);
            if (inputId >= VirtualOutputIdBase)
                return GetIo(EepromTargetKind.VirtualOutput, GateType.VOut, inputId - VirtualOutputIdBase);

            int gateId = inputId >> 2;
            int pin = inputId & 3;
            if (inputId >= LedIdBase)
                return GetIo(EepromTargetKind.Led, GateType.Led, gateId - (LedIdBase >> 2)) with { Pin = pin };

            foreach (var (kind, count) in new[]
            {
                (EepromTargetKind.Standard, StandardCount),
                (EepromTargetKind.Delay, DelayCount),
                (EepromTargetKind.Mds, MdsCount),
                (EepromTargetKind.List, ListCount)
            })
            {
                if (gateId < count)
                    return new EepromTarget(kind, gateId, kind == EepromTargetKind.List ? 0 : pin); // bei Listen ist der Pin bedeutungslos
                gateId -= count;
            }

            return new EepromTarget(EepromTargetKind.Invalid);

            static EepromTarget GetIo(EepromTargetKind kind, GateType type, int id) =>
                id < IoPort.GetCount(type) ? new EepromTarget(kind, id) : new EepromTarget(EepromTargetKind.Invalid);
        }

        private static ushort Combine(int gateId, int pin) => (ushort)((gateId << 2) | pin);
    }
}
