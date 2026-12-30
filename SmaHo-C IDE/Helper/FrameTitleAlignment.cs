using SmaHo_C_IDE.Models.Project;
using System.Windows;

namespace SmaHo_C_IDE.Helper
{
    /// <summary>Zerlegt die Lage eines Rahmentitels in senkrechte und waagerechte Ausrichtung und setzt sie wieder zusammen.</summary>
    public static class FrameTitleAlignment
    {
        public static VerticalAlignment GetVertical(FrameTitlePosition position) => position switch
        {
            FrameTitlePosition.MiddleLeft or FrameTitlePosition.MiddleCenter or FrameTitlePosition.MiddleRight => VerticalAlignment.Center,
            FrameTitlePosition.BottomLeft or FrameTitlePosition.BottomCenter or FrameTitlePosition.BottomRight => VerticalAlignment.Bottom,
            _ => VerticalAlignment.Top
        };

        public static HorizontalAlignment GetHorizontal(FrameTitlePosition position) => position switch
        {
            FrameTitlePosition.TopCenter or FrameTitlePosition.MiddleCenter or FrameTitlePosition.BottomCenter => HorizontalAlignment.Center,
            FrameTitlePosition.TopRight or FrameTitlePosition.MiddleRight or FrameTitlePosition.BottomRight => HorizontalAlignment.Right,
            _ => HorizontalAlignment.Left
        };

        public static FrameTitlePosition Combine(VerticalAlignment vertical, HorizontalAlignment horizontal) =>
            Enum.GetValues<FrameTitlePosition>().Single(p => GetVertical(p) == vertical && GetHorizontal(p) == horizontal);
    }
}
