using System.Windows.Input;

namespace SmaHo_C_IDE.Helper
{
    /// <summary>
    /// Gedrückte Zusatztasten. Einzige Stelle, die <see cref="Keyboard.Modifiers"/> abfragt: Windows liefert dort auch Tasten,
    /// die der Benutzer gerade in einem anderen Programm drückt, deshalb ersetzen Tests die Abfrage.
    /// </summary>
    internal static class KeyboardModifiers
    {
        internal static Func<ModifierKeys> Source { get; set; } = () => Keyboard.Modifiers;

        public static ModifierKeys Current => Source();
    }
}
