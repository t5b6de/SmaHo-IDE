using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using System.Globalization;

namespace SmaHo_C_IDE.ViewModels.Settings
{
    /// <summary>
    /// Einstellungen eines Ein-/Ausgangs: Portnummer und Name. Der Name gehört zum Port, daher zeigt das Namensfeld
    /// immer den Namen des gerade eingetragenen Ports. Übernommen wird nur, was beim Bestätigen zu sehen ist.
    /// </summary>
    public class IoGateSettingsViewModel : PortSettingsViewModelBase
    {
        private readonly GateType _type;

        // Eingetippte Namen je Port, damit sie beim Hin- und Herwechseln der Nummer nicht verloren gehen
        private readonly Dictionary<int, string> _editedNames = [];
        private string _portText;

        public IoGateSettingsViewModel(IoGateViewModel gate, IoPortDirectory directory)
            : base(gate, directory)
        {
            _type = gate.IoModel.GateType;
            _portText = gate.IoModel.Id.ToString(CultureInfo.InvariantCulture);
        }

        public override string Title => $"{GateTypeInfo.GetDisplayName(_type)} – {Gate.PortLabel}";

        public string PortPrefix => IoPort.GetPrefix(_type);

        public string PortRangeHint => $"0 – {IoPort.GetCount(_type) - 1}";

        public string PortText
        {
            get => _portText;
            set
            {
                if (!SetField(ref _portText, value))
                    return;

                OnPropertyChanged(nameof(HasValidPort));
                OnPropertyChanged(nameof(NameText));
                OnPropertyChanged(nameof(NameBytesText));
                OnPropertyChanged(nameof(IsNameTooLong));
                OnPortChanged();
            }
        }

        protected override int? Port =>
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
                return _editedNames.TryGetValue(port, out string? edited) ? edited : Directory.Names.GetName(_type, port) ?? string.Empty;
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
            Directory.AssignPort(Gate, port);
            Directory.Names.SetName(_type, port, name);
        }
    }
}
