using SmaHo_C_IDE.Models;
using System.Windows;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views.Symbols
{
    /// <summary>
    /// Gezeichnete Symbole aller Gattertypen. Sie werden einmal geladen, eingefroren und von allen Gattern gemeinsam benutzt.
    /// </summary>
    public partial class GateSymbols : ResourceDictionary
    {
        private static readonly Dictionary<GateType, Drawing> Drawings = Load();

        private GateSymbols()
        {
            InitializeComponent();
        }

        /// <summary>Symbol in den Koordinaten des Gatter-Controls; null bei Signal-Flaggen, deren Umriss das Symbol ist.</summary>
        public static Drawing? Get(GateType type) => Drawings.GetValueOrDefault(type);

        private static Dictionary<GateType, Drawing> Load()
        {
            var resources = new GateSymbols();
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
