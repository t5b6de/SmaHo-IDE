using System.ComponentModel;
using System.Windows;

namespace SmaHo_C_IDE.ViewModels.Routing
{
    /// <summary>
    /// Basisknoten innerhalb eines elektrischen Netzes (Pin eines Gatters oder Verzweigungspunkt).
    /// </summary>
    public abstract class NetNode : INotifyPropertyChanged, IDisposable
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public abstract Point Position { get; }

        protected void RaisePositionChanged()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Position)));
        }

        public virtual void Dispose()
        {
        }
    }

    /// <summary>
    /// Netz-Knoten, der fest an einen Ein- oder Ausgangs-Pin eines Gatters gebunden ist.
    /// </summary>
    public sealed class PinNetNode : NetNode
    {
        public LogicGateBaseViewModel Gate { get; }
        public int AnchorIndex { get; }
        public bool IsOutput { get; }

        public override Point Position => Gate.CurrentPosition + (Vector)Gate.Anchors[AnchorIndex];

        public PinNetNode(LogicGateBaseViewModel gate, int anchorIndex, bool isOutput)
        {
            Gate = gate;
            AnchorIndex = anchorIndex;
            IsOutput = isOutput;
            Gate.PropertyChanged += OnGatePropertyChanged;
        }

        private void OnGatePropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(LogicGateBaseViewModel.CurrentPosition))
            {
                RaisePositionChanged();
            }
        }

        public bool Matches(LogicGateBaseViewModel gate, int anchorIndex)
        {
            return ReferenceEquals(Gate, gate) && AnchorIndex == anchorIndex;
        }

        public override void Dispose()
        {
            Gate.PropertyChanged -= OnGatePropertyChanged;
        }
    }

    /// <summary>
    /// Freier Verzweigungspunkt (Lötpunkt / T-Stück) auf der Zeichenfläche.
    /// </summary>
    public sealed class JunctionNetNode : NetNode
    {
        private Point _position;

        public override Point Position => _position;

        /// <summary>
        /// Der Punkt wurde gerade genau auf einer Teilungsstelle angelegt. Entfällt er noch im selben Schritt wieder,
        /// bleibt die Teilung bestehen (<c>MultiPolylineConnector.PruneJunctions</c>).
        /// </summary>
        public bool ReplacesSplit { get; set; }

        public JunctionNetNode(Point position)
        {
            _position = position;
        }

        public void SetPosition(Point position)
        {
            if (_position == position)
                return;

            _position = position;
            RaisePositionChanged();
        }
    }
}
