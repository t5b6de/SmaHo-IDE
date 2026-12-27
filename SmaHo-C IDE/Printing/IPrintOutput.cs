namespace SmaHo_C_IDE.Printing
{
    /// <param name="DefaultName">Standarddrucker, falls vorhanden.</param>
    public sealed record PrinterList(IReadOnlyList<string> Names, string? DefaultName);

    /// <summary>Ausgabe fehlgeschlagen; die Meldung ist für den Benutzer bestimmt.</summary>
    public sealed class PrintOutputException(string message, Exception? innerException = null) : Exception(message, innerException);

    /// <summary>
    /// Zugriff auf Drucker und PDF-Dateien. Die Methoden warten auf Windows und gehören daher in einen
    /// <see cref="Helper.StaTask"/>. Tests verwenden einen Ersatz, der nie wirklich druckt.
    /// </summary>
    public interface IPrintOutput
    {
        /// <exception cref="PrintOutputException">Windows kann die Drucker nicht auflisten.</exception>
        PrinterList GetPrinters();

        /// <summary>Übergibt den Auftrag an die Warteschlange; das Drucken selbst läuft danach weiter.</summary>
        /// <exception cref="PrintOutputException">Drucker fehlt, bietet das Papierformat nicht an oder lehnt den Auftrag ab.</exception>
        void Print(string printerName, PrintJob job);

        /// <summary>Schreibt eine PDF-Datei. Eine vorhandene wird erst ersetzt, wenn die neue vollständig ist.</summary>
        /// <exception cref="PrintOutputException">PDF-Drucker fehlt oder die Datei ist nicht beschreibbar.</exception>
        /// <exception cref="OperationCanceledException">Abgebrochen; eine vorhandene Datei ist unverändert.</exception>
        void SavePdf(string path, PrintJob job, CancellationToken cancellation);
    }
}
