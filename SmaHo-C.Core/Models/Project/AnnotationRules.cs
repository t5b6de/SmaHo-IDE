using System.IO;

namespace SmaHo_C_IDE.Models.Project
{
    /// <summary>Regeln für Texte und Rahmen, gemeinsam für Dialoge, Projektdatei und Zwischenablage.</summary>
    public static class AnnotationRules
    {
        public const int MaxTextLength = 2000;
        public const int MaxTitleLength = 100;

        /// <summary>Kleinste Breite und Höhe eines Rahmens in Zeicheneinheiten (10 mm, gröbstes wählbares Raster).</summary>
        public const double MinFrameSize = 40;

        /// <summary>Einheitliche Zeilenumbrüche, ohne Leerraum am Ende und ohne leere Zeilen am Anfang.</summary>
        public static string NormalizeText(string text) => text.ReplaceLineEndings("\n").TrimEnd().TrimStart('\n');

        /// <summary>Einheitliche Zeilenumbrüche, ohne äußeren Leerraum; ein leerer Titel wird zu null.</summary>
        public static string? NormalizeTitle(string? title) =>
            string.IsNullOrWhiteSpace(title) ? null : title.ReplaceLineEndings("\n").Trim();

        /// <param name="text">Ergebnis von <see cref="NormalizeText"/>.</param>
        /// <returns>Fehlermeldung oder null, wenn der Text gültig ist.</returns>
        public static string? ValidateText(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return "Bitte einen Text eingeben.";
            if (text.Length > MaxTextLength)
                return $"Der Text ist zu lang ({text.Length} Zeichen, höchstens {MaxTextLength}).";

            return HasForbiddenControl(text) ? "Der Text enthält unzulässige Steuerzeichen." : null;
        }

        /// <param name="title">Ergebnis von <see cref="NormalizeTitle"/>.</param>
        /// <returns>Fehlermeldung oder null, wenn der Titel gültig ist.</returns>
        public static string? ValidateTitle(string? title)
        {
            if (title == null)
                return null;
            if (title.Length > MaxTitleLength)
                return $"Der Titel ist zu lang ({title.Length} Zeichen, höchstens {MaxTitleLength}).";

            return HasForbiddenControl(title) ? "Der Titel enthält unzulässige Steuerzeichen." : null;
        }

        private static bool HasForbiddenControl(string text) => text.Any(c => char.IsControl(c) && c is not ('\n' or '\t'));

        /// <summary>Prüft einen gelesenen Text und gibt ihn bereinigt als Kopie zurück.</summary>
        /// <exception cref="InvalidDataException">Angaben ungültig.</exception>
        public static TextDocument Check(TextDocument document)
        {
            var text = document with { Text = NormalizeText(document.Text) };
            if (!IsCoordinate(text.X) || !IsCoordinate(text.Y))
                throw new InvalidDataException("Ein Text hat eine ungültige Position.");
            if (!Enum.IsDefined(text.Size))
                throw new InvalidDataException("Ein Text hat eine unbekannte Schriftgröße.");
            if (!Enum.IsDefined(text.Color))
                throw new InvalidDataException("Ein Text hat eine unbekannte Schriftfarbe.");
            if (!Enum.IsDefined(text.FrameColor))
                throw new InvalidDataException("Ein Text hat eine unbekannte Rahmenfarbe.");
            if (ValidateText(text.Text) is string error)
                throw new InvalidDataException($"Ein Text ist ungültig: {error}");

            return text;
        }

        /// <summary>Prüft einen gelesenen Rahmen und gibt ihn bereinigt als Kopie zurück.</summary>
        /// <exception cref="InvalidDataException">Angaben ungültig.</exception>
        public static FrameDocument Check(FrameDocument document)
        {
            var frame = document with { Title = NormalizeTitle(document.Title) };
            // Ohne Umbruch wären weitere Zeilen unsichtbar; alte Dateien enthalten keine
            frame.WrapTitle |= frame.Title?.Contains('\n') == true;
            if (!IsCoordinate(frame.X) || !IsCoordinate(frame.Y))
                throw new InvalidDataException("Ein Rahmen hat eine ungültige Position.");
            if (!IsFrameSize(frame.Width) || !IsFrameSize(frame.Height))
                throw new InvalidDataException("Ein Rahmen hat eine ungültige Größe.");
            if (!Enum.IsDefined(frame.Color))
                throw new InvalidDataException("Ein Rahmen hat eine unbekannte Farbe.");
            if (!Enum.IsDefined(frame.TitlePosition))
                throw new InvalidDataException("Ein Rahmen hat eine unbekannte Lage des Titels.");
            if (ValidateTitle(frame.Title) is string error)
                throw new InvalidDataException($"Ein Rahmen ist ungültig: {error}");

            return frame;
        }

        // Vergleiche mit NaN ergeben immer false
        private static bool IsCoordinate(double value) => Math.Abs(value) <= FragmentDocument.MaxCoordinate;

        private static bool IsFrameSize(double value) => value is >= MinFrameSize and <= FragmentDocument.MaxCoordinate;
    }
}
