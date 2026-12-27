using System.Runtime.InteropServices;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Täuscht gedrückte Tasten vor. Gilt nur für diesen Thread, nicht für die Tastatur des Benutzers.</summary>
    internal static class KeyboardState
    {
        public static void WithControl(Action action)
        {
            var state = new byte[256];
            state[0x11] = state[0xA2] = 0x80; // Strg und linke Strg-Taste
            SetKeyboardState(state);
            try
            {
                action();
            }
            finally
            {
                SetKeyboardState(new byte[256]);
            }
        }

        [DllImport("user32.dll")]
        private static extern bool SetKeyboardState(byte[] state);
    }
}
