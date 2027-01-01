using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;

namespace SmaHo_C_IDE.ViewModels.Settings
{
    /// <summary>Einstellungen einer Benutzer-LED: Platine und Aufdruck statt der fortlaufenden Nummer der Steuerung.</summary>
    public class LedGateSettingsViewModel : PortSettingsViewModelBase
    {
        private int _boardIndex;
        private int _ledIndex;

        public LedGateSettingsViewModel(LedGateViewModel gate, IoPortDirectory directory)
            : base(gate, directory)
        {
            (_boardIndex, _ledIndex) = Math.DivRem(gate.Model.Id, LedGateModel.LedsPerBoard);
        }

        public override string Title => $"{GateTypeInfo.GetDisplayName(GateType.Led)} – {Gate.PortLabel}";

        public IReadOnlyList<string> Boards => LedGateModel.Boards;

        public IReadOnlyList<string> Leds { get; } = Enumerable.Range(0, LedGateModel.LedsPerBoard).Select(LedGateModel.GetMarking).ToList();

        public int BoardIndex
        {
            get => _boardIndex;
            set
            {
                if (SetField(ref _boardIndex, value))
                    OnLedChanged();
            }
        }

        public int LedIndex
        {
            get => _ledIndex;
            set
            {
                if (SetField(ref _ledIndex, value))
                    OnLedChanged();
            }
        }

        /// <summary>Nummer der gewählten LED wie unter dem Gatter, z. B. "P5".</summary>
        public string NumberText => IoPort.GetLabel(GateType.Led, Port!.Value);

        protected override int? Port => (BoardIndex * LedGateModel.LedsPerBoard) + LedIndex;

        public override string? Validate() =>
            IsOccupied && !SwapPorts ? $"{OccupiedText} Bitte \"Ports tauschen\" ankreuzen oder eine andere LED wählen." : null;

        public override void Apply() => Directory.AssignPort(Gate, Port!.Value);

        private void OnLedChanged()
        {
            OnPropertyChanged(nameof(NumberText));
            OnPortChanged();
        }
    }
}
