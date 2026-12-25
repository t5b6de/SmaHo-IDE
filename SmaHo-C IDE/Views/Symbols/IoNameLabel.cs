using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views.Symbols
{
    /// <summary>
    /// Portname im Gatterkörper. Umbrochen wird nur zwischen Wörtern. Passt das längste Wort nicht in die Breite,
    /// wird die Schrift bis <see cref="MinFontSize"/> verkleinert; was dann noch zu lang ist, endet mit "…".
    /// </summary>
    public class IoNameLabel : TextBlock
    {
        public const double MaxFontSize = 10;
        public const double MinFontSize = 8;

        // Abstand zum Rand; entfällt nur, wenn das längste Wort sonst selbst in kleinster Schrift gekürzt würde
        private const double cSideMargin = 1.5;

        static IoNameLabel()
        {
            foreach (var property in new[] { TextProperty, WidthProperty, FontFamilyProperty })
                property.OverrideMetadata(typeof(IoNameLabel), new FrameworkPropertyMetadata((d, _) => ((IoNameLabel)d).FitFontSize()));
        }

        public IoNameLabel()
        {
            FontSize = MaxFontSize;
            TextAlignment = TextAlignment.Center;
            TextWrapping = TextWrapping.WrapWithOverflow;
            TextTrimming = TextTrimming.CharacterEllipsis;
        }

        private void FitFontSize()
        {
            if (string.IsNullOrEmpty(Text) || double.IsNaN(Width))
                return;

            var typeface = new Typeface(FontFamily, FontStyle, FontWeight, FontStretch);
            var text = new FormattedText(Text, CultureInfo.CurrentCulture, FlowDirection, typeface, MaxFontSize, Brushes.Black, 1.0);

            // MinWidth = Breite des längsten Wortes; sie wächst proportional zur Schriftgröße
            double widthPerSize = text.MinWidth / MaxFontSize;
            double available = Width - 2 * cSideMargin;
            bool needsMargin = widthPerSize * MinFontSize > available && widthPerSize * MinFontSize <= Width;

            // Auf Zehntel abgerundet, damit Rundungsfehler das Wort nicht doch noch kürzen
            Padding = needsMargin ? new Thickness() : new Thickness(cSideMargin, 0, cSideMargin, 0);
            FontSize = Math.Clamp(Math.Floor(available / widthPerSize * 10) / 10, MinFontSize, MaxFontSize);
        }
    }
}
