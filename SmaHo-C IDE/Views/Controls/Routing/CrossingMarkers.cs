using SmaHo_C_IDE.ViewModels.Routing;
using System.Windows.Threading;

namespace SmaHo_C_IDE.Views.Controls.Routing
{
    /// <summary>
    /// Hält die Bögen an den Leitungskreuzungen einer Seite aktuell. Alle Änderungen eines Bedienschritts (z. B. einer
    /// Mausbewegung mit vielen Leitungen) führen zu einer einzigen Berechnung, die noch vor dem nächsten Zeichnen läuft.
    /// </summary>
    public sealed class CrossingMarkers
    {
        private readonly IReadOnlyList<MultiPolylineConnector> _nets;
        private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
        private bool _isPending;

        /// <param name="nets">Laufend aktuelle Liste aller Netze der Seite.</param>
        public CrossingMarkers(IReadOnlyList<MultiPolylineConnector> nets)
        {
            _nets = nets;
        }

        public void Invalidate()
        {
            if (_isPending)
                return;

            _isPending = true;

            // Höher als Render, sonst wären die Bögen beim Ziehen ein Bild lang verschwunden
            _dispatcher.BeginInvoke(DispatcherPriority.DataBind, Update);
        }

        private void Update()
        {
            _isPending = false;

            // Stabil sortiert; bei gleichem Alter zählt die Reihenfolge der Netze, die auch die Projektdatei festhält
            var wires = _nets
                .SelectMany(net => net.Lines, (net, line) => (Net: net, Line: line))
                .OrderBy(w => w.Line.Segment.DrawOrder)
                .ToList();

            var hops = WireCrossings.FindHops(wires.Select(w => new WireRoute(w.Net, w.Line.Route)).ToList());
            for (int i = 0; i < wires.Count; i++)
                wires[i].Line.SetHops(hops[i]);
        }
    }
}
