using SmaHo_C_IDE.Models;

namespace SmaHo_C_IDE.Helper
{
    /// <summary>
    /// Anzeigenamen der Gattertypen (Gatter-Leiste, Statusleiste, Dialogtitel).
    /// </summary>
    public static class GateTypeInfo
    {
        public static string GetDisplayName(GateType type) => type switch
        {
            GateType.DIn => "Eingang",
            GateType.DOut => "Ausgang",
            GateType.VIn => "Virtueller Eingang",
            GateType.VOut => "Virtueller Ausgang",
            GateType.Led => "Benutzer-LED",
            GateType.And => "AND",
            GateType.Nand => "NAND",
            GateType.Or => "OR",
            GateType.Nor => "NOR",
            GateType.Xor => "XOR",
            GateType.Not => "NOT",
            GateType.RSFlipFlop => "RS-Flipflop (Selbsthaltung)",
            GateType.TFlipFlop => "T-Flipflop (Stromstoßrelais)",
            GateType.Mds => "Modus-Schalter (Hand/Auto)",
            GateType.DelayOn => "Einschaltverzögerung",
            GateType.DelayOff => "Ausschaltverzögerung",
            GateType.DelayOnOff => "Ein-/Ausschaltverzögerung",
            GateType.DelayStoreOn => "Speichernde Einschaltverzögerung",
            GateType.DelayPulse => "Wischrelais (Impuls)",
            GateType.DelayTriggerPulse => "Flankengetriggertes Wischrelais",
            GateType.DelayStairLight => "Treppenlicht",
            GateType.SignalSource => "Signal-Ausgang",
            GateType.SignalTarget => "Signal-Eingang",
            _ => type.ToString(),
        };

        /// <summary>Anzeigename mit Kurzzeichen oder Erläuterung (Gatter-Leiste).</summary>
        public static string GetToolTip(GateType type) => type switch
        {
            GateType.DIn => "Eingang (DIn)",
            GateType.DOut => "Ausgang (DOut)",
            GateType.VIn => "Virtueller Eingang (VIn)",
            GateType.VOut => "Virtueller Ausgang (VOut)",
            GateType.Led => "Benutzer-LED (USR1 bis USR4 einer Platine), braucht den neuesten Stand der Firmware 2.3",
            GateType.And => "AND (&)",
            GateType.Or => "OR (≥1)",
            GateType.Nand => "NAND (&, negiert)",
            GateType.Nor => "NOR (≥1, negiert)",
            GateType.Xor => "XOR (=1)",
            GateType.Not => "NOT (1, negiert)",
            GateType.Mds => "Modus-Schalter (MDS, Hand/Auto)",
            GateType.SignalSource => "Signal-Ausgang (Signal für andere Zeichnungen bereitstellen)",
            GateType.SignalTarget => "Signal-Eingang (Signal einer anderen Zeichnung abgreifen)",
            _ => GetDisplayName(type),
        };

        /// <summary>Bezeichnung aller Gatter, die sich mit diesem Typ einen <see cref="GatePool"/> teilen.</summary>
        /// <exception cref="ArgumentException">Typ ohne ID auf dem Controller.</exception>
        public static string GetPoolName(GateType type) => type switch
        {
            GateType.DIn => "Eingänge",
            GateType.DOut => "Ausgänge",
            GateType.VIn => "Virtuelle Eingänge",
            GateType.VOut => "Virtuelle Ausgänge",
            GateType.Led => "Benutzer-LEDs",
            GateType.Mds => "Modus-Schalter (MDS)",
            _ when StandardGateModel.IsStandardType(type) => "Standardgatter",
            _ when DelayGateModel.IsDelayType(type) => "Verzögerungen",
            _ => throw new ArgumentException($"{type} hat keine ID auf dem Controller.", nameof(type)),
        };
    }
}
