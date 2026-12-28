using System.Windows;

namespace SmaHo_C_IDE.Views.Coloring
{
    /// <summary>
    /// Werte, die mit dem Design wechseln, aber keine Farben sind. Hell in <c>Themes/Generic.xaml</c>, dunkel in <c>DarkTheme.xaml</c>.
    /// </summary>
    public static class SchemeValues
    {
        /// <summary>Deckkraft eines veralteten Prüfergebnisses.</summary>
        public static ResourceKey OutdatedOpacity { get; } = new ComponentResourceKey(typeof(SchemeValues), nameof(OutdatedOpacity));
    }
}
