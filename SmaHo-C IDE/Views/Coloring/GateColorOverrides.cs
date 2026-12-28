using SmaHo_C_IDE.Services;
using System.Windows;
using System.Windows.Media;

namespace SmaHo_C_IDE.Views.Coloring
{
    /// <summary>
    /// Vom Benutzer gewählte Gatterfarben als Ergänzung zum Farbschema. Enthalten ist nur, was vom Standard abweicht:
    /// So bleibt die Kopie für den Druck, die mit Standardeinstellungen entsteht, bei ihren eigenen Farben.
    /// </summary>
    internal sealed class GateColorOverrides
    {
        // Nur als Auslöser: Jedes Schema bringt eigene Pinsel mit, ein Wechsel meldet sich daher über OnSchemeChanged
        private static readonly DependencyProperty SchemeTriggerProperty = DependencyProperty.RegisterAttached(
            "SchemeTrigger", typeof(Brush), typeof(GateColorOverrides), new PropertyMetadata(null, OnSchemeChanged));

        private static readonly DependencyProperty OwnerProperty = DependencyProperty.RegisterAttached(
            "Owner", typeof(GateColorOverrides), typeof(GateColorOverrides));

        private readonly FrameworkElement _root;
        private GateColorSettings _colors = new();
        private readonly ResourceDictionary _overrides = [];

        public GateColorOverrides(FrameworkElement root)
        {
            _root = root;
            root.SetValue(OwnerProperty, this);
            root.SetResourceReference(SchemeTriggerProperty, SchemeColors.DrawingArea);
        }

        // Gewählt ist ein Farbton, sein Pinsel gehört zum Schema
        private static void OnSchemeChanged(DependencyObject root, DependencyPropertyChangedEventArgs e)
        {
            if (root.GetValue(OwnerProperty) is GateColorOverrides owner)
                owner.Apply(owner._colors);
        }

        /// <summary>Gilt sofort für alle Gatter unterhalb des Elements.</summary>
        public void Apply(GateColorSettings colors)
        {
            _colors = colors;
            var standard = new GateColorSettings();
            Set(SchemeColors.GateBodyStandard, colors.Standard, standard.Standard);
            Set(SchemeColors.GateBodyDelay, colors.Delay, standard.Delay);
            Set(SchemeColors.GateBodyMds, colors.Mds, standard.Mds);
            Set(SchemeColors.GateBodyVirtualIo, colors.VirtualIo, standard.VirtualIo);

            // Erst mit der ersten abweichenden Farbe eintragen
            if (_overrides.Count > 0 && !_root.Resources.MergedDictionaries.Contains(_overrides))
                _root.Resources.MergedDictionaries.Add(_overrides);
        }

        private void Set(ResourceKey body, GateColor color, GateColor standard)
        {
            if (color == standard)
                _overrides.Remove(body);
            else if (_root.FindResource(SchemeColors.GetGate(color)) is var brush && !ReferenceEquals(_overrides[body], brush))
                _overrides[body] = brush;
        }
    }
}
