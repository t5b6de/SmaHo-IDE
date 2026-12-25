using SmaHo_C_IDE.ViewModels.Routing;

namespace SmaHo_C_IDE.Application
{
    /// <summary>
    /// Leitungen, die vollständig zwischen den Pins einer Gruppe von Gattern verlaufen, samt ihren Verzweigungspunkten.
    /// Ermittelt von <see cref="NetGraphManager.FindInnerWires"/>; ungültig, sobald Leitungen hinzukommen oder wegfallen.
    /// </summary>
    public sealed record InnerWires(IReadOnlySet<NetSegment> Segments, IReadOnlySet<JunctionNetNode> Junctions)
    {
        public static InnerWires None { get; } = new(new HashSet<NetSegment>(), new HashSet<JunctionNetNode>());
    }
}
