namespace SmaHo_C_IDE.Models
{
    /// <summary>
    /// ID-Pool des Controllers. Gatter desselben Pools teilen sich die IDs 0..<see cref="Count"/> - 1
    /// (Firmware-Konstanten <c>GATE_COUNT_STD</c>, <c>GATE_COUNT_DELAY</c>, <c>GATE_COUNT_MDS</c>).
    /// </summary>
    public sealed class GatePool
    {
        private static readonly GatePool Standard = new("B", 1000);
        private static readonly GatePool Delay = new("D", 45);
        private static readonly GatePool Mds = new("M", 30);

        private static readonly Dictionary<GateType, GatePool> IoPools = Enum.GetValues<GateType>()
            .Where(IoPort.IsIoType)
            .ToDictionary(type => type, type => new GatePool(IoPort.GetPrefix(type), IoPort.GetCount(type)));

        private GatePool(string prefix, int count)
        {
            Prefix = prefix;
            Count = count;
        }

        /// <summary>Kürzel vor der ID wie auf dem gezeichneten Gatter, z. B. "B" in "B12".</summary>
        public string Prefix { get; }

        public int Count { get; }

        /// <exception cref="ArgumentException">Typ ohne ID auf dem Controller, z. B. eine Signal-Flagge.</exception>
        public static GatePool Get(GateType type) =>
            Find(type) ?? throw new ArgumentException($"{type} hat keine ID auf dem Controller.", nameof(type));

        /// <summary>Wie <see cref="Get"/>, aber null bei Typen ohne ID auf dem Controller.</summary>
        public static GatePool? Find(GateType type)
        {
            if (IoPools.TryGetValue(type, out var pool))
                return pool;
            if (StandardGateModel.IsStandardType(type))
                return Standard;
            if (DelayGateModel.IsDelayType(type))
                return Delay;

            return type == GateType.Mds ? Mds : null;
        }
    }
}
