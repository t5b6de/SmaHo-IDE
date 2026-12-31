using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Layout;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.V1
{
    /// <summary>Eine umgewandelte Funktion: alle Eingänge einer Gruppe oder eines MDS.</summary>
    public sealed class V1Function
    {
        public required V1InputType Type { get; init; }

        /// <summary>Taster bzw. Schalter, beim MDS die Modus-Taster.</summary>
        public required IReadOnlyList<V1Input> Buttons { get; init; }

        /// <summary>Nur beim MDS; null = der Signaleingang bleibt offen.</summary>
        public V1Input? Signal { get; init; }

        public V1Mds? Mds { get; init; }

        /// <summary>Beim MDS drei Gruppen in der Reihenfolge Out, On, Off, sonst eine.</summary>
        public required IReadOnlyList<V1Group> Groups { get; init; }

        /// <summary>Bezeichnung des Gatters im Schaltplan, das die Ausgänge ansteuert.</summary>
        public string GateLabel { get; set; } = string.Empty;

        public IEnumerable<V1Input> Inputs => Signal == null ? Buttons : Buttons.Prepend(Signal);

        /// <summary>Ausgänge, die es im Schaltplan gibt, auch bei doppelter Angabe nur einmal.</summary>
        public static IEnumerable<int> GetOutputs(V1Group group) => (group.Outputs ?? []).Where(o => o < V1Converter.OutputCount).Distinct();
    }

    /// <param name="Project">Null, wenn es Fehler gibt.</param>
    /// <param name="Warnings">Meldungen der Schaltplanprüfung.</param>
    public sealed record V1Result(ProjectDocument? Project, IReadOnlyList<V1Function> Functions, IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings);

    /// <summary>
    /// Macht aus der Konfiguration von Firmware 1.20 einen Schaltplan. Was sich nicht genau übertragen lässt, wird abgelehnt.
    /// </summary>
    public sealed class V1Converter
    {
        /// <summary>Ausgänge darüber sind Platzhalter ohne Hardware.</summary>
        public const int OutputCount = 128;

        private readonly V1Dump _dump;
        private readonly List<string> _errors = [];
        private readonly PageDocument _page = new();
        private readonly Dictionary<(GateType, int), GateDocument> _ports = [];
        private int _standardGates;
        private int _delays;

        private V1Converter(V1Dump dump)
        {
            _dump = dump;
        }

        public static V1Result Convert(V1Dump dump) => new V1Converter(dump).Convert();

        private V1Result Convert()
        {
            var functions = ReadFunctions();
            CheckOutputs(functions);
            if (_errors.Count > 0)
                return new V1Result(null, functions, _errors, []);

            foreach (var function in functions)
                Build(function);

            // Der Umweg über das Abbild liefert die Eingaben für die Anordnung und prüft zugleich das Ergebnis
            var compiled = EepromCompiler.Compile(new ProjectDocument { IoNames = GetNames(), Pages = [_page] });
            if (compiled.Image == null)
                return Fail(compiled.Messages.Select(m => m.Text));
            var decoded = EepromDecoder.Decode(compiled.Image);
            if (decoded.Project == null)
                return Fail(decoded.Messages.Select(m => m.Text));

            var project = AutoLayout.Arrange(decoded.Project, decoded.Netlist!);
            var check = EepromCompiler.Compile(project);
            return check.Image != null && check.Image.AsSpan().SequenceEqual(compiled.Image)
                ? new V1Result(project, functions, [], check.Messages.Select(m => m.Text).ToList())
                : Fail(["Der angeordnete Schaltplan entspricht nicht der umgewandelten Schaltung."]);

            V1Result Fail(IEnumerable<string> errors) => new(null, functions, errors.ToList(), []);
        }

        /// <summary>Geordnet nach dem niedrigsten Eingang.</summary>
        private List<V1Function> ReadFunctions()
        {
            var functions = new List<V1Function>();
            var used = _dump.Inputs.Where(i => i.Type != V1InputType.Unconfigured);
            foreach (var inputs in used.GroupBy(i => (IsMds: i.Type is V1InputType.MdsMode or V1InputType.MdsSignal, i.Target)))
            {
                var function = inputs.Key.IsMds ? ReadMds(inputs.Key.Target, [.. inputs]) : ReadGroup(inputs.Key.Target, [.. inputs]);
                if (function != null)
                    functions.Add(function);
            }

            return functions;
        }

        private V1Function? ReadGroup(int index, List<V1Input> inputs)
        {
            var group = _dump.Groups[index];
            string label = $"Gruppe {index} ({JoinInputs(inputs)})";
            var unsupported = inputs.Where(i => i.Type is not (V1InputType.Button or V1InputType.DelayButton or V1InputType.BlinkSwitch)).ToList();
            foreach (var input in unsupported)
            {
                _errors.Add($"Eingang I{input.Index}: Die Funktion {GetTypeName(input.Type)} wird nicht unterstützt.");
            }

            if (unsupported.Count > 0)
                return null;

            var type = inputs[0].Type;
            if (inputs.Exists(i => i.Type != type))
                return Fail("Eingänge mit verschiedenen Funktionen steuern dieselbe Gruppe.");
            if (group.Outputs == null)
                return Fail("Die Gruppe ist nicht eingerichtet, die Eingänge wären wirkungslos.");
            if (type != V1InputType.Button)
            {
                if (group.OnTime == 0 || group.OffTime == 0)
                    return Fail("Ein- oder Ausschaltzeit ist 0, die Eingänge wären in Firmware 1.20 wirkungslos.");
                if (group.OnTime > DelayGateModel.MaxTime || group.OffTime > DelayGateModel.MaxTime)
                    return Fail($"Die Zeiten {group.OnTime} und {group.OffTime} (× 100 ms) sind zu lang, möglich sind höchstens {DelayGateModel.MaxTime}.");
            }

            if (type == V1InputType.BlinkSwitch && inputs.Count > 1)
                return Fail("Mehrere Blinkschalter für eine Gruppe werden nicht unterstützt.");

            return new V1Function { Type = type, Buttons = inputs, Groups = [group] };

            V1Function? Fail(string reason)
            {
                _errors.Add($"{label}: {reason}");
                return null;
            }
        }

        private V1Function? ReadMds(int index, List<V1Input> inputs)
        {
            string label = $"MDS {index} ({JoinInputs(inputs)})";
            if (index >= V1Dump.MdsCount)
                return Fail("Dieses MDS gibt es nicht.");

            var mds = _dump.Mds[index];
            var signals = inputs.Where(i => i.Type == V1InputType.MdsSignal).ToList();
            if (mds.StartMode != 0)
                return Fail(mds.IsConfigured ? $"Der Startmodus {mds.StartMode} wird nicht unterstützt, nur AUTO." : "Das MDS ist nicht eingerichtet.");
            if (signals.Count > 1)
                return Fail("Mehrere Signaleingänge an einem MDS werden nicht unterstützt.");

            V1Group[] groups = [_dump.Groups[mds.Output], _dump.Groups[mds.LedA], _dump.Groups[mds.LedB]];
            if (Array.Find(groups, g => g.Outputs == null) is { } missing)
                return Fail($"Die Gruppe {missing.Index} ist nicht eingerichtet.");
            if (groups[1].Outputs!.Count != groups[2].Outputs!.Count)
                return Fail("Die beiden LED-Gruppen haben verschieden viele Ausgänge, die Modus-Taster wären in Firmware 1.20 wirkungslos.");

            return new V1Function
            {
                Type = V1InputType.MdsMode,
                Buttons = inputs.Where(i => i.Type == V1InputType.MdsMode).ToList(),
                Signal = signals.FirstOrDefault(),
                Mds = mds,
                Groups = groups
            };

            V1Function? Fail(string reason)
            {
                _errors.Add($"{label}: {reason}");
                return null;
            }
        }

        private void CheckOutputs(List<V1Function> functions)
        {
            var conflicts = functions
                .SelectMany(f => f.Groups.SelectMany(g => V1Function.GetOutputs(g).Select(o => (Output: o, Group: g.Index))))
                .GroupBy(o => o.Output, o => o.Group)
                .Where(o => o.Count() > 1)
                .OrderBy(o => o.Key);
            foreach (var conflict in conflicts)
                _errors.Add($"Ausgang Q{conflict.Key} hat mehrere Funktionen (Gruppen {string.Join(", ", conflict)}). Das wird nicht unterstützt.");
        }

        private void Build(V1Function function)
        {
            GateDocument gate;
            switch (function.Type)
            {
                case V1InputType.Button:
                    var button = JoinButtons(function.Buttons);
                    gate = AddStandard(GateType.TFlipFlop);
                    Wire(button, In(gate, 0));
                    break;

                case V1InputType.DelayButton:
                    gate = AddDelay(GateType.DelayTriggerPulse, function.Groups[0]);
                    Wire(JoinButtons(function.Buttons), In(gate, 0));
                    break;

                case V1InputType.BlinkSwitch:
                    // Selbsthaltung: Auch ein kurzer Tastendruck ergibt die volle Einschaltzeit
                    var and = AddStandard(GateType.And);
                    var not = AddStandard(GateType.Not);
                    gate = AddStandard(GateType.RSFlipFlop);
                    var delay = AddDelay(GateType.DelayOnOff, function.Groups[0]);
                    Wire(Out(GetPort(GateType.DIn, function.Buttons[0].Index)), In(and, 0));
                    Wire(Out(not), In(and, 1));
                    Wire(Out(and), In(gate, 0));
                    Wire(Out(delay), In(not, 0), In(gate, 1));
                    Wire(Out(gate), [In(delay, 0), .. GetOutputPins(function.Groups[0])]);
                    function.GateLabel = GetLabel(gate);
                    return;

                case V1InputType.MdsMode:
                    // Gleiche Nummer wie bisher
                    gate = Add(GateType.Mds, function.Mds!.Index);
                    if (function.Signal != null)
                        Wire(Out(GetPort(GateType.DIn, function.Signal.Index)), In(gate, 0));
                    if (function.Buttons.Count > 0)
                        Wire(JoinButtons(function.Buttons), In(gate, 1));
                    Wire(Out(gate, "Out"), GetOutputPins(function.Groups[0]));
                    Wire(Out(gate, "On"), GetOutputPins(function.Groups[1]));
                    Wire(Out(gate, "Off"), GetOutputPins(function.Groups[2]));
                    function.GateLabel = GetLabel(gate);
                    return;

                default:
                    throw new InvalidOperationException();
            }

            Wire(Out(gate), GetOutputPins(function.Groups[0]));
            function.GateLabel = GetLabel(gate);
        }

        /// <summary>Verknüpft alle Taster mit OR, bei mehr als vier hintereinander.</summary>
        private EndpointDocument JoinButtons(IReadOnlyList<V1Input> buttons)
        {
            var sources = buttons.Select(b => Out(GetPort(GateType.DIn, b.Index))).ToList();
            while (sources.Count > 1)
            {
                var or = AddStandard(GateType.Or);
                int count = Math.Min(4, sources.Count);
                for (int i = 0; i < count; i++)
                    Wire(sources[i], In(or, i));
                sources.RemoveRange(0, count);
                sources.Insert(0, Out(or));
            }

            return sources[0];
        }

        private EndpointDocument[] GetOutputPins(V1Group group) =>
            V1Function.GetOutputs(group).Select(o => In(GetPort(GateType.DOut, o), 0)).ToArray();

        private GateDocument GetPort(GateType type, int id)
        {
            if (!_ports.TryGetValue((type, id), out var gate))
                _ports.Add((type, id), gate = Add(type, id));
            return gate;
        }

        private GateDocument AddStandard(GateType type) => Add(type, _standardGates++);

        private GateDocument AddDelay(GateType type, V1Group times)
        {
            var gate = Add(type, _delays++);
            gate.Time1 = times.OnTime;
            gate.Time2 = times.OffTime;
            return gate;
        }

        private GateDocument Add(GateType type, int id)
        {
            var gate = new GateDocument { Key = _page.Gates.Count, Type = type, Id = id };
            _page.Gates.Add(gate);
            return gate;
        }

        private void Wire(EndpointDocument source, params EndpointDocument[] sinks)
        {
            if (sinks.Length > 0)
                _page.Nets.Add(new NetDocument { Segments = sinks.Select(s => new SegmentDocument { From = source, To = s }).ToList() });
        }

        private static EndpointDocument In(GateDocument gate, int pin) => new() { Gate = gate.Key, Pin = pin };

        private static EndpointDocument Out(GateDocument gate, string? name = null)
        {
            var layout = GatePinLayout.Get(gate.Type);
            return new EndpointDocument { Gate = gate.Key, Pin = layout.InputCount + (name == null ? 0 : layout.Outputs.ToList().IndexOf(name)) };
        }

        private List<IoNameDocument> GetNames() => _dump.Inputs.Select(i => (Type: GateType.DIn, Id: i.Index, i.Name))
            .Concat(_dump.OutputNames.Take(OutputCount).Select((name, id) => (Type: GateType.DOut, Id: id, Name: name)))
            .Where(n => n.Name != null)
            .Select(n => new IoNameDocument { Type = n.Type, Id = n.Id, Name = NameShortener.Shorten(n.Name!) })
            .ToList();

        private static string GetLabel(GateDocument gate) => $"{GatePool.Get(gate.Type).Prefix}{gate.Id}";

        private static string JoinInputs(IEnumerable<V1Input> inputs) => string.Join(", ", inputs.Select(i => $"I{i.Index}"));

        private static string GetTypeName(V1InputType type) => Enum.IsDefined(type) ? $"{type} (0x{(byte)type:X2})" : $"0x{(byte)type:X2}";
    }
}
