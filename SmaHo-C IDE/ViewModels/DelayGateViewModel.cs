using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.ViewModels.Settings;

namespace SmaHo_C_IDE.ViewModels
{
    public class DelayGateViewModel : LogicGateBaseViewModel
    {
        public DelayGateModel DelayModel { get; }

        public DelayGateViewModel(DelayGateModel model)
            : base(model)
        {
            DelayModel = model;
        }

        public bool HasResetInput => DelayModel.HasResetInput;

        /// <summary>
        /// Kurzsymbol im Gatterkörper.
        /// </summary>
        public string SymbolText => DelayModel.GateType switch
        {
            GateType.DelayOn => "Ein-V",
            GateType.DelayOff => "Aus-V",
            GateType.DelayOnOff => "Ein/Aus",
            GateType.DelayStoreOn => "Sp.Ein",
            GateType.DelayPulse => "Wisch",
            GateType.DelayTriggerPulse => "Fl.Wisch",
            GateType.DelayStairLight => "Trepp.",
            _ => "?",
        };

        /// <summary>
        /// Eingestellte Zeit(en) für die Anzeige im Gatterkörper.
        /// </summary>
        public string TimeText => DelayModel.UsesTime2
            ? $"TH {TimeFormat.ToShortText(DelayModel.Time1)}\nTL {TimeFormat.ToShortText(DelayModel.Time2)}"
            : $"T {TimeFormat.ToShortText(DelayModel.Time1)}";

        public string ToolTipText => $"{GateTypeInfo.GetDisplayName(DelayModel.GateType)}\n{DelayModel.BehaviorDescription}\n\nDoppelklick: Zeiten einstellen";

        public override bool HasSettings => true;

        public override GateSettingsViewModelBase CreateSettingsViewModel() => new DelayGateSettingsViewModel(DelayModel);

        protected override void OnSettingsApplied()
        {
            OnPropertyChanged(nameof(TimeText));
        }
    }
}
