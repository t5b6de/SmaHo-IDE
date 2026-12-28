using SmaHo_C_IDE.Services;
using System.Windows;
using System.Windows.Controls;

namespace SmaHo_C_IDE.Views.Coloring
{
    /// <summary>Kleines Muster einer Gatterfarbe für die Auswahlliste, mit dem Umriss eines Gatters.</summary>
    public sealed class GateColorSwatch : Border
    {
        public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(
            nameof(Color), typeof(GateColor), typeof(GateColorSwatch),
            new PropertyMetadata(GateColor.Yellow, (d, _) => ((GateColorSwatch)d).UpdateBackground()));

        public GateColor Color
        {
            get => (GateColor)GetValue(ColorProperty);
            set => SetValue(ColorProperty, value);
        }

        public GateColorSwatch()
        {
            SetResourceReference(BorderBrushProperty, SchemeColors.GateOutline);
            UpdateBackground();
        }

        private void UpdateBackground() => SetResourceReference(BackgroundProperty, SchemeColors.GetGate(Color));
    }
}
