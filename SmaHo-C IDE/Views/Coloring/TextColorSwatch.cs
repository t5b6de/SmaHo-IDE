using SmaHo_C_IDE.Models.Project;
using System.Windows;
using System.Windows.Controls;

namespace SmaHo_C_IDE.Views.Coloring
{
    /// <summary>Kleines Muster einer Schriftfarbe für die Auswahlliste.</summary>
    public sealed class TextColorSwatch : Border
    {
        public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(
            nameof(Color), typeof(TextColor), typeof(TextColorSwatch),
            new PropertyMetadata(TextColor.Default, (d, _) => ((TextColorSwatch)d).UpdateBrush()));

        public TextColor Color
        {
            get => (TextColor)GetValue(ColorProperty);
            set => SetValue(ColorProperty, value);
        }

        public TextColorSwatch() => UpdateBrush();

        private void UpdateBrush() => SetResourceReference(BackgroundProperty, SchemeColors.GetText(Color));
    }
}
