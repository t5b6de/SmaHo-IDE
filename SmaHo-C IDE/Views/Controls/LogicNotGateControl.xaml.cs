using SmaHo_C_IDE.ViewModels;

namespace SmaHo_C_IDE.Views.Controls
{
    /// <summary>
    /// Interaktionslogik für LogicNotGateControl.xaml
    /// </summary>
    public partial class LogicNotGateControl : LogicGateBaseControl
    {
        public LogicNotGateControl(StandardGateViewModel vm)
            : base(vm, 1, 1) // Anzahl Ein/Ausgänge
        {
            InitializeComponent();

            //Andockpunkte festlegen
            vm.AddAnchorFromLine(In1, 0, true);

            //Ausgänge:
            vm.AddAnchorFromLine(Out1, 0, false);
        }
    }
}
