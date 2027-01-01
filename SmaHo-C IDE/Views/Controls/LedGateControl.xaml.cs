using SmaHo_C_IDE.ViewModels;

namespace SmaHo_C_IDE.Views.Controls
{
    /// <summary>
    /// Interaktionslogik für LedGateControl.xaml (Benutzer-LED einer Platine).
    /// </summary>
    public partial class LedGateControl : LogicGateBaseControl
    {
        public LedGateControl(LedGateViewModel vm)
            : base(vm, 2, 0)
        {
            InitializeComponent();

            // Eingänge:
            vm.AddAnchorFromLine(In1, 0, true);
            vm.AddAnchorFromLine(In2, 1, true);
        }
    }
}
