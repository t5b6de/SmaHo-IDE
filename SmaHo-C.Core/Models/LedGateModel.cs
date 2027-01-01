namespace SmaHo_C_IDE.Models
{
    /// <summary>
    /// Benutzer-LED einer Platine. Die Steuerung zählt sie fortlaufend ab 0, die Platinen sind mit USR1 bis USR4 beschriftet:
    /// ID = Platine * 4 + (USR-Nummer − 1).
    /// </summary>
    public class LedGateModel : IoGateModel
    {
        public const int LedsPerBoard = 4;

        /// <summary>Platinen in der Reihenfolge der Steuerung.</summary>
        public static IReadOnlyList<string> Boards { get; } = ["Master", "Slave 1", "Slave 2", "Slave 3"];

        public LedGateModel(int id)
            : base(id, GateType.Led)
        {
        }

        /// <summary>Aufdruck der LED auf ihrer Platine, z. B. "USR2".</summary>
        public static string GetMarking(int id) => $"USR{(id % LedsPerBoard) + 1}";

        public static string GetBoard(int id) => Boards[id / LedsPerBoard];

        /// <summary>Platine und Aufdruck, z. B. "Slave 1 USR2".</summary>
        public static string GetPlace(int id) => $"{GetBoard(id)} {GetMarking(id)}";
    }
}
