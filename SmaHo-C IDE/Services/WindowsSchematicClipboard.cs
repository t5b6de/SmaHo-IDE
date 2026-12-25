using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace SmaHo_C_IDE.Services
{
    /// <summary>
    /// Windows-Zwischenablage mit eigenem Format, damit kopierte Teile auch andere Fenster der IDE erreichen.
    /// Andere Programme sehen darin keinen Text und fügen nichts Unerwartetes ein.
    /// </summary>
    public sealed class WindowsSchematicClipboard : ISchematicClipboard
    {
        /// <summary>Bleibt bei neuen Formatversionen gleich, damit ältere Programmversionen den Inhalt erkennen und ablehnen können.</summary>
        public const string FormatName = "SmaHo-C IDE Schematic Fragment";

        // Wie lange WPF beim Schreiben selbst wartet: rund eine Sekunde
        private const int cReadAttempts = 10;
        private const int cReadRetryDelayMs = 100;

        public void Write(string text)
        {
            var data = CreateData(text);
            try
            {
                // copy: Der Inhalt bleibt nach dem Beenden der IDE erhalten. WPF wartet bei gesperrter Zwischenablage selbst kurz
                Clipboard.SetDataObject(data, copy: true);
            }
            catch (ExternalException ex)
            {
                throw new ClipboardUnavailableException(ex);
            }
        }

        public string? Read()
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    return Clipboard.GetDataObject() is { } data ? ReadData(data) : null;
                }
                catch (ExternalException ex)
                {
                    // Programme wie der Zwischenablageverlauf greifen nach jedem Kopieren kurz zu; WPF wartet beim Lesen nicht
                    if (attempt == cReadAttempts)
                        throw new ClipboardUnavailableException(ex);
                    Thread.Sleep(cReadRetryDelayMs);
                }
            }
        }

        // Als Datenstrom, weil WPF Texte in eigenen Formaten als .NET-Objekt statt als reine Bytes ablegt
        internal static IDataObject CreateData(string text) =>
            new DataObject(FormatName, new MemoryStream(Encoding.UTF8.GetBytes(text)), autoConvert: false);

        /// <exception cref="InvalidDataException">Der Inhalt ist nicht lesbar.</exception>
        internal static string? ReadData(IDataObject data)
        {
            if (!data.GetDataPresent(FormatName, autoConvert: false))
                return null;

            object? content;
            try
            {
                content = data.GetData(FormatName, autoConvert: false);
            }
            catch (Exception ex) when (ex is not ExternalException)
            {
                // Was ein anderes Programm unter diesem Namen ablegt, kann beim Auspacken beliebig scheitern
                throw new InvalidDataException("Der Inhalt der Zwischenablage ist nicht lesbar.", ex);
            }

            if (content is not Stream stream)
                throw new InvalidDataException("Der Inhalt der Zwischenablage ist nicht lesbar.");

            stream.Position = 0;
            using var reader = new StreamReader(stream, Encoding.UTF8);

            // Windows rundet die Größe des Speicherblocks auf, dahinter stehen dann Nullbytes
            return reader.ReadToEnd().TrimEnd('\0');
        }
    }
}
