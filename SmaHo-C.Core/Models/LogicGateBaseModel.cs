using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.Models
{
    public abstract class LogicGateBaseModel
    {
        /// <summary>Platzhalter-ID für Gatter, die nur als Vorschau dargestellt werden (nicht im ID-Pool reserviert).</summary>
        public const int PlaceholderId = -1;

        public int Id { get; protected set; }

        /// <summary>ID für die Beschriftung; "?" bei Vorschau-Gattern.</summary>
        public string IdText => Id == PlaceholderId ? "?" : Id.ToString();

        public GateType GateType { get; private set; }

        /// <summary>False bei Elementen, die nur in der IDE existieren und keinen Platz im ID-Pool belegen.</summary>
        public virtual bool HasControllerId => true;

        /// <summary>
        /// True, wenn das Gatter ein Speicher-/Zeitverhalten hat (Flipflop, Verzögerungsglied, MDS).
        /// Rückkopplungen über solche Gatter sind in der Firmware unkritisch und werden
        /// bei der Rückkopplungserkennung nicht als Schleife gewertet.
        /// </summary>
        public bool IsSequential => IsSequentialType(GateType);

        protected LogicGateBaseModel(int id, GateType type)
        {
            Id = id;
            GateType = type;
        }

        /// <summary>Einzige Stelle der Regel zu <see cref="IsSequential"/>, auch ohne Modell nutzbar (Compiler).</summary>
        public static bool IsSequentialType(GateType type) =>
            type is GateType.RSFlipFlop or GateType.TFlipFlop or GateType.Mds || DelayGateModel.IsDelayType(type);

        /// <summary>Schreibt gattereigene Einstellungen in das Projektmodell.</summary>
        public virtual void WriteSettings(GateDocument document)
        {
        }

        /// <summary>
        /// Übernimmt gattereigene Einstellungen aus dem Projektmodell; fehlende Angaben behalten den Standardwert.
        /// Ungültige Werte führen zu einer <see cref="ArgumentException"/>.
        /// </summary>
        public virtual void ReadSettings(GateDocument document)
        {
        }
    }
}
