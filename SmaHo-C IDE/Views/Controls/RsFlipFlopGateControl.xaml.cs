using SmaHo_C_IDE.ViewModels;

namespace SmaHo_C_IDE.Views.Controls
{
    /// <summary>
    /// Interaktionslogik für RsFlipFlopGateControl.xaml
    /// </summary>
    public partial class RsFlipFlopGateControl : LogicGateBaseControl
    {
        public RsFlipFlopGateControl(StandardGateViewModel vm)
            : base(vm, 2, 1) // Anzahl Ein/Ausgänge
        {
            InitializeComponent();

            //Andockpunkte festlegen
            vm.AddAnchorFromLine(In1, 0, true);
            vm.AddAnchorFromLine(In2, 1, true);

            //Ausgänge:
            vm.AddAnchorFromLine(Out1, 0, false);
        }
    }
}
