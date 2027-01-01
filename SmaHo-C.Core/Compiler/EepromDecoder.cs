using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;
using System.Buffers.Binary;
using System.Text;

namespace SmaHo_C_IDE.Compiler
{
    /// <param name="Project">
    /// Projekt mit einer Zeichnung, das alle Gatter, Zeiten, Verbindungen und Portnamen enthält, aber noch keine Anordnung:
    /// Alle Gatter liegen im Ursprung, und jede Leitung führt ohne Verlauf vom Ausgang direkt zu einem Eingang.
    /// Null, wenn die Meldungen Fehler enthalten.
    /// </param>
    /// <param name="Netlist">
    /// Dieselben Verbindungen als Graph für die automatische Anordnung, aufgebaut wie beim <see cref="NetlistCompiler"/>;
    /// null wie <paramref name="Project"/>.
    /// </param>
    public sealed record EepromDecodeResult(ProjectDocument? Project, Netlist? Netlist, IReadOnlyList<DecodeMessage> Messages);

    /// <summary>
    /// Gegenstück zu <see cref="EepromCompiler"/>: gewinnt aus einem EEPROM-Abbild die Logik zurück. Ohne gültige
    /// Formatseite wird nur ein leeres Abbild angenommen, ältere muss der Aufrufer erst mit <see cref="EepromFormat.Upgrade"/> umstellen.
    /// Die Formatseite schützt nur sich selbst, daher wird auch alles andere geprüft und im Zweifel abgelehnt, statt aus einem
    /// beschädigten Abbild einen falschen Schaltplan zu machen.
    /// </summary>
    public sealed class EepromDecoder
    {
        /// <summary>So viele Anschlüsse nennt eine Meldung höchstens.</summary>
        private const int MaxLabels = 8;

        private static readonly Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        private readonly byte[] _image;
        private readonly DecodeMessageCollector _messages = new();

        /// <summary>Gatter, deren Struktur sie als belegt ausweist, ohne Ein-/Ausgänge und MDS.</summary>
        private readonly Dictionary<(EepromTargetKind Pool, int Id), GateDocument> _typedGates = [];

        /// <summary>Gatter mit schon gemeldeten Fehlern. Verweise darauf ergeben keine Folgemeldungen.</summary>
        private readonly HashSet<(EepromTargetKind Pool, int Id)> _invalidGates = [];

        /// <summary>Null = nicht belegt.</summary>
        private readonly ListGate?[] _lists = new ListGate?[EepromLayout.ListCount];

        private EepromDecoder(byte[] image)
        {
            _image = image;
        }

        /// <summary>Verteiler mit seinen Zielen, getrennt nach Eingängen und weiteren Verteilern.</summary>
        private sealed class ListGate(int index)
        {
            public string Label { get; } = GetListLabel(index);
            public List<NetlistPin> Sinks { get; } = [];
            public HashSet<ListGate> Next { get; } = [];
            public bool IsUsed { get; set; }
        }

        /// <summary>Sammelt alle Fehler und Warnungen; ein Projekt gibt es nur ohne Fehler.</summary>
        public static EepromDecodeResult Decode(byte[] image)
        {
            var decoder = new EepromDecoder(image);
            if (image.Length != EepromLayout.Size)
            {
                decoder._messages.Error(DecodeMessageCode.InvalidSize,
                    $"Das ist kein vollständiges EEPROM-Abbild: Es hat {image.Length} Byte, nötig sind genau {EepromLayout.Size}.");
                return new EepromDecodeResult(null, null, decoder._messages.ToList());
            }

            var format = EepromFormat.Read(image);
            if (format.Kind is not (EepromFormatKind.Valid or EepromFormatKind.Empty))
            {
                decoder._messages.Error(DecodeMessageCode.InvalidFormat, format.Description);
                return new EepromDecodeResult(null, null, decoder._messages.ToList());
            }

            return decoder.Decode();
        }

        private EepromDecodeResult Decode()
        {
            ReadStandardGates();
            ReadDelays();
            ReadLists();
            var sources = ReadSources();
            CheckLists();
            CheckDrivers(sources);
            var names = ReadNames();

            if (_messages.HasErrors)
                return new EepromDecodeResult(null, null, _messages.ToList());

            var gates = CollectGates(sources);
            var netlist = BuildNetlist(gates, sources);
            return new EepromDecodeResult(BuildProject(gates, netlist, names), netlist, _messages.ToList());
        }

        private void ReadStandardGates()
        {
            for (int id = 0; id < GatePool.Get(GateType.And).Count; id++)
            {
                int address = EepromLayout.GetAddress(GateType.And, id);
                byte code = _image[address + EepromLayout.StandardTypeOffset];
                var gate = ReadGateType(EepromTargetKind.Standard, GateType.And, id, code, StandardGateModel.FindType(code),
                    ReadUInt16(address) != EepromLayout.NotConnected);
                if (gate != null)
                    _typedGates.Add((EepromTargetKind.Standard, id), gate);
            }
        }

        private void ReadDelays()
        {
            for (int id = 0; id < GatePool.Get(GateType.DelayOn).Count; id++)
            {
                int address = EepromLayout.GetAddress(GateType.DelayOn, id);
                byte code = _image[address + EepromLayout.DelayTypeOffset];
                var gate = ReadGateType(EepromTargetKind.Delay, GateType.DelayOn, id, code, DelayGateModel.FindType(code),
                    _image.AsSpan(address, EepromLayout.DelayTypeOffset).ContainsAnyExcept(EepromLayout.Unused));
                if (gate == null)
                    continue;

                ushort time1 = ReadUInt16(address + EepromLayout.DelayTime1Offset);
                ushort time2 = ReadUInt16(address + EepromLayout.DelayTime2Offset);
                if (time1 > DelayGateModel.MaxTime || time2 > DelayGateModel.MaxTime)
                {
                    // Gilt auch für eine unbenutzte zweite Zeit: Die Firmware ignoriert das Gatter dann ganz
                    _messages.Error(DecodeMessageCode.InvalidTime,
                        $"{GetLabel(gate.Type, id)}: Die Zeiten {time1} und {time2} (× 100 ms) sind unzulässig, möglich sind jeweils 0 bis {DelayGateModel.MaxTime}.");
                    _invalidGates.Add((EepromTargetKind.Delay, id));
                    continue;
                }

                // Über das Modell, damit eine unbenutzte zweite Zeit wie in der Projektdatei fehlt
                new DelayGateModel(id, gate.Type) { Time1 = time1, Time2 = time2 }.WriteSettings(gate);
                _typedGates.Add((EepromTargetKind.Delay, id), gate);
            }
        }

        /// <param name="poolType">Steht stellvertretend für alle Gatter des Pools.</param>
        /// <param name="hasData">Neben dem Typ ist etwas eingetragen.</param>
        private GateDocument? ReadGateType(EepromTargetKind pool, GateType poolType, int id, byte code, GateType? type, bool hasData)
        {
            if (type is { } known)
                return new GateDocument { Type = known, Id = id };

            if (code != EepromLayout.Unused)
            {
                _messages.Error(DecodeMessageCode.InvalidGateType, $"{GetLabel(poolType, id)}: Den Gattertyp {code} gibt es nicht.");
                _invalidGates.Add((pool, id));
            }
            else if (hasData)
            {
                WarnAboutData(GetLabel(poolType, id));
            }

            return null;
        }

        private void WarnAboutData(string label) => _messages.Warning(DecodeMessageCode.UnusedEntryWithData,
            $"{label} ist als leer gekennzeichnet, enthält aber Daten. Die Steuerung beachtet sie nicht, sie entfallen.");

        private void ReadLists()
        {
            // Erst alle anlegen, damit Verweise auf spätere Verteiler bekannt sind
            var members = new List<(int Index, int Count)>();
            for (int i = 0; i < _lists.Length; i++)
            {
                int address = EepromLayout.GetListAddress(i);
                byte count = _image[address];
                if (count is 0 or EepromLayout.Unused)
                {
                    if (_image.AsSpan(address + EepromLayout.ListMembersOffset, EepromLayout.TargetSize * EepromLayout.ListEntries)
                        .ContainsAnyExcept(EepromLayout.Unused))
                        WarnAboutData(GetListLabel(i));
                }
                else if (count > EepromLayout.ListEntries)
                {
                    _messages.Error(DecodeMessageCode.InvalidListCount,
                        $"{GetListLabel(i)}: Die Anzahl von {count} Zielen ist unzulässig, möglich sind höchstens {EepromLayout.ListEntries}.");
                    _invalidGates.Add((EepromTargetKind.List, i));
                }
                else
                {
                    _lists[i] = new ListGate(i);
                    members.Add((i, count));
                }
            }

            foreach (var (index, count) in members)
            {
                var list = _lists[index]!;
                int address = EepromLayout.GetListAddress(index) + EepromLayout.ListMembersOffset;
                for (int m = 0; m < count; m++)
                {
                    // Einträge ohne Ziel sind unschädlich, die Firmware übergeht sie
                    var (sink, next) = ReadTarget(address + (EepromLayout.TargetSize * m), list.Label);
                    if (sink is { } pin)
                        list.Sinks.Add(pin);
                    if (next != null)
                        list.Next.Add(next);
                }
            }
        }

        /// <summary>Alle verbundenen Quellen mit ihren Senken, Verteiler aufgelöst.</summary>
        private Dictionary<NetlistPin, HashSet<NetlistPin>> ReadSources()
        {
            var sources = new Dictionary<NetlistPin, HashSet<NetlistPin>>();
            foreach (var type in new[] { GateType.DIn, GateType.VIn, GateType.Mds })
            {
                for (int id = 0; id < GatePool.Get(type).Count; id++)
                    ReadOutputs(type, id);
            }

            foreach (var gate in _typedGates.Values)
                ReadOutputs(gate.Type, gate.Id!.Value);

            return sources;

            void ReadOutputs(GateType type, int id)
            {
                var layout = GatePinLayout.Get(type);
                for (int output = 0; output < layout.OutputCount; output++)
                {
                    var source = new NetlistPin(type, id, output);
                    var (sink, list) = ReadTarget(EepromLayout.GetAddress(type, id) + (EepromLayout.TargetSize * output), GetLabel(source, layout.Outputs));
                    if (sink is { } pin)
                        sources.Add(source, [pin]);
                    else if (list != null)
                        sources.Add(source, FollowLists(list));
                }
            }
        }

        /// <summary>
        /// Jeder Verteiler wird je Quelle nur einmal besucht. Sonst liefe ein Kreis endlos, und auch ohne Kreis vervielfachten
        /// sich die Wege, wenn viele Einträge auf denselben nächsten Verteiler zeigen.
        /// </summary>
        private static HashSet<NetlistPin> FollowLists(ListGate first)
        {
            var sinks = new HashSet<NetlistPin>();
            var visited = new HashSet<ListGate> { first };
            var queue = new Queue<ListGate>([first]);
            while (queue.TryDequeue(out var list))
            {
                list.IsUsed = true;
                sinks.UnionWith(list.Sinks);
                foreach (var next in list.Next.Where(visited.Add))
                    queue.Enqueue(next);
            }

            return sinks;
        }

        /// <summary>Liest ein Ziel und meldet es, wenn es dort nichts gibt. Beide Angaben null = nicht verbunden oder fehlerhaft.</summary>
        private (NetlistPin? Sink, ListGate? List) ReadTarget(int address, string sourceLabel)
        {
            ushort inputId = ReadUInt16(address);
            var target = EepromLayout.ParseInputId(inputId);
            var (kind, index, pin) = target;
            if (_invalidGates.Contains((kind, index)))
                return default;

            switch (kind)
            {
                case EepromTargetKind.NotConnected:
                    return default;
                case EepromTargetKind.Output:
                    return (new NetlistPin(GateType.DOut, index, 0), null);
                case EepromTargetKind.VirtualOutput:
                    return (new NetlistPin(GateType.VOut, index, 0), null);
                case EepromTargetKind.Mds:
                    return GetSink(GateType.Mds);
                case EepromTargetKind.Led:
                    return GetSink(GateType.Led);
                case EepromTargetKind.Standard:
                case EepromTargetKind.Delay:
                    return _typedGates.TryGetValue((kind, index), out var gate)
                        ? GetSink(gate.Type)
                        : Fail($"{GetLabel(kind == EepromTargetKind.Standard ? GateType.And : GateType.DelayOn, index)} ist nicht belegt");
                case EepromTargetKind.List:
                    return _lists[index] is { } list ? (null, list) : Fail($"{GetListLabel(index)} ist nicht belegt");
                default:
                    return Fail("diese Adresse gibt es nicht");
            }

            (NetlistPin?, ListGate?) GetSink(GateType type) => pin < GatePinLayout.Get(type).InputCount
                ? (new NetlistPin(type, index, pin), null)
                : Fail($"{GetLabel(type, index)} hat keinen Eingang mit der Nummer {pin}");

            (NetlistPin?, ListGate?) Fail(string reason)
            {
                _messages.Error(DecodeMessageCode.InvalidTarget, $"{sourceLabel}: Das Ziel 0x{inputId:X4} ist ungültig, {reason}.");
                return default;
            }
        }

        private void CheckLists()
        {
            var lists = _lists.OfType<ListGate>().ToList();
            foreach (var loop in LoopFinder.Find(lists, lists.ToDictionary(l => l, l => l.Next)))
            {
                _messages.Error(DecodeMessageCode.ListLoop, loop.Count == 1
                    ? $"{loop[0].Label} zeigt auf sich selbst. Das würde die Steuerung blockieren."
                    : $"Verteiler zeigen im Kreis aufeinander: {JoinLabels(loop.Select(l => l.Label))}. Das würde die Steuerung blockieren.");
            }

            // Nach einem Fehler kann die Quelle eines Verteilers unbekannt sein
            foreach (var list in lists.Where(l => !l.IsUsed && !_messages.HasErrors))
                _messages.Warning(DecodeMessageCode.UnusedList, $"{list.Label} wird von keiner Quelle angesteuert und entfällt.");
        }

        /// <summary>Teilen sich mehrere Quellen einen Verteiler, ergeben alle seine Ziele zusammen eine Meldung.</summary>
        private void CheckDrivers(Dictionary<NetlistPin, HashSet<NetlistPin>> sources)
        {
            var conflicts = NetlistCompiler.Sort(sources, s => s.Key)
                .SelectMany(s => s.Value.Select(sink => (Sink: sink, Source: GetLabel(s.Key, GatePinLayout.Get(s.Key.GateType).Outputs))))
                .GroupBy(c => c.Sink, c => c.Source)
                .Where(g => g.Count() > 1)
                .GroupBy(g => string.Join('\n', g), g => g);

            foreach (var conflict in conflicts)
            {
                var sinks = NetlistCompiler.Sort(conflict.Select(g => g.Key), p => p).Select(p => GetLabel(p, GatePinLayout.Get(p.GateType).Inputs));
                _messages.Error(DecodeMessageCode.MultipleDrivers,
                    $"Mehrere Quellen steuern denselben Eingang an: {JoinLabels(conflict.First())} führen zu {JoinLabels(sinks)}.");
            }
        }

        private List<IoNameDocument> ReadNames()
        {
            var names = new IoNameTable();
            foreach (var type in Enum.GetValues<GateType>().Where(IoPort.HasNames))
            {
                for (int id = 0; id < IoPort.GetCount(type); id++)
                {
                    // Ein Name darf alle Bytes belegen, sonst endet er am ersten 0x00
                    ReadOnlySpan<byte> bytes = _image.AsSpan(EepromLayout.GetNameAddress(type, id), IoPort.MaxNameBytes);
                    if (bytes[0] == EepromLayout.Unused)
                        continue;
                    if (bytes.IndexOf((byte)0) is >= 0 and int end)
                        bytes = bytes[..end];

                    // Ein Name ist entbehrlich, die Logik soll daran nicht scheitern
                    string? error;
                    try
                    {
                        string name = StrictUtf8.GetString(bytes);
                        error = IoPort.ValidateName(name);
                        if (error == null)
                            names.SetName(type, id, name);
                    }
                    catch (DecoderFallbackException)
                    {
                        error = "Der Name ist nicht lesbar (kein UTF-8).";
                    }

                    if (error != null)
                        _messages.Warning(DecodeMessageCode.InvalidName, $"{IoPort.GetLabel(type, id)}: {error} Er entfällt.");
                }
            }

            return names.Export();
        }

        /// <summary>
        /// Gatter mit Typ sind immer vorhanden, Ein-/Ausgänge und MDS nur, wenn sie verbunden sind: Unbenutzte lassen
        /// sich im Abbild nicht erkennen.
        /// </summary>
        private List<GateDocument> CollectGates(Dictionary<NetlistPin, HashSet<NetlistPin>> sources)
        {
            var connected = sources.Where(s => s.Value.Count > 0).SelectMany(s => s.Value.Prepend(s.Key))
                .Where(p => IoPort.IsIoType(p.GateType) || p.GateType == GateType.Mds)
                .Select(p => (p.GateType, p.GateId))
                .Distinct()
                .Select(p => new GateDocument { Type = p.GateType, Id = p.GateId });

            var gates = _typedGates.Values.Concat(connected).OrderBy(g => g.Type).ThenBy(g => g.Id).ToList();
            for (int key = 0; key < gates.Count; key++)
                gates[key].Key = key;

            return gates;
        }

        private static Netlist BuildNetlist(List<GateDocument> gates, Dictionary<NetlistPin, HashSet<NetlistPin>> sources) => new(gates
            .SelectMany(g => Enumerable.Range(0, GatePinLayout.Get(g.Type).OutputCount).Select(output => new NetlistPin(g.Type, g.Id!.Value, output)))
            .Select(source => new NetlistSource(source, NetlistCompiler.Sort(sources.GetValueOrDefault(source) ?? [], p => p)))
            .ToList());

        private static ProjectDocument BuildProject(List<GateDocument> gates, Netlist netlist, List<IoNameDocument> names)
        {
            var project = ProjectDocument.CreateEmpty();
            project.IoNames = names;
            project.Pages[0].Gates = gates;

            var keys = gates.ToDictionary(g => (g.Type, g.Id!.Value), g => g.Key);
            foreach (var (source, sinks) in netlist.Sources.Where(s => s.Sinks.Count > 0))
            {
                int outputPin = GatePinLayout.Get(source.GateType).InputCount + source.Pin;
                project.Pages[0].Nets.Add(new NetDocument
                {
                    Segments = sinks.Select(sink => new SegmentDocument
                    {
                        From = GetEndpoint(source, outputPin),
                        To = GetEndpoint(sink, sink.Pin)
                    }).ToList()
                });
            }

            return project;

            EndpointDocument GetEndpoint(NetlistPin pin, int index) => new() { Gate = keys[(pin.GateType, pin.GateId)], Pin = index };
        }

        private ushort ReadUInt16(int address) => BinaryPrimitives.ReadUInt16LittleEndian(_image.AsSpan(address, EepromLayout.TargetSize));

        private static string GetLabel(GateType type, int id) => $"{GatePool.Get(type).Prefix}{id}";

        /// <summary>Mit Pinnamen, sofern das Gatter auf dieser Seite mehrere Anschlüsse hat.</summary>
        private static string GetLabel(NetlistPin pin, IReadOnlyList<string> pinNames) =>
            GetLabel(pin.GateType, pin.GateId) + (pinNames.Count > 1 ? $" ({pinNames[pin.Pin]})" : string.Empty);

        private static string GetListLabel(int index) => $"Verteiler {index}";

        private static string JoinLabels(IEnumerable<string> labels)
        {
            var all = labels.ToList();
            return string.Join(", ", all.Take(MaxLabels)) + (all.Count > MaxLabels ? $" und {all.Count - MaxLabels} weitere" : string.Empty);
        }
    }
}
