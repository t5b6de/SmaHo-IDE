using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.Compiler
{
    /// <summary>Begrenzte Mittel des Controllers.</summary>
    public enum ControllerResource
    {
        StandardGates,
        Delays,
        Mds,

        /// <summary>Verteiler für Ausgänge mit mehreren Zielen; der Compiler legt sie an, im Schaltplan kommen sie nicht vor.</summary>
        Lists,

        Inputs,
        Outputs,
        VirtualInputs,
        VirtualOutputs,
        Leds,
    }

    /// <param name="Used">Benötigte Anzahl, auch über <paramref name="Available"/> hinaus; null, wenn sie wegen Fehlern im Schaltplan nicht feststeht.</param>
    public sealed record ResourceUsage(ControllerResource Resource, int? Used, int Available)
    {
        public bool IsExceeded => Used > Available;

        /// <summary>Auslastung aller Mittel in der Reihenfolge von <see cref="ControllerResource"/>.</summary>
        internal static IReadOnlyList<ResourceUsage> Count(ProjectDocument document, int? requiredLists)
        {
            var used = document.Pages
                .SelectMany(p => p.Gates)
                .Select(g => GatePool.Find(g.Type))
                .OfType<GatePool>()
                .GroupBy(pool => pool)
                .ToDictionary(g => g.Key, g => g.Count());

            return
            [
                Get(ControllerResource.StandardGates, GateType.And),
                Get(ControllerResource.Delays, GateType.DelayOn),
                Get(ControllerResource.Mds, GateType.Mds),
                new ResourceUsage(ControllerResource.Lists, requiredLists, EepromLayout.ListCount),
                Get(ControllerResource.Inputs, GateType.DIn),
                Get(ControllerResource.Outputs, GateType.DOut),
                Get(ControllerResource.VirtualInputs, GateType.VIn),
                Get(ControllerResource.VirtualOutputs, GateType.VOut),
                Get(ControllerResource.Leds, GateType.Led),
            ];

            // Der Typ steht stellvertretend für alle Gatter seines Pools
            ResourceUsage Get(ControllerResource resource, GateType type)
            {
                var pool = GatePool.Get(type);
                return new ResourceUsage(resource, used.GetValueOrDefault(pool), pool.Count);
            }
        }
    }
}
