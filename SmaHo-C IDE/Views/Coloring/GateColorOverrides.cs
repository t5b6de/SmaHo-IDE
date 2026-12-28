using SmaHo_C_IDE.Services;
using System.Windows;

namespace SmaHo_C_IDE.Views.Coloring
{
    /// <summary>
    /// Vom Benutzer gewählte Gatterfarben als Ergänzung zum Farbschema. Enthalten ist nur, was vom Standard abweicht:
    /// So bleibt die Kopie für den Druck, die mit Standardeinstellungen entsteht, bei ihren eigenen Farben.
    /// </summary>
    internal sealed class GateColorOverrides(FrameworkElement root)
    {
        private readonly ResourceDictionary _overrides = [];

        /// <summary>Gilt sofort für alle Gatter unterhalb des Elements.</summary>
        public void Apply(GateColorSettings colors)
        {
            var standard = new GateColorSettings();
            Set(SchemeColors.GateBodyStandard, colors.Standard, standard.Standard);
            Set(SchemeColors.GateBodyDelay, colors.Delay, standard.Delay);
            Set(SchemeColors.GateBodyMds, colors.Mds, standard.Mds);
            Set(SchemeColors.GateBodyVirtualIo, colors.VirtualIo, standard.VirtualIo);

            // Erst mit der ersten abweichenden Farbe eintragen
            if (_overrides.Count > 0 && !root.Resources.MergedDictionaries.Contains(_overrides))
                root.Resources.MergedDictionaries.Add(_overrides);
        }

        private void Set(ResourceKey body, GateColor color, GateColor standard)
        {
            if (color == standard)
                _overrides.Remove(body);
            else if (root.FindResource(SchemeColors.GetGate(color)) is var brush && !ReferenceEquals(_overrides[body], brush))
                _overrides[body] = brush;
        }
    }
}
