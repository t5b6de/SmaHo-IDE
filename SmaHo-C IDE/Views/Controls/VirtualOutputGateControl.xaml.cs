using SmaHo_C_IDE.ViewModels;

namespace SmaHo_C_IDE.Views.Controls
{
    /// <summary>
    /// Interaktionslogik für VirtualOutputGateControl.xaml (virtueller Ausgang 0–127, meldet VOUT_CHG an den Host).
    /// </summary>
    public partial class VirtualOutputGateControl : LogicGateBaseControl
    {
        public VirtualOutputGateControl(VirtualOutputGateViewModel vm)
            : base(vm, 1, 0)
        {
            InitializeComponent();

            //Eingänge:
            vm.AddAnchorFromLine(In1, 0, true);
        }
    }
}
