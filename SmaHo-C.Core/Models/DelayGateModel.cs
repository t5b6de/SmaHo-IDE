using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.Models
{
    /// <summary>
    /// Verzögerungsglied der Firmware (<c>gatecfg_delay</c>).
    /// Zeiten in 100-ms-Schritten, jeweils 0..<see cref="MaxTime"/>.
    /// Pin 0 = Trigger, Pin 1 = Reset (nur bei Typen mit <see cref="HasResetInput"/>).
    /// </summary>
    public class DelayGateModel : LogicGateBaseModel
    {
        /// <summary>
        /// <c>GATE_DELAY_MAX</c>: 54000 × 100 ms = 90 min. Größere Werte lassen die Firmware das Gatter ignorieren.
        /// </summary>
        public const ushort MaxTime = 54000;

        /// <summary>
        /// Standardzeit neu platzierter Verzögerungsglieder (1 s).
        /// </summary>
        public const ushort DefaultTime = 10;

        private ushort _time1 = DefaultTime;
        private ushort _time2;

        public DelayGateModel(int id, GateType type)
            : base(id, type)
        {
            if (!IsDelayType(type))
                throw new ArgumentException($"{type} ist kein Verzögerungsglied.", nameof(type));

            if (UsesTime2)
                _time2 = DefaultTime;
        }

        /// <summary>
        /// Zeit 1 in 100 ms (Verzögerung, Pulsdauer, TH, Leuchtdauer).
        /// </summary>
        public ushort Time1
        {
            get => _time1;
            set => _time1 = CheckTime(value);
        }

        /// <summary>
        /// Zeit 2 in 100 ms (TL). Für Typen ohne zweite Zeit immer 0, wie von der Firmware gefordert.
        /// </summary>
        public ushort Time2
        {
            get => UsesTime2 ? _time2 : (ushort)0;
            set => _time2 = CheckTime(value);
        }

        /// <summary>
        /// Typcode im EEPROM (<c>gatecfg_delay.delayType</c>).
        /// </summary>
        public byte FirmwareTypeCode => GateType switch
        {
            GateType.DelayOn => 0,
            GateType.DelayOff => 1,
            GateType.DelayOnOff => 2,
            GateType.DelayStoreOn => 3,
            GateType.DelayPulse => 4,
            GateType.DelayTriggerPulse => 5,
            GateType.DelayStairLight => 6,
            _ => throw new InvalidOperationException(),
        };

        public bool HasResetInput => GateType is GateType.DelayOff or GateType.DelayStoreOn or GateType.DelayTriggerPulse;

        public bool UsesTime2 => GateType is GateType.DelayOnOff or GateType.DelayTriggerPulse;

        public string Time1Label => GateType switch
        {
            GateType.DelayOn => "Einschaltverzögerung",
            GateType.DelayOff => "Ausschaltverzögerung",
            GateType.DelayOnOff => "Einschaltverzögerung (TH)",
            GateType.DelayStoreOn => "Verzögerung",
            GateType.DelayPulse => "Pulsdauer",
            GateType.DelayTriggerPulse => "Pulsdauer (TH)",
            GateType.DelayStairLight => "Leuchtdauer",
            _ => "Zeit 1",
        };

        public string Time2Label => GateType switch
        {
            GateType.DelayOnOff => "Ausschaltverzögerung (TL)",
            GateType.DelayTriggerPulse => "Sperrzeit (TL)",
            _ => "Zeit 2",
        };

        /// <summary>
        /// Kurzbeschreibung des Verhaltens laut Firmware-Doku (<c>logikprozessor.md</c>, §3).
        /// </summary>
        public string BehaviorDescription => GateType switch
        {
            GateType.DelayOn => "Steigende Flanke an Trg: Ausgang nach Ablauf der Zeit = 1. Trg = 0: Ausgang sofort 0.",
            GateType.DelayOff => "Steigende Flanke an Trg: Ausgang sofort 1. Fallende Flanke: Ausgang nach Ablauf der Zeit = 0. Steigende Flanke an R: sofort 0.",
            GateType.DelayOnOff => "Steigende Flanke an Trg: Ausgang nach TH = 1. Fallende Flanke: war der Ausgang 1, nach TL = 0, sonst sofort 0.",
            GateType.DelayStoreOn => "Steigende Flanke an Trg: Ausgang nach Ablauf der Zeit = 1 und bleibt 1, auch wenn Trg abfällt. Steigende Flanke an R: sofort 0.",
            GateType.DelayPulse => "Steigende Flanke an Trg: Ausgang sofort 1, nach Ablauf der Pulsdauer 0. Fällt Trg vorher ab: sofort 0.",
            GateType.DelayTriggerPulse => "Steigende Flanke an Trg (nur ohne laufenden Timer): Ausgang sofort 1, nach TH = 0, danach Sperrzeit TL. Steigende Flanke an R: sofort 0.",
            GateType.DelayStairLight => "Steigende Flanke an Trg: Ausgang sofort 1, nach Ablauf der Leuchtdauer 0. Jede weitere Flanke startet die Zeit neu.",
            _ => string.Empty,
        };

        /// <summary>Umkehrung von <see cref="FirmwareTypeCode"/>; null bei einem unbekannten Code.</summary>
        public static GateType? FindType(byte firmwareTypeCode) => Enum.GetValues<GateType>()
            .Where(IsDelayType)
            .Select(type => (GateType?)type)
            .FirstOrDefault(type => new DelayGateModel(PlaceholderId, type!.Value).FirmwareTypeCode == firmwareTypeCode);

        public static bool IsDelayType(GateType type) => type is
            GateType.DelayOn or GateType.DelayOff or GateType.DelayOnOff or GateType.DelayStoreOn or
            GateType.DelayPulse or GateType.DelayTriggerPulse or GateType.DelayStairLight;

        public override void WriteSettings(GateDocument document)
        {
            document.Time1 = Time1;
            document.Time2 = UsesTime2 ? Time2 : null;
        }

        public override void ReadSettings(GateDocument document)
        {
            if (document.Time1 is ushort time1)
                Time1 = time1;
            if (UsesTime2 && document.Time2 is ushort time2)
                Time2 = time2;
        }

        private static ushort CheckTime(ushort value)
        {
            if (value > MaxTime)
                throw new ArgumentOutOfRangeException(nameof(value), $"Zeit darf höchstens {MaxTime} × 100 ms betragen.");

            return value;
        }
    }
}
