using System.Runtime.InteropServices;
using System.Windows.Input;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Zusatztasten für den laufenden Test, unabhängig von der Tastatur des Benutzers.</summary>
    internal static class KeyboardState
    {
        [ThreadStatic]
        private static ModifierKeys _modifiers;

        /// <summary>Was die IDE statt der echten Zusatztasten sieht, siehe <see cref="TestEnvironment"/>.</summary>
        public static ModifierKeys Modifiers => _modifiers;

        public static void WithControl(Action action)
        {
            _modifiers = ModifierKeys.Control;
            try
            {
                action();
            }
            finally
            {
                _modifiers = ModifierKeys.None;
            }
        }

        /// <summary>
        /// Lässt für diesen Thread alle Tasten los. Nur unmittelbar vor Tasten nötig, die ein Steuerelement von WPF selbst
        /// auswertet: Es fragt Windows, und dort kommen auch Tasten an, die der Benutzer in anderen Programmen drückt.
        /// </summary>
        public static void ReleaseAllForWpf()
        {
            // Die Abfrage übernimmt zuerst noch ausstehende echte Tasten, sie kämen sonst nach dem Loslassen hinzu
            _ = GetKeyState(0);
            SetKeyboardState(new byte[256]);
        }

        [DllImport("user32.dll")]
        private static extern bool SetKeyboardState(byte[] state);

        [DllImport("user32.dll")]
        private static extern short GetKeyState(int key);
    }
}
