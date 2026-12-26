using SmaHo_C_IDE.ViewModels;

namespace SmaHo_C_IDE.Views.Controls
{
    /// <summary>
    /// Interaktionslogik für VirtualInputGateControl.xaml (virtueller Eingang 0–127, vom Host per VINP_SET gesetzt).
    /// </summary>
    public partial class VirtualInputGateControl : LogicGateBaseControl
    {
        public VirtualInputGateControl(VirtualInputGateViewModel vm)
            : base(vm, 0, 1)
        {
            InitializeComponent();

            //Ausgänge:
            vm.AddAnchorFromLine(Out1, 0, false);
        }
    }
}
