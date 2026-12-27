using SmaHo_C_IDE.Models.Project;
using System.Windows;
using System.Windows.Media;

namespace SmaHo_C_IDE.Printing
{
    /// <summary>Stand des Projekts beim Öffnen des Druckdialogs, unabhängig von der Oberfläche.</summary>
    /// <param name="WireOrders">Alter der Leitungen je Seite; bestimmt, welche Leitung an einer Kreuzung den Bogen hat.</param>
    public sealed record PrintSource(ProjectDocument Document, IReadOnlyList<string> WireOrders, int CurrentPageIndex, string ProjectName);

    /// <summary>Eingefrorene Zeichnung eines Gatters, einer Leitung, eines Textes oder eines Rahmens in Zeicheneinheiten.</summary>
    public sealed record PrintElement(Drawing Drawing, Rect Bounds);

    /// <summary>Fertig gezeichnete Seite des Schaltplans, in jedem Thread verwendbar.</summary>
    public sealed class PrintPage
    {
        /// <summary>Seitennummer im Projekt, ab 1.</summary>
        public int Number { get; }

        public string Title { get; }

        /// <summary>In Zeichenreihenfolge, das letzte liegt vorn.</summary>
        public IReadOnlyList<PrintElement> Elements { get; }

        /// <summary>Umfang samt Linienstärken; <see cref="Rect.Empty"/> bei einer leeren Seite.</summary>
        public Rect Bounds { get; }

        public string Label => $"{Number}: {Title}";
        public bool IsEmpty => Bounds.IsEmpty;

        public PrintPage(int number, string title, IReadOnlyList<PrintElement> elements)
        {
            Number = number;
            Title = title;
            Elements = elements;
            Bounds = elements.Aggregate(Rect.Empty, (bounds, element) => Rect.Union(bounds, element.Bounds));
        }
    }
}
