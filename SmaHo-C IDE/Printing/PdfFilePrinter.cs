using System.IO;
using System.Printing;
using System.Runtime.InteropServices;
using System.Windows.Xps.Packaging;

namespace SmaHo_C_IDE.Printing
{
    /// <summary>
    /// Erzeugt PDF-Dateien über den Windows-Drucker "Microsoft Print to PDF". Der Auftrag geht direkt an die
    /// XPS-Druckschnittstelle von Windows, weil sich nur dort die Zieldatei angeben lässt; sonst fragt der Treiber danach.
    /// </summary>
    public static class PdfFilePrinter
    {
        private const string cDriverName = "Microsoft Print To PDF";

        /// <summary>Per Remotedesktop umgeleitete Drucker können denselben Treiber haben, aber nicht diesen Anschluss.</summary>
        private const string cPortName = "PORTPROMPT:";

        private const int cChunkSize = 1 << 20;

        /// <summary>Name des PDF-Druckers; null, wenn er in Windows entfernt wurde.</summary>
        public static string? FindPrinter()
        {
            using var server = new LocalPrintServer();
            return server.GetPrintQueues([EnumeratedPrintQueueTypes.Local])
                .FirstOrDefault(q => string.Equals(q.QueueDriver.Name, cDriverName, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(q.QueuePort.Name, cPortName, StringComparison.OrdinalIgnoreCase))
                ?.FullName;
        }

        /// <summary>Siehe <see cref="IPrintOutput.SavePdf"/>.</summary>
        public static void Save(string path, PrintJob job, CancellationToken cancellation)
        {
            string folder = Path.Combine(Path.GetTempPath(), $"SmaHo-C IDE {Guid.NewGuid():N}");
            string besideTarget = $"{path}.{Guid.NewGuid():N}.tmp";
            try
            {
                // Vorab prüfen, damit der Benutzer nicht erst nach dem Erzeugen von der Sperre erfährt
                CheckReplaceable(path);

                string printer = FindPrinter() ?? throw new PrintOutputException(
                    "Der Windows-Drucker \"Microsoft Print to PDF\" fehlt. Er lässt sich in Windows unter \"Windows-Features aktivieren oder deaktivieren\" wieder einschalten.");

                Directory.CreateDirectory(folder);
                string xpsPath = Path.Combine(folder, "Schaltplan.xps");
                string pdfPath = Path.Combine(folder, "Schaltplan.pdf");
                using (var document = new XpsDocument(xpsPath, FileAccess.ReadWrite))
                    XpsDocument.CreateXpsDocumentWriter(document).Write(job.CreatePaginator(cancellation));

                Print(printer, job.Title, xpsPath, pdfPath, cancellation);
                WaitForCompleteFile(pdfPath, cancellation);

                // Erst vollständig daneben, dann in einem Schritt ersetzen
                File.Copy(pdfPath, besideTarget);
                cancellation.ThrowIfCancellationRequested();
                File.Move(besideTarget, path, overwrite: true);
            }
            catch (Exception ex) when (ex is not PrintOutputException && WindowsPrintOutput.IsPrintError(ex))
            {
                throw new PrintOutputException(GetMessage(path, ex), ex);
            }
            finally
            {
                TryDelete(() => File.Delete(besideTarget));
                TryDelete(() =>
                {
                    if (Directory.Exists(folder))
                        Directory.Delete(folder, recursive: true);
                });
            }
        }

        private static void CheckReplaceable(string path)
        {
            if (File.Exists(path))
                new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None).Dispose();
        }

        private static string GetMessage(string path, Exception ex)
        {
            const int sharingViolation = unchecked((int)0x80070020);
            const int lockViolation = unchecked((int)0x80070021);
            string name = Path.GetFileName(path);
            return ex switch
            {
                IOException { HResult: sharingViolation or lockViolation } =>
                    $"Die Datei \"{name}\" ist in einem anderen Programm geöffnet. Bitte dort schließen oder einen anderen Namen wählen.",
                UnauthorizedAccessException =>
                    $"Die Datei \"{name}\" darf hier nicht geschrieben werden (schreibgeschützt oder kein Schreibrecht im Ordner).",
                _ => $"Die PDF-Datei \"{name}\" konnte nicht erstellt werden: {ex.Message}"
            };
        }

        private static void Print(string printer, string title, string xpsPath, string pdfPath, CancellationToken cancellation)
        {
            using var completed = new ManualResetEvent(false);
            Marshal.ThrowExceptionForHR(StartXpsPrintJob(
                printer, title, pdfPath, IntPtr.Zero, completed.SafeWaitHandle.DangerousGetHandle(),
                IntPtr.Zero, 0, out var job, out var stream, IntPtr.Zero));
            try
            {
                using (var xps = File.OpenRead(xpsPath))
                {
                    var buffer = new byte[cChunkSize];
                    int count;
                    while ((count = xps.Read(buffer)) > 0)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        stream.Write(buffer, count, out int written);
                        if (written != count)
                            throw new IOException("Der PDF-Drucker hat die Daten nicht vollständig angenommen.");
                    }
                }

                stream.Close();
                WaitHandle.WaitAny([completed, cancellation.WaitHandle]);
                cancellation.ThrowIfCancellationRequested();
            }
            catch
            {
                TryDelete(job.Cancel);
                throw;
            }

            job.GetJobStatus(out var status);
            if (status.Completion != JobCompletion.Completed)
            {
                Marshal.ThrowExceptionForHR(status.JobStatus);
                throw new IOException("Der PDF-Drucker hat den Auftrag abgebrochen.");
            }
        }

        /// <summary>Der Auftrag gilt als erledigt, sobald er verarbeitet ist; die Datei kann kurz danach noch gesperrt sein.</summary>
        private static void WaitForCompleteFile(string path, CancellationToken cancellation)
        {
            for (int attempt = 0; attempt < 100; attempt++)
            {
                if (IsCompletePdf(path))
                    return;

                cancellation.WaitHandle.WaitOne(100);
                cancellation.ThrowIfCancellationRequested();
            }

            throw new IOException("Der PDF-Drucker hat keine vollständige Datei geliefert.");
        }

        private static bool IsCompletePdf(string path)
        {
            try
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
                Span<byte> start = stackalloc byte[5];
                Span<byte> end = stackalloc byte[32];
                if (file.Length < end.Length)
                    return false;

                file.ReadExactly(start);
                file.Seek(-end.Length, SeekOrigin.End);
                file.ReadExactly(end);
                return start.SequenceEqual("%PDF-"u8) && end.IndexOf("%%EOF"u8) >= 0;
            }
            catch (IOException)
            {
                return false;
            }
        }

        /// <summary>Aufräumen darf den eigentlichen Fehler nicht verdecken.</summary>
        private static void TryDelete(Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException)
            {
            }
        }

        [DllImport("XpsPrint.dll", CharSet = CharSet.Unicode)]
        private static extern int StartXpsPrintJob(
            string printerName, string jobName, string outputFileName, IntPtr progressEvent, IntPtr completionEvent,
            IntPtr printablePagesOn, uint printablePagesOnCount,
            out IXpsPrintJob job, out IXpsPrintJobStream documentStream, IntPtr printTicketStream);

        private enum JobCompletion
        {
            InProgress,
            Completed,
            Cancelled,
            Failed
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct XpsJobStatus
        {
            public uint JobId;
            public int CurrentDocument;
            public int CurrentPage;
            public int CurrentPageTotal;
            public JobCompletion Completion;
            public int JobStatus;
        }

        [ComImport, Guid("5ab89b06-8194-425f-ab3b-d7a96e350161"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IXpsPrintJob
        {
            void Cancel();
            void GetJobStatus(out XpsJobStatus status);
        }

        [ComImport, Guid("7a77dc5f-45d6-4dff-9307-d8cb846347ca"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IXpsPrintJobStream
        {
            void Read([Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] byte[] buffer, int count, out int read);
            void Write([In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] byte[] buffer, int count, out int written);
            void Close();
        }
    }
}
