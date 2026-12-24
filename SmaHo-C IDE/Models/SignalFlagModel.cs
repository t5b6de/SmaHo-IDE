using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.Models
{
    /// <summary>
    /// Signal-Flagge zur Verbindung über Seiten hinweg. Die Quelle ("Signal-Ausgang") nimmt ein Signal auf,
    /// beliebig viele Ziele ("Signal-Eingang") mit demselben Namen geben es wieder aus.
    /// Reine IDE-Funktion: Der Controller kennt keine Merker, der Compiler ersetzt die Flaggen durch direkte Verbindungen.
    /// </summary>
    public class SignalFlagModel : LogicGateBaseModel
    {
        /// <summary>Maßgeblich für alle Namensvergleiche; "Licht" und "licht" sind dasselbe Signal.</summary>
        public static readonly StringComparer NameComparer = StringComparer.OrdinalIgnoreCase;

        private string? _signalName;

        public SignalFlagModel(GateType type)
            : base(PlaceholderId, type)
        {
            if (!IsSignalType(type))
                throw new ArgumentException($"{type} ist keine Signal-Flagge.", nameof(type));
        }

        public override bool HasControllerId => false;

        public bool IsSource => GateType == GateType.SignalSource;

        /// <summary>Name ohne Leerzeichen am Rand; null, solange keiner vergeben ist.</summary>
        public string? SignalName
        {
            get => _signalName;
            set => _signalName = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        public static bool IsSignalType(GateType type) => type is GateType.SignalSource or GateType.SignalTarget;

        public override void WriteSettings(GateDocument document) => document.Signal = SignalName;

        public override void ReadSettings(GateDocument document) => SignalName = document.Signal;
    }
}
