using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.Layout
{
    /// <summary>
    /// Setzt die waagerechten und senkrechten Stücke eines Netzes zu Leitungen zusammen. An jedem Punkt mit mindestens drei
    /// Richtungen entsteht ein Verzweigungspunkt.
    /// </summary>
    internal sealed class WireBuilder
    {
        private readonly Dictionary<(int X, int Y), List<(int X, int Y)>> _neighbours = [];
        private readonly Dictionary<(int X, int Y), EndpointDocument> _pins = [];
        private (int X, int Y)? _start;

        /// <summary>Der zuerst genannte Anschluss ist der Anfang der Leitungen.</summary>
        public void AddPin(int x, int y, int gate, int pin)
        {
            _start ??= (x, y);
            _pins.Add((x, y), new EndpointDocument { Gate = gate, Pin = pin });
        }

        public void AddLine((int X, int Y) from, (int X, int Y) to)
        {
            if (from == to)
                return;

            Connect(from, to);
            Connect(to, from);

            void Connect((int, int) point, (int, int) neighbour)
            {
                if (!_neighbours.TryGetValue(point, out var list))
                    _neighbours.Add(point, list = []);
                list.Add(neighbour);
            }
        }

        public NetDocument Build()
        {
            var net = new NetDocument();
            var ends = new Dictionary<(int X, int Y), EndpointDocument>(_pins);
            var open = new Queue<((int X, int Y) From, (int X, int Y) Next)>();
            foreach (var next in _neighbours[_start!.Value])
                open.Enqueue((_start.Value, next));

            // Das Netz ist ein Baum, jede Leitung wird also genau einmal von der Quelle aus erreicht
            while (open.TryDequeue(out var branch))
            {
                var points = new List<(int X, int Y)> { branch.From };
                var (previous, point) = branch;
                while (!IsEnd(point))
                {
                    var next = _neighbours[point].Find(p => p != previous);
                    bool isStraight = (previous.X == point.X && point.X == next.X) || (previous.Y == point.Y && point.Y == next.Y);
                    if (!isStraight)
                        points.Add(point);
                    (previous, point) = (point, next);
                }

                points.Add(point);
                if (!ends.TryGetValue(point, out var end))
                {
                    end = new EndpointDocument { Junction = net.Junctions.Count };
                    ends.Add(point, end);
                    net.Junctions.Add(new JunctionDocument { Key = net.Junctions.Count, X = point.X, Y = point.Y });
                    foreach (var next in _neighbours[point].Where(p => p != previous))
                        open.Enqueue((point, next));
                }

                net.Segments.Add(new SegmentDocument
                {
                    From = Copy(ends[branch.From]),
                    To = Copy(end),
                    Points = points.Select(p => new PointDocument(p.X, p.Y)).ToList()
                });
            }

            return net;

            bool IsEnd((int, int) point) => _pins.ContainsKey(point) || _neighbours[point].Count > 2;

            static EndpointDocument Copy(EndpointDocument end) => new() { Gate = end.Gate, Pin = end.Pin, Junction = end.Junction };
        }
    }
}
