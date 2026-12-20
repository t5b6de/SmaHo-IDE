namespace SmaHo_C_IDE.Models
{
    /// <summary>
    /// Modus-Schalter (Hand/Auto) der Firmware (<c>gatecfg_mds</c>).
    /// Eingänge: Pin 0 = In, Pin 1 = Modus +, Pin 2 = Modus −.
    /// Ausgänge: 0 = Out, 1 = Off (Modus AUS aktiv), 2 = On (Modus EIN aktiv).
    /// </summary>
    public class MdsGateModel : LogicGateBaseModel
    {
        public MdsGateModel(int id)
            : base(id, GateType.Mds)
        {
        }

        public override bool IsSequential => true;
    }
}
