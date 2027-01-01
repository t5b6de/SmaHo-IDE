namespace SmaHo_C_IDE.Models
{
    /// <summary>
    /// Anschlüsse je Gattertyp in der Reihenfolge der Firmware (<c>eeprom-speicherlayout.md</c>, "Pinbelegung je Gattertyp"):
    /// Der Index eines Eingangs ist seine Pinnummer im EEPROM. Der globale Anschlussindex der Projektdatei
    /// (<see cref="Project.EndpointDocument.Pin"/>) zählt erst alle Eingänge, dann die Ausgänge.
    /// Die Reihenfolge ist damit Teil des Dateiformats; die Gatter-Controls der IDE müssen ihr entsprechen.
    /// </summary>
    public sealed class GatePinLayout
    {
        private static readonly GatePinLayout FourInputs = new(["E1", "E2", "E3", "E4"], ["Q"]);
        private static readonly GatePinLayout Trigger = new(["Trg"], ["Q"]);
        private static readonly GatePinLayout TriggerAndReset = new(["Trg", "R"], ["Q"]);

        // Ein-/Ausgänge und Signal-Flaggen haben in der Firmware keine Pinnamen
        private static readonly GatePinLayout SingleInput = new(["In"], []);
        private static readonly GatePinLayout SingleOutput = new([], ["Out"]);

        private static readonly Dictionary<GateType, GatePinLayout> Layouts = new()
        {
            [GateType.DIn] = SingleOutput,
            [GateType.DOut] = SingleInput,
            [GateType.VIn] = SingleOutput,
            [GateType.VOut] = SingleInput,
            [GateType.Led] = new(["Enable", "Modus"], []),

            [GateType.And] = FourInputs,
            [GateType.Nand] = FourInputs,
            [GateType.Or] = FourInputs,
            [GateType.Nor] = FourInputs,
            [GateType.Xor] = new(["E1", "E2"], ["Q"]),
            [GateType.Not] = new(["E"], ["Q"]),
            [GateType.RSFlipFlop] = new(["S", "R"], ["Q"]),
            [GateType.TFlipFlop] = new(["T"], ["Q"]),

            [GateType.Mds] = new(["In", "Modus +", "Modus −"], ["Out", "Off", "On"]),

            [GateType.DelayOn] = Trigger,
            [GateType.DelayOff] = TriggerAndReset,
            [GateType.DelayOnOff] = Trigger,
            [GateType.DelayStoreOn] = TriggerAndReset,
            [GateType.DelayPulse] = Trigger,
            [GateType.DelayTriggerPulse] = TriggerAndReset,
            [GateType.DelayStairLight] = Trigger,

            // Eine Quelle nimmt ein Signal auf, ein Ziel gibt es wieder aus
            [GateType.SignalSource] = SingleInput,
            [GateType.SignalTarget] = SingleOutput,
        };

        private GatePinLayout(string[] inputs, string[] outputs)
        {
            Inputs = Array.AsReadOnly(inputs);
            Outputs = Array.AsReadOnly(outputs);
        }

        /// <summary>Namen der Eingänge, Index = Pinnummer der Firmware.</summary>
        public IReadOnlyList<string> Inputs { get; }

        /// <summary>Namen der Ausgänge.</summary>
        public IReadOnlyList<string> Outputs { get; }

        public int InputCount => Inputs.Count;

        public int OutputCount => Outputs.Count;

        /// <exception cref="ArgumentException">Kein Gattertyp mit Anschlüssen (<see cref="GateType.None"/>).</exception>
        public static GatePinLayout Get(GateType type) => Layouts.TryGetValue(type, out var layout)
            ? layout
            : throw new ArgumentException($"Für {type} sind keine Anschlüsse festgelegt.", nameof(type));
    }
}
