using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SmaHo_C_IDE.Models
{
    public enum GateType
    {
        None,
        // EA
        DIn,
        DOut,
        VIn,
        VOut,
        Led,

        // Standardtypen:
        And,
        Nand,
        Or,
        Nor,
        Xor,
        Not,
        RSFlipFlop,
        TFlipFlop,

        // MDS
        Mds,

        // Verzögerungsglieder
        DelayOn,
        DelayOff,
        DelayOnOff,
        DelayStoreOn,
        DelayPulse,
        DelayTriggerPulse,
        DelayStairLight,

        // Signal-Flaggen: reine IDE-Funktion ohne Controller-ID, der Compiler löst sie auf
        SignalSource,
        SignalTarget,
    }
}
