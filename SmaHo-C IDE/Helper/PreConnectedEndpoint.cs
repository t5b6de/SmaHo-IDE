using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.ViewModels.Routing;
using SmaHo_C_IDE.Views.Controls.Routing;
using System.Windows;

namespace SmaHo_C_IDE.Helper
{
    public enum EndpointKind
    {
        Pin,
        Junction,
        Segment
    }

    /// <summary>
    /// Beschreibt einen getroffenen Anschlusspunkt (Pin, bestehender Knotenpunkt oder bestehende Leitung) beim Verdrahten.
    /// </summary>
    public class PreConnectedEndpoint
    {
        public EndpointKind Kind { get; init; }
        public Point SnapPoint { get; init; }

        // Bei Kind == Pin:
        public LogicGateBaseViewModel? ViewModel { get; init; }
        public int Index { get; init; }
        public bool IsOutput { get; init; }

        // Bei Kind == Junction oder Segment:
        public MultiPolylineConnector? Net { get; init; }
        public JunctionNetNode? Junction { get; init; }
        public NetSegment? Segment { get; init; }
    }
}
