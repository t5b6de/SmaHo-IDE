using System.ComponentModel;
using System.IO;
using System.Printing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Xps;

namespace SmaHo_C_IDE.Printing
{
    /// <summary>Echte Drucker des Benutzers. Nur <see cref="App"/> verwendet diese Klasse, damit Tests nie drucken.</summary>
    public sealed class WindowsPrintOutput : IPrintOutput
    {
        private static readonly EnumeratedPrintQueueTypes[] QueueTypes = [EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections];

        public PrinterList GetPrinters()
        {
            try
            {
                using var server = new LocalPrintServer();
                var names = server.GetPrintQueues(QueueTypes).Select(q => q.FullName).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
                return new PrinterList(names, GetDefaultName());
            }
            catch (Exception ex) when (IsPrintError(ex))
            {
                throw new PrintOutputException($"Die Drucker konnten nicht abgefragt werden: {ex.Message}", ex);
            }
        }

        private static string? GetDefaultName()
        {
            try
            {
                using var queue = LocalPrintServer.GetDefaultPrintQueue();
                return queue?.FullName;
            }
            catch (Exception ex) when (IsPrintError(ex))
            {
                return null; // kein Standarddrucker festgelegt
            }
        }

        public void Print(string printerName, PrintJob job)
        {
            try
            {
                using var server = new LocalPrintServer();
                using var queue = server.GetPrintQueues(QueueTypes).FirstOrDefault(q => q.FullName == printerName)
                    ?? throw new PrintOutputException($"Der Drucker \"{printerName}\" ist nicht mehr vorhanden.");

                var ticket = CreateTicket(queue, job.Format);
                queue.CurrentJobSettings.Description = job.Title;
                PrintQueue.CreateXpsDocumentWriter(queue).Write(job.CreatePaginator(), ticket);
            }
            catch (Exception ex) when (IsPrintError(ex))
            {
                throw new PrintOutputException($"Der Drucker \"{printerName}\" hat den Auftrag nicht angenommen: {ex.Message}", ex);
            }
        }

        private static PrintTicket CreateTicket(PrintQueue queue, SheetFormat format)
        {
            var mediaName = format.Paper switch
            {
                PaperFormat.A4 => PageMediaSizeName.ISOA4,
                PaperFormat.A3 => PageMediaSizeName.ISOA3,
                PaperFormat.A2 => PageMediaSizeName.ISOA2,
                PaperFormat.A1 => PageMediaSizeName.ISOA1,
                _ => throw new ArgumentOutOfRangeException(nameof(format))
            };

            // Manche Treiber melden keine Formate; dann entscheidet der Drucker selbst
            var available = queue.GetPrintCapabilities().PageMediaSizeCapability;
            if (available.Count > 0 && available.All(m => m.PageMediaSizeName != mediaName))
                throw new PrintOutputException(
                    $"Der Drucker \"{queue.FullName}\" bietet das Papierformat {format.Paper} nicht an. Bitte ein anderes Format oder einen anderen Drucker wählen.");

            var portrait = SheetFormat.GetPortraitSize(format.Paper);
            var changes = new PrintTicket
            {
                PageMediaSize = new PageMediaSize(
                    mediaName, portrait.Width * SheetFormat.DipsPerMillimeter, portrait.Height * SheetFormat.DipsPerMillimeter),
                PageOrientation = format.IsLandscape ? PageOrientation.Landscape : PageOrientation.Portrait
            };

            // Alles Übrige (Farbe, Duplex, Papierfach) wie vom Benutzer in Windows eingestellt
            return queue.MergeAndValidatePrintTicket(queue.UserPrintTicket ?? queue.DefaultPrintTicket, changes).ValidatedPrintTicket;
        }

        public void SavePdf(string path, PrintJob job, CancellationToken cancellation) => PdfFilePrinter.Save(path, job, cancellation);

        internal static bool IsPrintError(Exception ex) =>
            ex is PrintSystemException or XpsException or COMException or Win32Exception or IOException
                or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException;
    }
}
