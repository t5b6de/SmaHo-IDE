using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SmaHo_C_IDE.Application
{
    /// <summary>
    /// Passt einen kopierten Teil an das Projekt an, in das er eingefügt wird: Controller-IDs, Ports und Signalnamen.
    /// Vorhandene Gatter werden dabei nur berücksichtigt, nie geändert.
    /// </summary>
    internal sealed class PastePlan
    {
        private readonly List<LogicGateBaseModel> _projectGates;

        /// <summary>Gatter mit Ein-/Ausgängen, deren Portnummer im Projekt belegt war.</summary>
        public int ChangedPortCount { get; private set; }

        /// <summary>Quellen, deren Name im Projekt schon eine Quelle hat, mit ihrem neuen Namen.</summary>
        public IReadOnlyList<(string OldName, string NewName)> RenamedSignals { get; private set; } = [];

        /// <summary>Signal-Eingänge, die noch keine Quelle haben.</summary>
        public int UnresolvedTargetCount { get; private set; }

        private PastePlan(IEnumerable<LogicGateBaseModel> projectGates)
        {
            _projectGates = projectGates.ToList();
        }

        /// <param name="content">Bereits geprüfter Inhalt; seine Gatter erhalten die neuen IDs und Signalnamen.</param>
        /// <param name="keepsTargetNames">
        /// Signal-Eingänge ohne mitkopierte Quelle behalten ihren Namen, sofern das Projekt die Quelle enthält (nach dem Ausschneiden).
        /// </param>
        /// <exception cref="InvalidOperationException">Zu wenig freie IDs; <paramref name="content"/> ist dann unverändert.</exception>
        public static PastePlan Apply(PageDocument content, IEnumerable<LogicGateBaseModel> projectGates, bool keepsTargetNames)
        {
            var plan = new PastePlan(projectGates);
            plan.AssignIds(content.Gates);
            plan.AssignSignals(content.Gates, keepsTargetNames);
            return plan;
        }

        private void AssignIds(IEnumerable<GateDocument> gates)
        {
            var usedIds = _projectGates
                .Where(g => g.HasControllerId)
                .ToLookup(g => GatePool.Get(g.GateType), g => g.Id);
            var pools = gates
                .Where(g => !SignalFlagModel.IsSignalType(g.Type))
                .GroupBy(g => GatePool.Get(g.Type))
                .Select(g => (Pool: g.Key, Gates: g.ToList(), UsedIds: usedIds[g.Key].ToHashSet()))
                .ToList();

            var shortages = pools
                .Select(p => (p.Gates[0].Type, Required: p.Gates.Count, Free: p.Pool.Count - p.UsedIds.Count))
                .Where(p => p.Required > p.Free)
                .Select(p => $"{GateTypeInfo.GetPoolName(p.Type)}: {p.Required} benötigt, {p.Free} frei")
                .ToList();
            if (shortages.Count > 0)
                throw new InvalidOperationException($"Der Controller hat nicht genug freie Plätze ({string.Join("; ", shortages)}).");

            foreach (var (pool, poolGates, used) in pools)
            {
                // Erst alle freien Wunschports belegen, damit kein ausweichendes Gatter einen davon wegnimmt
                var remaining = poolGates.Where(g => !IoPort.IsIoType(g.Type) || !used.Add(g.Id!.Value)).ToList();
                foreach (var gate in remaining)
                {
                    gate.Id = Enumerable.Range(0, pool.Count).First(used.Add);
                    if (IoPort.IsIoType(gate.Type))
                        ChangedPortCount++;
                }
            }
        }

        private void AssignSignals(IReadOnlyList<GateDocument> gates, bool keepsTargetNames)
        {
            foreach (var gate in gates)
                gate.Signal = string.IsNullOrWhiteSpace(gate.Signal) ? null : gate.Signal.Trim();

            var flags = _projectGates.OfType<SignalFlagModel>().Where(f => f.SignalName != null).ToList();
            var projectSources = flags.Where(f => f.IsSource).Select(f => f.SignalName!).ToHashSet(SignalFlagModel.NameComparer);
            var sources = gates.Where(g => g.Type == GateType.SignalSource && g.Signal != null).ToList();

            // Neue Namen meiden auch Ziele ohne Quelle und die übrigen eingefügten Quellen, sonst entstünden ungewollte Verbindungen
            var usedNames = flags.Select(f => f.SignalName!).Concat(sources.Select(g => g.Signal!)).ToHashSet(SignalFlagModel.NameComparer);
            var newNames = new Dictionary<string, string>(SignalFlagModel.NameComparer);
            var renamed = new List<(string, string)>();
            foreach (var source in sources)
            {
                string oldName = source.Signal!;
                if (projectSources.Contains(oldName))
                {
                    source.Signal = CreateUniqueName(oldName, usedNames);
                    renamed.Add((oldName, source.Signal));
                }

                newNames.Add(oldName, source.Signal!);
            }

            foreach (var target in gates.Where(g => g.Type == GateType.SignalTarget))
            {
                if (target.Signal != null && newNames.TryGetValue(target.Signal, out string? newName))
                    target.Signal = newName;
                else if (!keepsTargetNames || target.Signal == null || !projectSources.Contains(target.Signal))
                    target.Signal = null;

                if (target.Signal == null)
                    UnresolvedTargetCount++;
            }

            RenamedSignals = renamed;
        }

        /// <summary>"Licht" -> "Licht (2)" -> "Licht (3)"; der neue Name wird in <paramref name="usedNames"/> aufgenommen.</summary>
        private static string CreateUniqueName(string name, HashSet<string> usedNames)
        {
            var numbered = Regex.Match(name, @"^(.*\S) \([0-9]{1,6}\)$");
            string baseName = numbered.Success ? numbered.Groups[1].Value : name;
            for (int number = 2; ; number++)
            {
                string candidate = $"{baseName} ({number.ToString(CultureInfo.InvariantCulture)})";
                if (usedNames.Add(candidate))
                    return candidate;
            }
        }
    }
}
