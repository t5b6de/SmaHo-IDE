namespace SmaHo_C_IDE.ViewModels.Settings
{
    /// <summary>Gemeinsamer Teil der Einstellungen von Ein-/Ausgängen und LEDs: Portwahl und Tausch mit einem belegten Port.</summary>
    public abstract class PortSettingsViewModelBase(IoGateViewModel gate, IoPortDirectory directory) : GateSettingsViewModelBase
    {
        private bool _swapPorts;

        protected IoGateViewModel Gate { get; } = gate;

        protected IoPortDirectory Directory { get; } = directory;

        /// <summary>Gewählter Port; null, solange die Eingabe ungültig ist.</summary>
        protected abstract int? Port { get; }

        /// <summary>Anderes Gatter auf dem gewählten Port; null, wenn er frei ist.</summary>
        private IoPortLocation? Occupant =>
            Port is int port && Directory.FindGate(Gate.IoModel.GateType, port) is { } location && location.Gate != Gate ? location : null;

        public bool IsOccupied => Occupant != null;

        public string OccupiedText => Occupant is { } other
            ? $"{other.Gate.PortLabel} ist bereits in Zeichnung {other.PageLabel} belegt."
            : string.Empty;

        public string SwapText => Occupant is { } other
            ? $"Ports tauschen: Das andere Gatter erhält {Gate.PortLabel}. Leitungen und Positionen bleiben unverändert."
            : string.Empty;

        /// <summary>Zustimmung, einen belegten Port mit dem des anderen Gatters zu tauschen.</summary>
        public bool SwapPorts
        {
            get => _swapPorts;
            set => SetField(ref _swapPorts, value);
        }

        /// <summary>Nach jeder Änderung von <see cref="Port"/> aufrufen.</summary>
        protected void OnPortChanged()
        {
            // Die Zustimmung zum Tauschen gilt nur für den Port, bei dem sie gegeben wurde
            SwapPorts = false;
            OnPropertyChanged(nameof(IsOccupied));
            OnPropertyChanged(nameof(OccupiedText));
            OnPropertyChanged(nameof(SwapText));
        }
    }
}
