using SmaHo_C_IDE.Models;

namespace SmaHo_C_IDE.Compiler
{
    /// <summary>
    /// Anschluss auf dem Controller. Erst Typ und ID zusammen bezeichnen ein Gatter: I0, B0 und D0 haben alle die ID 0.
    /// </summary>
    /// <param name="Pin">
    /// Bei Senken die Pinnummer der Firmware, bei Quellen der Index des Ausgangs (nur beim MDS größer als 0),
    /// jeweils laut <see cref="GatePinLayout"/>. Nicht der globale Anschlussindex der Projektdatei.
    /// </param>
    public readonly record struct NetlistPin(GateType GateType, int GateId, int Pin);

    /// <summary>Eine Quelle (Eingang oder Gatterausgang) mit all ihren Senken; ohne Senken ist sie nicht verbunden.</summary>
    public sealed record NetlistSource(NetlistPin Source, IReadOnlyList<NetlistPin> Sinks);

    /// <summary>
    /// Verbindungen des ganzen Projekts ohne Signal-Flaggen. Enthält jeden Ausgang jedes Gatters genau einmal,
    /// geordnet nach Typ, ID und Pin; jede Senke kommt höchstens einmal vor.
    /// </summary>
    public sealed record Netlist(IReadOnlyList<NetlistSource> Sources);

    /// <param name="Netlist">Null, wenn die Meldungen Fehler enthalten.</param>
    public sealed record NetlistResult(Netlist? Netlist, IReadOnlyList<CompilerMessage> Messages);
}
