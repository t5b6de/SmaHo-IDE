using Microsoft.VisualStudio.TestTools.UnitTesting;
using SmaHo_C_IDE.Helper;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Gleiche Voraussetzungen für jeden Test, egal welche Klassen laufen und was der Benutzer gerade tut.</summary>
    [TestClass]
    public static class TestEnvironment
    {
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        [AssemblyInitialize]
        public static void Initialize(TestContext context)
        {
            // Meldet die Schreibweise "pack:" für die Adressen von XAML-Dateien an, das übernimmt sonst die App
            _ = System.Windows.Application.Current;

            KeyboardModifiers.Source = () => KeyboardState.Modifiers;

            var thread = new Thread(GiveUpForeground);
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
        }

        /// <summary>
        /// Windows holt das erste Fenster eines neuen Prozesses, das den Fokus bekommt, in den Vordergrund, auch ein
        /// unsichtbares. Eingaben des Benutzers landeten dann im Test statt in seinem Programm. Ein Fenster, das sich nicht
        /// aktivieren lässt, verbraucht dieses Recht, ohne selbst nach vorn zu kommen.
        /// </summary>
        private static void GiveUpForeground()
        {
            using var window = new HwndSource(new HwndSourceParameters("Test", 1, 1)
            {
                WindowStyle = 0,
                ExtendedWindowStyle = WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
            });
            SetFocus(window.Handle);
        }

        [DllImport("user32.dll")]
        private static extern IntPtr SetFocus(IntPtr window);
    }
}
