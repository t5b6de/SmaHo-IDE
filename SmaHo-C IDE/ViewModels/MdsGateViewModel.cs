using SmaHo_C_IDE.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SmaHo_C_IDE.ViewModels
{
    public class MdsGateViewModel : LogicGateBaseViewModel
    {
        public MdsGateViewModel(MdsGateModel model)
            : base(model)
        {

        }

        public override string ToolTipText =>
            $"{base.ToolTipText}\n\nIn: Signal (nur im Modus AUTO an Out)\n+ / −: Flanke schaltet Modus AUTO → EIN → AUS\nOff / On: Modus AUS bzw. EIN aktiv";
    }
}
