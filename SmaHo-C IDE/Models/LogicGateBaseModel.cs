namespace SmaHo_C_IDE.Models
{
    public abstract class LogicGateBaseModel
    {
        public int Id { get; private set; }
        public GateType GateType { get; private set; }

        /// <summary>
        /// True, wenn das Gatter ein Speicher-/Zeitverhalten hat (Flipflop, Verzögerungsglied, MDS).
        /// Rückkopplungen über solche Gatter sind in der Firmware unkritisch und werden
        /// bei der Rückkopplungserkennung nicht als Schleife gewertet.
        /// </summary>
        public virtual bool IsSequential => false;

        protected LogicGateBaseModel(int id, GateType type)
        {
            Id = id;
            GateType = type;
        }
    }
}
