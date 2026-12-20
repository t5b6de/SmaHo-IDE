using SmaHo_C_IDE.ViewModels;

namespace SmaHo_C_IDE.Views.Controls
{
    /// <summary>
    /// Interaktionslogik für LogicNandGateControl.xaml
    /// </summary>
    public partial class LogicNandGateControl : LogicGateBaseControl
    {
        public LogicNandGateControl(StandardGateViewModel vm)
            : base(vm, 4, 1) // Anzahl Ein/Ausgänge
        {
            InitializeComponent();

            //Andockpunkte festlegen
            vm.AddAnchorFromLine(In1, 0, true);
            vm.AddAnchorFromLine(In2, 1, true);
            vm.AddAnchorFromLine(In3, 2, true);
            vm.AddAnchorFromLine(In4, 3, true);

            //Ausgänge:
            vm.AddAnchorFromLine(Out1, 0, false);
        }
    }
}
