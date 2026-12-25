namespace SmaHo_C_IDE.Models
{
    /// <summary>
    /// Platzierter Ein-/Ausgang. Die ID ist zugleich die Portnummer und daher änderbar.
    /// Der Name gehört zum Port, nicht zum Gatter (siehe <see cref="IoNameTable"/>).
    /// </summary>
    public abstract class IoGateModel : LogicGateBaseModel
    {
        protected IoGateModel(int id, GateType type)
            : base(id, type)
        {
        }

        /// <summary>Setzt nur die Nummer; den ID-Pool hält der Aufrufer aktuell.</summary>
        internal void SetPort(int id) => Id = id;
    }
}
