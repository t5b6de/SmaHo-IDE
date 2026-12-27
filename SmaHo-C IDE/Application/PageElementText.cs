using SmaHo_C_IDE.Views.Controls;

namespace SmaHo_C_IDE.Application
{
    /// <summary>Bezeichnungen von Seitenelementen für Statuszeile, Verlauf und Rückfragen.</summary>
    internal static class PageElementText
    {
        private const string cGate = "Gatter", cText = "Text", cFrame = "Rahmen";

        public static string GetName(IPageElement element) => element switch
        {
            TextAnnotation => cText,
            FrameAnnotation => cFrame,
            _ => cGate
        };

        /// <summary>"3 Gatter", "1 Text", "2 Rahmen", bei verschiedenen Arten "5 Elemente".</summary>
        public static string GetCount(IReadOnlyCollection<IPageElement> elements)
        {
            var names = elements.Select(GetName).Distinct().ToList();
            return names.Count == 1 ? GetCount(names[0], elements.Count) : $"{elements.Count} Elemente";
        }

        /// <summary>Jede Art einzeln: "3 Gatter, 1 Text und 2 Rahmen".</summary>
        public static string GetCountPerType(IEnumerable<IPageElement> elements)
        {
            var parts = elements.GroupBy(GetName).Select(g => GetCount(g.Key, g.Count())).ToList();
            return parts.Count > 1 ? $"{string.Join(", ", parts.SkipLast(1))} und {parts[^1]}" : parts.FirstOrDefault() ?? string.Empty;
        }

        private static string GetCount(string name, int count) => $"{count} {(name == cText && count != 1 ? "Texte" : name)}";
    }
}
