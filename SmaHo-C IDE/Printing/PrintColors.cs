using SmaHo_C_IDE.Views.Coloring;
using System.Windows;
using System.Windows.Media;

namespace SmaHo_C_IDE.Printing
{
    /// <summary>
    /// Farben für Druck und PDF aus <c>PrintScheme.xaml</c>. Sie hängen nicht vom Farbschema der Oberfläche ab.
    /// Alle Pinsel sind eingefroren, weil Vorschau und Ausgabe in verschiedenen Threads zeichnen.
    /// </summary>
    internal static class PrintColors
    {
        private static readonly Dictionary<object, Brush> Brushes = Load();

        public static Brush Paper => Brushes[SchemeColors.PrintPaper];
        public static Brush TitleBlockLine => Brushes[SchemeColors.PrintTitleBlockLine];
        public static Brush TitleBlockLabel => Brushes[SchemeColors.PrintTitleBlockLabel];
        public static Brush TitleBlockValue => Brushes[SchemeColors.PrintTitleBlockValue];

        /// <summary>
        /// Farben für die gezeichnete Kopie des Schaltplans. Jeder Thread braucht sein eigenes Verzeichnis, die Pinsel sind gemeinsam.
        /// </summary>
        public static ResourceDictionary CreateResources()
        {
            var resources = new ResourceDictionary();
            foreach (var (key, brush) in Brushes)
                resources.Add(key, brush);
            return resources;
        }

        private static Dictionary<object, Brush> Load()
        {
            var scheme = new ResourceDictionary { Source = new Uri("/SmaHo-C IDE;component/Views/Coloring/PrintScheme.xaml", UriKind.Relative) };
            var brushes = new Dictionary<object, Brush>();
            foreach (var part in scheme.MergedDictionaries.Append(scheme))
            {
                foreach (object key in part.Keys)
                {
                    var brush = (Brush)scheme[key];
                    brush.Freeze();
                    brushes[key] = brush;
                }
            }

            return brushes;
        }
    }
}
