using SmaHo_C_IDE.ViewModels;
using System.Windows;

namespace SmaHo_C_IDE.Views.Controls
{
    /// <summary>
    /// Interaktionslogik für DelayGateControl.xaml.
    /// Ein Control für alle Verzögerungsglieder; der R-Eingang existiert nur bei Typen mit Reset.
    /// Zeiten werden per Doppelklick im Einstellungsdialog gesetzt.
    /// </summary>
    public partial class DelayGateControl : LogicGateBaseControl
    {
        public DelayGateControl(DelayGateViewModel vm)
            : base(vm, vm.HasResetInput ? 2 : 1, 1) // Anzahl Ein/Ausgänge
        {
            InitializeComponent();

            //Andockpunkte festlegen
            vm.AddAnchorFromLine(InTrg, 0, true);

            if (vm.HasResetInput)
            {
                vm.AddAnchorFromLine(InReset, 1, true);
            }
            else
            {
                InReset.Visibility = Visibility.Collapsed;
                ResetLabel.Visibility = Visibility.Collapsed;
            }

            //Ausgänge:
            vm.AddAnchorFromLine(Out1, 0, false);
        }
    }
}
