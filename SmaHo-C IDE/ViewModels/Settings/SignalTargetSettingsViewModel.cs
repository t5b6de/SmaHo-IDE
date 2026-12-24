using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;

namespace SmaHo_C_IDE.ViewModels.Settings
{
    /// <summary>
    /// Einstellungen eines Signal-Eingangs: Auswahl unter den vorhandenen Quellen aller Seiten.
    /// </summary>
    public class SignalTargetSettingsViewModel : GateSettingsViewModelBase
    {
        private readonly SignalFlagViewModel _flag;
        private SignalChoice? _selectedSignal;

        public sealed record SignalChoice(string Name, string PageLabel);

        public SignalTargetSettingsViewModel(SignalFlagViewModel flag, SignalDirectory directory)
        {
            _flag = flag;
            Signals = directory.Sources.Select(l => new SignalChoice(l.Flag.SignalName!, l.PageLabel)).ToList();
            _selectedSignal = Signals.FirstOrDefault(s => SignalFlagModel.NameComparer.Equals(s.Name, flag.SignalName));
        }

        public override string Title => GateTypeInfo.GetDisplayName(GateType.SignalTarget);

        public IReadOnlyList<SignalChoice> Signals { get; }

        public SignalChoice? SelectedSignal
        {
            get => _selectedSignal;
            set => SetField(ref _selectedSignal, value);
        }

        public string Hint
        {
            get
            {
                if (Signals.Count == 0)
                    return "Es gibt noch kein Signal. Zuerst einen Signal-Ausgang platzieren und benennen.";
                if (_flag.SignalName != null && !_flag.HasCounterparts)
                    return $"Das bisherige Signal \"{_flag.SignalName}\" hat keine Quelle mehr.";
                return "Signal wählen, das hier ausgegeben werden soll.";
            }
        }

        public override string? Validate() => SelectedSignal == null ? "Bitte ein Signal auswählen." : null;

        public override void Apply() => _flag.SignalModel.SignalName = SelectedSignal!.Name;
    }
}
