using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;

namespace SmaHo_C_IDE.ViewModels.Settings
{
    /// <summary>
    /// Einstellungen eines Signal-Ausgangs: der projektweit eindeutige Signalname. Beim Umbenennen folgen alle Ziele.
    /// </summary>
    public class SignalSourceSettingsViewModel : GateSettingsViewModelBase
    {
        private readonly SignalFlagViewModel _flag;
        private readonly SignalDirectory _directory;
        private string _nameText;

        public SignalSourceSettingsViewModel(SignalFlagViewModel flag, SignalDirectory directory)
        {
            _flag = flag;
            _directory = directory;
            _nameText = flag.SignalName ?? string.Empty;
        }

        public override string Title => GateTypeInfo.GetDisplayName(GateType.SignalSource);

        public string NameText
        {
            get => _nameText;
            set => SetField(ref _nameText, value);
        }

        public string TargetHint => _flag.Counterparts.Count switch
        {
            0 => "Der Name muss im Projekt eindeutig sein. In anderen Zeichnungen lässt sich das Signal mit einem Signal-Eingang abgreifen.",
            1 => "Der Name muss im Projekt eindeutig sein. 1 Signal-Eingang wird mit umbenannt.",
            int count => $"Der Name muss im Projekt eindeutig sein. {count} Signal-Eingänge werden mit umbenannt."
        };

        public override string? Validate()
        {
            string name = NameText.Trim();
            if (name.Length == 0)
                return "Bitte einen Signalnamen eingeben.";

            var existing = _directory.FindSource(name);
            return existing != null && existing.Flag != _flag
                ? $"Das Signal \"{existing.Flag.SignalName}\" hat bereits eine Quelle (Zeichnung {existing.PageLabel})."
                : null;
        }

        public override void Apply()
        {
            var targets = _directory.FindTargets(_flag.SignalName);
            _flag.SignalModel.SignalName = NameText;
            foreach (var target in targets)
                target.Flag.SignalModel.SignalName = NameText;
        }
    }
}
