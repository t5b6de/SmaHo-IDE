using SmaHo_C_IDE.Models;

namespace SmaHo_C_IDE.Layout
{
    /// <summary>
    /// Maße der gezeichneten Gatter in Zeicheneinheiten. Maßgeblich sind die Gatter-Controls der IDE, ein Test vergleicht
    /// beide. Eingänge liegen am linken Rand, Ausgänge am rechten.
    /// </summary>
    public static class GateGeometry
    {
        public const int Width = 80;

        /// <summary>Einschließlich der Beschriftung unter dem Gatterkörper.</summary>
        public const int Height = 108;

        private static readonly int[] SinglePin = [40];

        /// <summary>Abstand eines Anschlusses von der Oberkante, immer ein Vielfaches von 20.</summary>
        /// <param name="pin">Globaler Anschlussindex wie in der Projektdatei: erst alle Eingänge, dann die Ausgänge.</param>
        public static int GetPinOffset(GateType type, int pin)
        {
            int inputs = GatePinLayout.Get(type).InputCount;
            return pin < inputs ? GetInputs(type)[pin] : GetOutputs(type)[pin - inputs];
        }

        private static int[] GetInputs(GateType type) => type switch
        {
            GateType.And or GateType.Nand or GateType.Or or GateType.Nor => [20, 40, 60, 80],
            GateType.Mds => [20, 60, 80],
            GateType.Not or GateType.DOut or GateType.VOut or GateType.SignalSource => SinglePin,
            _ => [20, 60]
        };

        private static int[] GetOutputs(GateType type) => type == GateType.Mds ? [20, 60, 80] : SinglePin;
    }
}
