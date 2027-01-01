using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.ViewModels.Settings;

namespace SmaHo_C_IDE.ViewModels
{
    /// <summary>
    /// Gemeinsame Basis der physischen und virtuellen Ein-/Ausgänge und der Benutzer-LEDs.
    /// Den Portnamen liefert <see cref="Update"/> nach jeder Änderung am Projekt.
    /// </summary>
    public abstract class IoGateViewModel : LogicGateBaseViewModel
    {
        // null bei der Vorschau unter dem Mauszeiger, sie gehört nicht zum Projekt
        private IoPortDirectory? _directory;

        public IoGateModel IoModel { get; }

        protected IoGateViewModel(IoGateModel model)
            : base(model)
        {
            IoModel = model;
        }

        /// <summary>Kürzel und Portnummer, z. B. "I5".</summary>
        public string PortLabel => $"{IoPort.GetPrefix(IoModel.GateType)}{IoModel.IdText}";

        /// <summary>Vollständiger Name des Ports; null, wenn keiner vergeben ist. Das Kürzen übernimmt die Anzeige.</summary>
        public string? PortName => _directory?.Names.GetName(IoModel.GateType, IoModel.Id);

        public override string ToolTipText =>
            $"{GateTypeInfo.GetDisplayName(IoModel.GateType)} {PortLabel}\n{PortName ?? "ohne Namen"}\n\nDoppelklick: Portnummer und Namen bearbeiten";

        public override bool HasSettings => true;

        public override GateSettingsViewModelBase? CreateSettingsViewModel() =>
            _directory == null ? null : CreateSettingsViewModel(_directory);

        protected virtual GateSettingsViewModelBase CreateSettingsViewModel(IoPortDirectory directory) =>
            new IoGateSettingsViewModel(this, directory);

        /// <summary>Übernimmt den aktuellen Stand aller Ports und aktualisiert die Anzeige.</summary>
        public void Update(IoPortDirectory directory)
        {
            _directory = directory;

            // Leerer Name = alle Eigenschaften neu lesen
            OnPropertyChanged(string.Empty);
        }
    }
}
