using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.Compiler
{
    /// <summary>
    /// Liest Gatter und Netze aus dem Projektmodell und prüft dabei Typen, IDs, Zeiten und Verweise.
    /// Fehlerhafte Teile werden gemeldet und ausgelassen, damit der Rest weiter geprüft werden kann.
    /// </summary>
    internal sealed class SchematicReader
    {
        private readonly MessageCollector _messages;
        private readonly List<SchematicGate> _gates = [];
        private readonly List<SchematicNet> _nets = [];

        private SchematicReader(MessageCollector messages)
        {
            _messages = messages;
        }

        public static Schematic Read(ProjectDocument document, MessageCollector messages)
        {
            var reader = new SchematicReader(messages);
            for (int i = 0; i < document.Pages.Count; i++)
                reader.ReadNets(document.Pages[i], i, reader.ReadGates(document.Pages[i], i));

            reader.CheckDuplicateIds();
            return new Schematic(reader._gates, reader._nets);
        }

        private Dictionary<int, SchematicGate> ReadGates(PageDocument page, int pageIndex)
        {
            var gatesByKey = new Dictionary<int, SchematicGate>();
            foreach (var document in page.Gates)
            {
                var gate = new SchematicGate(document, pageIndex);
                _gates.Add(gate);

                if (!gatesByKey.TryAdd(document.Key, gate))
                {
                    _messages.Error(MessageCode.InvalidReference,
                        $"{gate.Label}: Der Gatterverweis {document.Key} ist in der Zeichnung mehrfach vorhanden, Leitungen sind nicht eindeutig zuzuordnen.", gate.Location);
                    gate.HasUncertainWiring = true;
                    gatesByKey[document.Key].HasUncertainWiring = true;
                }

                if (!gate.HasValidType)
                {
                    _messages.Error(MessageCode.InvalidGateType, "Gatter ohne gültigen Typ.", gate.Location);
                    continue;
                }

                CheckId(gate);
                CheckTimes(gate);
            }

            return gatesByKey;
        }

        private void CheckId(SchematicGate gate)
        {
            int? id = gate.Document.Id;
            if (gate.IsFlag)
            {
                if (id != null)
                    _messages.Error(MessageCode.InvalidId, $"{gate.Label}: Signal-Flaggen haben keine ID.", gate.Location);
            }
            else if (id == null)
            {
                _messages.Error(MessageCode.InvalidId, $"{gate.Label}: Die ID fehlt.", gate.Location);
            }
            else if (!HasIdInRange(gate))
            {
                _messages.Error(MessageCode.InvalidId,
                    $"{gate.Label}: Die ID {id} gibt es auf dem Controller nicht, möglich sind 0 bis {GatePool.Get(gate.Type).Count - 1}.", gate.Location);
            }
        }

        private static bool HasIdInRange(SchematicGate gate) =>
            gate.Document.Id is int id && id >= 0 && id < GatePool.Get(gate.Type).Count;

        private void CheckDuplicateIds()
        {
            var duplicates = _gates
                .Where(g => g.HasValidType && !g.IsFlag && HasIdInRange(g))
                .GroupBy(g => (GatePool.Get(g.Type), g.Document.Id))
                .Where(g => g.Count() > 1);

            foreach (var group in duplicates)
                _messages.Error(MessageCode.DuplicateId, $"{group.First().Label} ist {group.Count()}-mal vorhanden, jede ID darf nur einmal vorkommen.",
                    group.Select(g => g.Location).ToArray());
        }

        private void CheckTimes(SchematicGate gate)
        {
            if (!DelayGateModel.IsDelayType(gate.Type))
                return;

            var model = new DelayGateModel(LogicGateBaseModel.PlaceholderId, gate.Type);
            Check(gate.Document.Time1, model.Time1Label);
            if (model.UsesTime2) // sonst wird die Angabe wie beim Laden nicht beachtet
                Check(gate.Document.Time2, model.Time2Label);

            void Check(ushort? time, string name)
            {
                if (time > DelayGateModel.MaxTime)
                    _messages.Error(MessageCode.InvalidTime,
                        $"{gate.Label}: {name} ist mit {time} × 100 ms zu lang, möglich sind 0 bis {DelayGateModel.MaxTime}.", gate.Location);
            }
        }

        /// <summary>Anschluss (<paramref name="Gate"/> gesetzt) oder Verzweigungspunkt eines Netzes.</summary>
        private readonly record struct Node(SchematicGate? Gate, int NetIndex, int Index);

        /// <summary>
        /// Fasst zusammen, was elektrisch verbunden ist, statt der Einteilung der Datei zu vertrauen:
        /// Mehrere Netze an einem Anschluss sind ein gemeinsames Netz.
        /// </summary>
        private void ReadNets(PageDocument page, int pageIndex, Dictionary<int, SchematicGate> gates)
        {
            var neighbors = new Dictionary<Node, List<Node>>();
            var incomplete = new HashSet<Node>();

            for (int netIndex = 0; netIndex < page.Nets.Count; netIndex++)
            {
                var net = page.Nets[netIndex];
                foreach (var junction in net.Junctions)
                {
                    if (!neighbors.TryAdd(new Node(null, netIndex, junction.Key), []))
                        _messages.Error(MessageCode.InvalidReference,
                            $"Der Verzweigungspunkt {junction.Key} ist in einem Netz mehrfach vorhanden.", new MessageLocation(pageIndex, null));
                }

                var reported = new HashSet<(int?, int?, int?)>();
                foreach (var segment in net.Segments)
                {
                    var from = Resolve(segment.From, segment.To, netIndex, reported);
                    var to = Resolve(segment.To, segment.From, netIndex, reported);
                    if (from is Node a && to is Node b)
                    {
                        neighbors[a].Add(b);
                        neighbors[b].Add(a);
                    }
                    else if ((from ?? to) is Node known)
                    {
                        incomplete.Add(known);
                    }
                }
            }

            BuildNets(neighbors, incomplete, pageIndex);

            Node? Resolve(EndpointDocument endpoint, EndpointDocument other, int netIndex, HashSet<(int?, int?, int?)> reported)
            {
                if (endpoint is { Junction: int junctionKey, Gate: null, Pin: null })
                {
                    var node = new Node(null, netIndex, junctionKey);
                    if (neighbors.ContainsKey(node))
                        return node;

                    return Fail(MessageCode.InvalidReference, $"Eine Leitung verweist auf den unbekannten Verzweigungspunkt {junctionKey}.", OtherEnd());
                }

                if (endpoint is not { Junction: null, Gate: int gateKey, Pin: int pin })
                    return Fail(MessageCode.InvalidReference, "Ein Leitungsende ist weder ein Anschluss noch ein Verzweigungspunkt.", OtherEnd());

                if (!gates.TryGetValue(gateKey, out var gate))
                    return Fail(MessageCode.InvalidReference, $"Eine Leitung verweist auf das unbekannte Gatter {gateKey}.", OtherEnd());

                if (!gate.HasValidType)
                    return null; // Anschlüsse unbekannt, der Typ ist schon gemeldet

                if (pin < 0 || pin >= gate.Nets.Length)
                {
                    gate.HasUncertainWiring = true;
                    return Fail(MessageCode.UnknownPin, $"{gate.Label}: Eine Leitung führt zu einem Anschluss, den es nicht gibt (Index {pin}).", gate.Location);
                }

                var pinNode = new Node(gate, -1, pin);
                neighbors.TryAdd(pinNode, []);
                return pinNode;

                // Das andere Ende hilft beim Auffinden der fehlerhaften Leitung
                MessageLocation OtherEnd() => new(pageIndex, other.Gate is int key && gates.ContainsKey(key) ? key : null);

                Node? Fail(MessageCode code, string text, MessageLocation location)
                {
                    if (reported.Add((endpoint.Gate, endpoint.Pin, endpoint.Junction)))
                        _messages.Error(code, text, location);
                    return null;
                }
            }
        }

        private void BuildNets(Dictionary<Node, List<Node>> neighbors, HashSet<Node> incomplete, int pageIndex)
        {
            var visited = new HashSet<Node>();
            foreach (var start in neighbors.Keys)
            {
                if (!visited.Add(start))
                    continue;

                var net = new SchematicNet(pageIndex);
                _nets.Add(net);
                var queue = new Queue<Node>([start]);
                while (queue.TryDequeue(out var node))
                {
                    net.IsIncomplete |= incomplete.Contains(node);
                    if (node.Gate is { } gate)
                    {
                        var pin = new SchematicPin(gate, node.Index);
                        (pin.IsInput ? net.Inputs : net.Drivers).Add(pin);
                        gate.Nets[node.Index] = net;
                    }

                    foreach (var next in neighbors[node])
                    {
                        if (visited.Add(next))
                            queue.Enqueue(next);
                    }
                }
            }
        }
    }
}
