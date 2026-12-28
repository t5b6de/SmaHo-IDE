using SmaHo_C_IDE.Models;
using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views.Symbols
{
    /// <summary>
    /// Gezeichnete Symbole aller Gattertypen. Je Farbpaar werden sie einmal geladen, eingefroren und von allen Gattern
    /// gemeinsam benutzt, auch von der gezeichneten Kopie für den Druck in einem anderen Thread.
    /// </summary>
    public partial class GateSymbols : ResourceDictionary
    {
        // Nach Farbwerten statt Pinseln, weil jeder Druck eigene Pinsel mitbringt und die Sammlung sonst immer weiter wüchse
        private static readonly ConcurrentDictionary<(Color Line, Color Fill), IReadOnlyDictionary<GateType, Drawing>> Drawings = [];

        private GateSymbols(Brush line, Brush fill)
        {
            // Vor dem Laden, die Stifte und Flächen in der XAML-Datei greifen darauf zu
            Add("LineBrush", line);
            Add("FillBrush", fill);
            InitializeComponent();
        }

        /// <summary>Symbol in den Koordinaten des Gatter-Controls; null bei Signal-Flaggen, deren Umriss das Symbol ist.</summary>
        /// <param name="line">Einfarbiger Pinsel der Linien.</param>
        /// <param name="fill">Einfarbiger Pinsel des Negationskreises.</param>
        public static Drawing? Get(GateType type, Brush line, Brush fill) => Drawings
            .GetOrAdd((((SolidColorBrush)line).Color, ((SolidColorBrush)fill).Color), _ => Load(line, fill))
            .GetValueOrDefault(type);

        private static Dictionary<GateType, Drawing> Load(Brush line, Brush fill)
        {
            var resources = new GateSymbols(line, fill);
            var drawings = new Dictionary<GateType, Drawing>();
            foreach (GateType type in resources.Keys.OfType<GateType>().ToList())
            {
                var drawing = (Drawing)resources[type];
                drawing.Freeze();
                drawings.Add(type, drawing);
            }

            return drawings;
        }
    }
}
