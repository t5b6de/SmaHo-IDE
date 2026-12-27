using SmaHo_C_IDE.Models;

namespace SmaHo_C_IDE.Helper
{
    /// <summary>
    /// Gruppen der Gatter-Leiste, kombinierbar für die Liste der aufgeklappten Gruppen. Die Namen stehen in der
    /// Einstellungsdatei, daher nicht umbenennen.
    /// </summary>
    [Flags]
    public enum GatePaletteGroups
    {
        None = 0,
        InputsOutputs = 1,
        BasicFunctions = 2,
        FlipFlops = 4,
        TimeFunctions = 8,
        Signals = 16,
        All = InputsOutputs | BasicFunctions | FlipFlops | TimeFunctions | Signals
    }

    public sealed record GatePaletteGroup(GatePaletteGroups Key, string Title, IReadOnlyList<GateType> Types);

    /// <summary>
    /// Einzige Stelle für Gruppen und Reihenfolge der Gattertypen in der Gatter-Leiste. Namen und Tooltips der Typen
    /// stehen in <see cref="GateTypeInfo"/>.
    /// </summary>
    public static class GatePalette
    {
        public static IReadOnlyList<GatePaletteGroup> Groups { get; } =
        [
            new(GatePaletteGroups.InputsOutputs, "Ein-/Ausgänge",
                [GateType.DIn, GateType.DOut, GateType.VIn, GateType.VOut]),
            new(GatePaletteGroups.BasicFunctions, "Grundfunktionen",
                [GateType.And, GateType.Or, GateType.Nand, GateType.Nor, GateType.Xor, GateType.Not]),
            new(GatePaletteGroups.FlipFlops, "Flipflops und Modus-Schalter",
                [GateType.RSFlipFlop, GateType.TFlipFlop, GateType.Mds]),
            new(GatePaletteGroups.TimeFunctions, "Zeitfunktionen",
                [
                    GateType.DelayOn, GateType.DelayOff, GateType.DelayOnOff, GateType.DelayStoreOn,
                    GateType.DelayPulse, GateType.DelayTriggerPulse, GateType.DelayStairLight
                ]),
            new(GatePaletteGroups.Signals, "Seitenübergreifende Signale",
                [GateType.SignalSource, GateType.SignalTarget])
        ];
    }
}
