using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using System.Globalization;

namespace SmaHo_C_IDE.ViewModels.Settings
{
    /// <summary>
    /// Einstellungen eines Ein-/Ausgangs: Portnummer und Name. Der Name gehört zum Port, daher zeigt das Namensfeld
    /// immer den Namen des gerade eingetragenen Ports. Übernommen wird nur, was beim Bestätigen zu sehen ist.
    /// </summary>
    public class IoGateSettingsViewModel : GateSettingsViewModelBase
    {
        private readonly IoGateViewModel _gate;
        private readonly IoPortDirectory _directory;
        private readonly GateType _type;

        // Eingetippte Namen je Port, damit sie beim Hin- und Herwechseln der Nummer nicht verloren gehen
        private readonly Dictionary<int, string> _editedNames = [];
        private string _portText;
        private bool _swapPorts;

        public IoGateSettingsViewModel(IoGateViewModel gate, IoPortDirectory directory)
        {
            _gate = gate;
            _directory = directory;
            _type = gate.IoModel.GateType;
            _portText = gate.IoModel.Id.ToString(CultureInfo.InvariantCulture);
        }

        public override string Title => $"{GateTypeInfo.GetDisplayName(_type)} – {_gate.PortLabel}";

        public string PortPrefix => IoPort.GetPrefix(_type);

        public string PortRangeHint => $"0 – {IoPort.GetCount(_type) - 1}";

        public string PortText
        {
            get => _portText;
            set
            {
                if (!SetField(ref _portText, value))
                    return;

                // Die Zustimmung zum Tauschen gilt nur für den Port, bei dem sie gegeben wurde
                SwapPorts = false;
                OnPropertyChanged(nameof(HasValidPort));
                OnPropertyChanged(nameof(NameText));
                OnPropertyChanged(nameof(NameBytesText));
                OnPropertyChanged(nameof(IsNameTooLong));
                OnPropertyChanged(nameof(IsOccupied));
                OnPropertyChanged(nameof(OccupiedText));
                OnPropertyChanged(nameof(SwapText));
            }
        }

        /// <summary>Eingetragener Port; null, solange die Eingabe keine gültige Nummer ist.</summary>
        private int? Port =>
            int.TryParse(PortText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int id) && id < IoPort.GetCount(_type)
                ? id
                : null;

        public bool HasValidPort => Port != null;

        public string NameText
        {
            get
            {
                if (Port is not int port)
                    return string.Empty;
                return _editedNames.TryGetValue(port, out string? edited) ? edited : _directory.Names.GetName(_type, port) ?? string.Empty;
            }
            set
            {
                if (Port is not int port || value == NameText)
                    return;

                _editedNames[port] = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(NameBytesText));
                OnPropertyChanged(nameof(IsNameTooLong));
            }
        }

        public string NameBytesText => $"{IoPort.GetNameByteCount(NameText)} von {IoPort.MaxNameBytes} Byte";

        public bool IsNameTooLong => IoPort.GetNameByteCount(NameText) > IoPort.MaxNameBytes;

        public string NameHint => "Der Name gehört zum Port, nicht zum Gatter." + (IoPort.IsVirtual(_type)
            ? " Der Controller kann Namen virtueller Ein-/Ausgänge noch nicht speichern, sie stehen nur in der Projektdatei."
            : string.Empty);

        /// <summary>Anderes Gatter auf dem eingetragenen Port; null, wenn er frei ist.</summary>
        private IoPortLocation? Occupant =>
            Port is int port && _directory.FindGate(_type, port) is { } location && location.Gate != _gate ? location : null;

        public bool IsOccupied => Occupant != null;

        public string OccupiedText => Occupant is { } other
            ? $"{other.Gate.PortLabel} ist bereits auf Seite {other.PageLabel} belegt."
            : string.Empty;

        public string SwapText => Occupant is { } other
            ? $"Ports tauschen: Das andere Gatter erhält {_gate.PortLabel}. Leitungen und Positionen bleiben unverändert."
            : string.Empty;

        /// <summary>Zustimmung, einen belegten Port mit dem des anderen Gatters zu tauschen.</summary>
        public bool SwapPorts
        {
            get => _swapPorts;
            set => SetField(ref _swapPorts, value);
        }

        public override string? Validate()
        {
            if (Port == null)
                return $"Portnummer: ungültiger Wert. Zulässig: {PortRangeHint}.";
            if (IsOccupied && !SwapPorts)
                return $"{OccupiedText} Bitte \"Ports tauschen\" ankreuzen oder eine andere Nummer eingeben.";

            return IoPort.ValidateName(NameText);
        }

        public override void Apply()
        {
            int port = Port!.Value;
            string name = NameText;
            _directory.AssignPort(_gate, port);
            _directory.Names.SetName(_type, port, name);
        }
    }
}
