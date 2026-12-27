using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace SmaHo_C_IDE.Printing
{
    /// <summary>Alles, was Drucker und PDF zum Ausgeben brauchen; in jedem Thread verwendbar.</summary>
    public sealed record PrintJob(string ProjectName, DateTime Date, SheetFormat Format, IReadOnlyList<PrintSheet> Sheets)
    {
        /// <summary>Name in der Druckerwarteschlange.</summary>
        public string Title => $"{ProjectName} – SmaHo IDE";

        /// <summary>Ein Abbruch löst beim nächsten Blatt eine <see cref="OperationCanceledException"/> aus.</summary>
        public DocumentPaginator CreatePaginator(CancellationToken cancellation = default) => new SheetPaginator(this, cancellation);

        private sealed class SheetPaginator(PrintJob job, CancellationToken cancellation) : DocumentPaginator
        {
            public override bool IsPageCountValid => true;
            public override int PageCount => job.Sheets.Count;
            public override Size PageSize { get; set; } = job.Format.PaperSizeInDips;
            public override IDocumentPaginatorSource? Source => null;

            public override DocumentPage GetPage(int pageNumber)
            {
                cancellation.ThrowIfCancellationRequested();

                var visual = new DrawingVisual();
                using (var context = visual.RenderOpen())
                    context.DrawDrawing(SheetRenderer.Render(job.Sheets[pageNumber], job.ProjectName, job.Date));

                var size = job.Format.PaperSizeInDips;
                return new DocumentPage(visual, size, new Rect(size), new Rect(size));
            }
        }
    }
}
