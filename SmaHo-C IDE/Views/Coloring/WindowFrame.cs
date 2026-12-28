using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views.Coloring
{
    /// <summary>Teile eines Fensters, die Windows statt WPF zeichnet: Titelleiste und die Fläche vor dem ersten Bild.</summary>
    public static class WindowFrame
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        /// <summary>Nummer desselben Attributs in Windows 10 vor Version 2004.</summary>
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19;

        /// <summary>
        /// Dunkle Titelleiste; setzt der Fensterstil des dunklen Designs, siehe <see cref="ControlKeys.WindowStyle"/>. Alles im
        /// Fenster erbt den Wert, damit Trigger etwas nur im dunklen Design setzen können.
        /// </summary>
        public static readonly DependencyProperty IsDarkProperty = DependencyProperty.RegisterAttached(
            "IsDark", typeof(bool), typeof(WindowFrame), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits, OnIsDarkChanged));

        public static bool GetIsDark(DependencyObject element) => (bool)element.GetValue(IsDarkProperty);
        public static void SetIsDark(DependencyObject element, bool value) => element.SetValue(IsDarkProperty, value);

        private static void OnIsDarkChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not Window window)
                return;

            window.SourceInitialized -= Window_SourceInitialized;
            if (new WindowInteropHelper(window).Handle == IntPtr.Zero)
                window.SourceInitialized += Window_SourceInitialized;
            else
                Update(window);
        }

        // Vor dem Anzeigen: So erscheint die Titelleiste gleich in der richtigen Farbe
        private static void Window_SourceInitialized(object? sender, EventArgs e) => Update((Window)sender!);

        private static void Update(Window window)
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            bool isDark = GetIsDark(window);
            int value = isDark ? 1 : 0;

            // Ohne diese Fähigkeit bleibt die Titelleiste hell, daher kein Fehler
            if (DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref value, sizeof(int)) != 0)
                _ = DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref value, sizeof(int));

            // Beim Vergrößern füllt WPF neue Flächen damit, bis der Inhalt nachgezeichnet ist
            if (HwndSource.FromHwnd(handle)?.CompositionTarget is { } target)
                target.BackgroundColor = isDark && window.Background is SolidColorBrush background ? background.Color : SystemColors.WindowColor;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    }
}
