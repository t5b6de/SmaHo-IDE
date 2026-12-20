namespace SmaHo_C_IDE.Models
{
    /// <summary>
    /// Standardgatter der Firmware (<c>gatecfg_std</c>): AND, OR, NOT, NAND, NOR, XOR, RS-FF, T-FF.
    /// </summary>
    public class StandardGateModel : LogicGateBaseModel
    {
        public StandardGateModel(int id, GateType type)
                   : base(id, type)
        {
            if (!IsStandardType(type))
                throw new ArgumentException($"{type} ist kein Standardgatter.", nameof(type));
        }

        public override bool IsSequential => GateType is GateType.RSFlipFlop or GateType.TFlipFlop;

        /// <summary>
        /// Typcode im EEPROM (<c>gatecfg_std.type</c>).
        /// </summary>
        public byte FirmwareTypeCode => GateType switch
        {
            GateType.And => 0,
            GateType.Or => 1,
            GateType.Not => 2,
            GateType.Nand => 3,
            GateType.Nor => 4,
            GateType.Xor => 5,
            GateType.RSFlipFlop => 6,
            GateType.TFlipFlop => 7,
            _ => throw new InvalidOperationException(),
        };

        /// <summary>
        /// Anzahl der von der Firmware ausgewerteten Eingangspins (Pin 0..n-1).
        /// </summary>
        public int InputCount => GateType switch
        {
            GateType.And or GateType.Or or GateType.Nand or GateType.Nor => 4,
            GateType.Xor or GateType.RSFlipFlop => 2,
            GateType.Not or GateType.TFlipFlop => 1,
            _ => throw new InvalidOperationException(),
        };

        public static bool IsStandardType(GateType type) => type is
            GateType.And or GateType.Or or GateType.Not or GateType.Nand or
            GateType.Nor or GateType.Xor or GateType.RSFlipFlop or GateType.TFlipFlop;
    }
}
