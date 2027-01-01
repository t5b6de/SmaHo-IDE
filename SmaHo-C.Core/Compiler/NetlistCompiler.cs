using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.Compiler
{
    /// <summary>
    /// Erste Stufe des Compilers: prüft den Schaltplan und löst ihn in eine Verbindungsliste ohne Signal-Flaggen auf.
    /// Listen-Gatter und das EEPROM-Abbild sind Sache der nächsten Stufe.
    /// </summary>
    public sealed class NetlistCompiler
    {
        private readonly MessageCollector _messages;
        private readonly Schematic _schematic;
        private readonly ILookup<string, SchematicGate> _signalSources;
        private readonly ILookup<string, SchematicGate> _signalTargets;

        private NetlistCompiler(Schematic schematic, MessageCollector messages)
        {
            _schematic = schematic;
            _messages = messages;
            _signalSources = GroupByName(g => g.IsSignalSource);
            _signalTargets = GroupByName(g => g.IsSignalTarget);
        }

        /// <summary>Sammelt alle Fehler und Warnungen; eine Verbindungsliste gibt es nur ohne Fehler.</summary>
        public static NetlistResult Compile(ProjectDocument document)
        {
            var messages = new MessageCollector();
            var compiler = new NetlistCompiler(SchematicReader.Read(document, messages), messages);

            compiler.CheckDrivers();
            compiler.CheckSignals();
            compiler.CheckLoops();
            compiler.CheckConnections();

            return new NetlistResult(messages.HasErrors ? null : compiler.BuildNetlist(), messages.ToSortedList());
        }

        private ILookup<string, SchematicGate> GroupByName(Func<SchematicGate, bool> filter) => _schematic.Gates
            .Where(g => g.SignalName != null && filter(g))
            .ToLookup(g => g.SignalName!, SignalFlagModel.NameComparer);

        private void CheckDrivers()
        {
            foreach (var net in _schematic.Nets)
            {
                if (net.Drivers.Count > 1)
                {
                    _messages.Error(MessageCode.MultipleDrivers,
                        $"Mehrere Ausgänge sind miteinander verbunden: {JoinLabels(net.Drivers)}.", GetLocations(net.Drivers));
                }
                else if (net.Drivers.Count == 0 && !net.IsIncomplete)
                {
                    if (net.Inputs.Count > 0)
                        _messages.Warning(MessageCode.UndrivenNet, $"Leitung ohne Signalquelle an {JoinLabels(net.Inputs)}.", GetLocations(net.Inputs));
                    else
                        _messages.Warning(MessageCode.UndrivenNet, "Eine Leitung ist an kein Gatter angeschlossen.", new MessageLocation(net.PageIndex, null));
                }
            }
        }

        private void CheckSignals()
        {
            foreach (var group in _signalSources.Where(g => g.Count() > 1))
                _messages.Error(MessageCode.DuplicateSignalSource, $"Das Signal \"{group.Key}\" hat {group.Count()} Quellen, möglich ist nur eine.",
                    group.Select(g => g.Location).ToArray());

            foreach (var flag in _schematic.Gates.Where(g => g.IsFlag))
            {
                if (flag.SignalName == null)
                    _messages.Error(MessageCode.UnnamedSignal, $"{flag.Label}.", flag.Location);
                else if (flag.IsSignalTarget && !_signalSources.Contains(flag.SignalName))
                    _messages.Error(MessageCode.SignalTargetWithoutSource, $"{flag.Label}: Zu diesem Signal gibt es keine Quelle.", flag.Location);

                if (flag.IsSignalSource && IsUndriven(flag))
                    _messages.Warning(MessageCode.UndrivenSignalSource, $"{flag.Label} erhält kein Signal.", flag.Location);
            }
        }

        /// <summary>
        /// Verfolgt eine Signal-Quelle rückwärts, auch über verkettete Flaggen.
        /// Bei Stellen, die schon als Fehler gemeldet sind, gilt sie nicht als treiberlos.
        /// </summary>
        private bool IsUndriven(SchematicGate source)
        {
            var visited = new HashSet<SchematicGate> { source };
            var queue = new Queue<SchematicGate>([source]);
            while (queue.TryDequeue(out var current))
            {
                if (current.HasUncertainWiring)
                    return false;
                if (current.Nets[0] is not { } net)
                    continue;
                if (net.IsIncomplete)
                    return false;

                foreach (var driver in net.Drivers)
                {
                    if (!driver.Gate.IsSignalTarget || driver.Gate.SignalName is not { } name || !_signalSources.Contains(name))
                        return false;

                    foreach (var next in _signalSources[name])
                    {
                        if (!visited.Add(next)) // Kreis aus Flaggen
                            return false;
                        queue.Enqueue(next);
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Speicherglieder entkoppeln Ein- und Ausgang und fehlen daher im Graphen. Flaggen bleiben darin,
        /// so werden Schleifen über Seiten hinweg und Kreise nur aus Flaggen gleichermaßen gefunden.
        /// </summary>
        private void CheckLoops()
        {
            var nodes = _schematic.Gates.Where(g => g.HasValidType && !LogicGateBaseModel.IsSequentialType(g.Type)).ToList();
            var successors = nodes.ToDictionary(g => g, _ => new HashSet<SchematicGate>());
            foreach (var net in _schematic.Nets)
            {
                foreach (var driver in net.Drivers.Where(d => successors.ContainsKey(d.Gate)))
                    successors[driver.Gate].UnionWith(net.Inputs.Select(i => i.Gate).Where(successors.ContainsKey));
            }

            foreach (var source in nodes.Where(g => g.IsSignalSource && g.SignalName != null))
                successors[source].UnionWith(_signalTargets[source.SignalName!]);

            foreach (var loop in LoopFinder.Find(nodes, successors))
            {
                var gates = loop.Where(g => !g.IsFlag).ToList();
                if (gates.Count > 0)
                {
                    _messages.Error(MessageCode.CombinationalLoop,
                        $"Schleife ohne Speicherglied, sie würde die Steuerung blockieren: {string.Join(", ", gates.Select(g => g.Label))}.",
                        gates.Select(g => g.Location).ToArray());
                }
                else
                {
                    var names = loop.Select(g => $"\"{g.SignalName}\"").Distinct(SignalFlagModel.NameComparer);
                    _messages.Error(MessageCode.SignalLoop, $"Signale verweisen im Kreis aufeinander und haben keine Quelle: {string.Join(", ", names)}.",
                        loop.Select(g => g.Location).ToArray());
                }
            }
        }

        private void CheckConnections()
        {
            foreach (var gate in _schematic.Gates.Where(g => g.HasValidType && !g.IsFlag && !g.HasUncertainWiring))
            {
                var layout = gate.Layout!;
                bool lacksInput = layout.InputCount > 0 && gate.InputNets.All(n => n == null);
                bool lacksSink = layout.OutputCount > 0 && GetOutputs(gate).All(o => FindSinks(o) is { Count: 0 });

                if (IoPort.IsIoType(gate.Type))
                {
                    if (lacksInput || lacksSink)
                    {
                        // Verdrahtet und doch ohne Senke: z. B. eine Signal-Quelle ohne Ziele
                        string problem = gate.Nets[0] == null ? "ist nicht verbunden" : "wird von keinem Gatter genutzt";
                        _messages.Warning(MessageCode.UnconnectedIo, $"{gate.Label} {problem}.", gate.Location);
                    }
                    else if (gate.Type == GateType.Led && gate.Nets[0] == null)
                    {
                        _messages.Warning(MessageCode.LedWithoutEnable, $"{gate.Label}: Enable ist nicht angeschlossen, die LED bleibt immer aus.", gate.Location);
                    }

                    continue;
                }

                if (lacksInput)
                    _messages.Warning(MessageCode.GateWithoutInput, $"{gate.Label}: Kein Eingang ist angeschlossen.", gate.Location);
                if (lacksSink)
                    _messages.Warning(MessageCode.GateOutputUnused, $"{gate.Label}: Kein Ausgang wird genutzt.", gate.Location);
            }
        }

        private Netlist BuildNetlist()
        {
            var sources = _schematic.Gates
                .Where(g => !g.IsFlag)
                .SelectMany(GetOutputs)
                .Select(output => new NetlistSource(ToNetlistPin(output), Sort(FindSinks(output)!.Select(ToNetlistPin), p => p)))
                .ToList();

            return new Netlist(Sort(sources, s => s.Source));
        }

        /// <summary>
        /// Alle Gattereingänge, die ein Ausgang direkt oder über Flaggen erreicht.
        /// Null, wenn sie wegen eines schon gemeldeten Fehlers nicht feststehen.
        /// </summary>
        private List<SchematicPin>? FindSinks(SchematicPin output)
        {
            var sinks = new List<SchematicPin>();
            var visited = new HashSet<SchematicNet>();
            var queue = new Queue<SchematicPin>([output]);
            while (queue.TryDequeue(out var current))
            {
                if (current.Gate.HasUncertainWiring)
                    return null;
                if (current.Gate.Nets[current.Index] is not { } net || !visited.Add(net))
                    continue;
                if (net.IsIncomplete)
                    return null;

                foreach (var input in net.Inputs)
                {
                    if (!input.Gate.IsSignalSource)
                    {
                        sinks.Add(input);
                        continue;
                    }

                    if (input.Gate.SignalName is not { } name)
                        return null;

                    foreach (var target in _signalTargets[name])
                        queue.Enqueue(new SchematicPin(target, 0));
                }
            }

            return sinks;
        }

        private static IEnumerable<SchematicPin> GetOutputs(SchematicGate gate) =>
            Enumerable.Range(gate.Layout!.InputCount, gate.Layout.OutputCount).Select(i => new SchematicPin(gate, i));

        private static NetlistPin ToNetlistPin(SchematicPin pin) => new(pin.Gate.Type, pin.Gate.Document.Id!.Value, pin.LocalIndex);

        /// <summary>Feste Reihenfolge, damit gleiche Schaltungen unabhängig von der Zeichenreihenfolge gleiche Ergebnisse liefern.</summary>
        internal static List<T> Sort<T>(IEnumerable<T> items, Func<T, NetlistPin> getPin) => items
            .OrderBy(i => getPin(i).GateType)
            .ThenBy(i => getPin(i).GateId)
            .ThenBy(i => getPin(i).Pin)
            .ToList();

        private static string JoinLabels(IEnumerable<SchematicPin> pins) => string.Join(", ", pins.Select(p => p.Label));

        private static MessageLocation[] GetLocations(IEnumerable<SchematicPin> pins) => pins.Select(p => p.Gate.Location).Distinct().ToArray();
    }
}
