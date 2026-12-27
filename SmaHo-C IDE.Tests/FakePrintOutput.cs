using SmaHo_C_IDE.Printing;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Ersetzt die Drucker des Benutzers, damit Tests nie wirklich drucken. Merkt sich die Aufträge nur.</summary>
    internal sealed class FakePrintOutput : IPrintOutput
    {
        public PrinterList Printers { get; set; } = new(["Büro", "Keller"], "Keller");

        /// <summary>Fehler, mit dem jeder Aufruf scheitert.</summary>
        public PrintOutputException? Error { get; set; }

        /// <summary>Läuft während der Ausgabe, z. B. um sie anzuhalten.</summary>
        public Action<CancellationToken>? DuringOutput { get; set; }

        public List<(string Target, PrintJob Job)> Printed { get; } = [];
        public List<(string Target, PrintJob Job)> Saved { get; } = [];

        public PrinterList GetPrinters() => Error == null ? Printers : throw Error;

        public void Print(string printerName, PrintJob job) => Run(Printed, printerName, job, CancellationToken.None);

        public void SavePdf(string path, PrintJob job, CancellationToken cancellation) => Run(Saved, path, job, cancellation);

        private void Run(List<(string, PrintJob)> jobs, string target, PrintJob job, CancellationToken cancellation)
        {
            DuringOutput?.Invoke(cancellation);
            if (Error != null)
                throw Error;

            jobs.Add((target, job));
        }
    }
}
