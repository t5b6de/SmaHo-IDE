using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.ViewModels.Settings;

namespace SmaHo_C_IDE.ViewModels
{
    public class LedGateViewModel : IoGateViewModel
    {
        public LedGateViewModel(LedGateModel model)
            : base(model)
        {
        }

        /// <summary>Platine und Aufdruck der LED in zwei Zeilen; leer bei der Vorschau, deren Nummer noch nicht feststeht.</summary>
        public string PlaceText => IsPreview ? string.Empty : $"{LedGateModel.GetBoard(Model.Id)}\n{LedGateModel.GetMarking(Model.Id)}";

        public override string ToolTipText =>
            $"{GateTypeInfo.GetDisplayName(GateType.Led)} {PortLabel}\n{(IsPreview ? string.Empty : LedGateModel.GetPlace(Model.Id))}\n\n"
            + "EN (Enable): 1 = LED an\nM (Modus): 0 oder offen = Dauerlicht, 1 = schnelles Blinken\n"
            + "Braucht den neuesten Stand der Firmware 2.3, mit älteren bleibt die LED dunkel.\n\nDoppelklick: Platine und LED wählen";

        private bool IsPreview => Model.Id == LogicGateBaseModel.PlaceholderId;

        protected override GateSettingsViewModelBase CreateSettingsViewModel(IoPortDirectory directory) => new LedGateSettingsViewModel(this, directory);
    }
}
