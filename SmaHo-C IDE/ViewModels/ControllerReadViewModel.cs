using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Protocol;
using SmaHo_C_IDE.Services;
using SmaHo_C_IDE.ViewModels.Settings;

namespace SmaHo_C_IDE.ViewModels
{
    /// <summary>
    /// Liest das EEPROM der Steuerung im Hintergrund, der Schaltplan bleibt dabei bearbeitbar. Ergebnis und Fehler stehen
    /// in der Leiste statt in einem Meldungsfenster, das mitten in eine Bearbeitung platzen würde.
    /// </summary>
    public sealed class ControllerReadViewModel : SettingsViewModelBase
    {
        private CancellationTokenSource? _cancellation;
        private bool _isVisible;
        private bool _isReading;
        private bool _isError;
        private string _text = string.Empty;
        private int _pagesRead;
        private byte[]? _image;

        /// <summary>Wartezeiten der Verbindung. In Tests kürzer.</summary>
        internal ConnectionOptions ConnectionOptions { get; set; } = new();

        public static int PageCount => ControllerConnection.PageCount;

        public bool IsVisible
        {
            get => _isVisible;
            private set => SetField(ref _isVisible, value);
        }

        public bool IsReading
        {
            get => _isReading;
            private set
            {
                if (SetField(ref _isReading, value))
                    OnPropertyChanged(nameof(CanStart));
            }
        }

        public bool CanStart => !IsReading;

        public bool IsError
        {
            get => _isError;
            private set => SetField(ref _isError, value);
        }

        public string Text
        {
            get => _text;
            private set => SetField(ref _text, value);
        }

        public int PagesRead
        {
            get => _pagesRead;
            private set => SetField(ref _pagesRead, value);
        }

        /// <summary>Vollständig gelesenes EEPROM; null, solange es keins gibt.</summary>
        public byte[]? Image
        {
            get => _image;
            private set
            {
                if (SetField(ref _image, value))
                    OnPropertyChanged(nameof(HasImage));
            }
        }

        public bool HasImage => Image != null;

        /// <summary>Vorschlag für Datei und Projekt, mit dem Zeitpunkt des Lesens.</summary>
        public string ImageName { get; private set; } = string.Empty;

        /// <summary>Baut die Verbindung auf, liest alles und trennt sie wieder. Wirft keine Fehler der Verbindung, sondern zeigt sie.</summary>
        public async Task ReadAsync(ControllerSettings controller)
        {
            if (IsReading)
                return;

            using var cancellation = new CancellationTokenSource();
            _cancellation = cancellation;
            Image = null;
            PagesRead = 0;
            IsError = false;
            Text = $"Verbindung zur Steuerung wird aufgebaut ({controller.Address}, Port {controller.Port})…";
            IsReading = true;
            IsVisible = true;
            try
            {
                await ReadAsync(controller, cancellation.Token);
            }
            catch (OperationCanceledException)
            {
                Text = "Das Lesen der Steuerung wurde abgebrochen.";
            }
            catch (ControllerException ex)
            {
                IsError = true;
                Text = (PagesRead > 0 ? $"Das Lesen ist nach {PagesRead} von {PageCount} Seiten gescheitert. " : string.Empty) + ex.Message;
            }
            finally
            {
                _cancellation = null;
                IsReading = false;
            }
        }

        private async Task ReadAsync(ControllerSettings controller, CancellationToken cancellationToken)
        {
            await using var connection = await ControllerConnection.ConnectAsync(
                controller.Address, controller.Port, ConnectionOptions, cancellationToken);
            Text = "Die Steuerung wird abgefragt…";

            // Den Ping beantwortet die Steuerung immer: Scheitert erst die Versionsabfrage, ist sie im Programmiermodus
            await connection.PingAsync(cancellationToken);
            var info = await connection.ReadInfoAsync(cancellationToken);
            if (info.Firmware < ControllerInfo.MinFirmware)
            {
                IsError = true;
                Text = $"Die Steuerung hat Firmware {info.Firmware}. {ControllerInfo.FirmwareHint} Es wurde nichts gelesen.";
                return;
            }

            Text = $"Das EEPROM der Steuerung wird gelesen (Firmware {info.Firmware})…";
            byte[] image = await connection.ReadEepromAsync(new Progress<int>(pages =>
            {
                if (!cancellationToken.IsCancellationRequested)
                    PagesRead = pages;
            }), cancellationToken);

            ImageName = $"Steuerung {DateTime.Now:yyyy-MM-dd HH-mm}";

            // Gelesen und gesichert wird jeder Inhalt, erst das Öffnen hängt vom Format ab
            var format = EepromFormat.Read(image);
            Text = $"EEPROM der Steuerung vollständig gelesen (Firmware {info.Firmware}, Hardware {info.Hardware}). {format.Description}" + format.Kind switch
            {
                EepromFormatKind.Valid => string.Empty,
                EepromFormatKind.Empty => " Er enthält keine Schaltung.",
                _ => " Die aktuelle Firmware lässt die Logik damit leer laufen. Als Sicherung speichern lässt sich der Inhalt trotzdem."
            };
            Image = image;
        }

        public void Cancel() => _cancellation?.Cancel();

        /// <summary>Blendet die Leiste aus und verwirft das gelesene Abbild.</summary>
        public void Close()
        {
            if (IsReading)
                return;

            IsVisible = false;
            Image = null;
        }
    }
}
