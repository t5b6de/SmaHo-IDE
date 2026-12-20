using SmaHo_C_IDE.ViewModels;

namespace SmaHo_C_IDE.Views.Controls
{
    /// <summary>
    /// Interaktionslogik für MdsGateControl.xaml (einziges Element mit drei Ausgängen).
    /// </summary>
    public partial class MdsGateControl : LogicGateBaseControl
    {
        public MdsGateControl(MdsGateViewModel vm)
            : base(vm, 3, 3) // Anzahl Ein/Ausgänge
        {
            InitializeComponent();

            //Andockpunkte festlegen (Index = Firmware-Pin)
            vm.AddAnchorFromLine(In1, 0, true);  // In
            vm.AddAnchorFromLine(In2, 1, true);  // Modus +
            vm.AddAnchorFromLine(In3, 2, true);  // Modus −

            //Ausgänge:
            vm.AddAnchorFromLine(Out1, 0, false); // Out  (gateInputIdOut)
            vm.AddAnchorFromLine(Out2, 1, false); // Off  (gateInputIdOff)
            vm.AddAnchorFromLine(Out3, 2, false); // On   (gateInputIdOn)
        }
    }
}
