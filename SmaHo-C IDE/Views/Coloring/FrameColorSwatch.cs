using SmaHo_C_IDE.Models.Project;
using System.Windows;
using System.Windows.Controls;

namespace SmaHo_C_IDE.Views.Coloring
{
    /// <summary>Kleines Muster einer Rahmenfarbe für die Auswahlliste.</summary>
    public sealed class FrameColorSwatch : Border
    {
        public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(
            nameof(Color), typeof(FrameColor), typeof(FrameColorSwatch),
            new PropertyMetadata(FrameColor.Gray, (d, _) => ((FrameColorSwatch)d).UpdateBrushes()));

        public FrameColor Color
        {
            get => (FrameColor)GetValue(ColorProperty);
            set => SetValue(ColorProperty, value);
        }

        public FrameColorSwatch() => UpdateBrushes();

        private void UpdateBrushes()
        {
            var colors = SchemeColors.GetFrame(Color);
            SetResourceReference(BorderBrushProperty, colors.Outline);
            SetResourceReference(BackgroundProperty, colors.Title);
        }
    }
}
