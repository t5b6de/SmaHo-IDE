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

        /// <summary>Umkehrung von <see cref="FirmwareTypeCode"/>; null bei einem unbekannten Code.</summary>
        public static GateType? FindType(byte firmwareTypeCode) => Enum.GetValues<GateType>()
            .Where(IsStandardType)
            .Select(type => (GateType?)type)
            .FirstOrDefault(type => new StandardGateModel(PlaceholderId, type!.Value).FirmwareTypeCode == firmwareTypeCode);

        public static bool IsStandardType(GateType type) => type is
            GateType.And or GateType.Or or GateType.Not or GateType.Nand or
            GateType.Nor or GateType.Xor or GateType.RSFlipFlop or GateType.TFlipFlop;
    }
}
