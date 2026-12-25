using System.Globalization;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SmaHo_C_IDE.Models.Project
{
    /// <summary>
    /// Liest und schreibt Projektdateien (JSON). Fehlerhafte Inhalte führen zu <see cref="InvalidDataException"/>.
    /// </summary>
    public static class ProjectSerializer
    {
        public const string FileExtension = ".smaho";

        private static readonly JsonSerializerOptions Options = new()
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // Umlaute lesbar lassen
            Converters = { new JsonStringEnumConverter(null, allowIntegerValues: false), new PointListConverter() }
        };

        public static string Serialize(ProjectDocument document) => JsonSerializer.Serialize(document, Options);

        /// <summary>Eine einzelne Seite für den Undo-Verlauf (kein Dateiformat).</summary>
        public static string SerializePage(PageDocument page) => JsonSerializer.Serialize(page, Options);

        /// <summary>Gegenstück zu <see cref="SerializePage"/>, nur für selbst erzeugte Texte.</summary>
        public static PageDocument DeserializePage(string json) => JsonSerializer.Deserialize<PageDocument>(json, Options)!;

        public static ProjectDocument Deserialize(string json)
        {
            try
            {
                // Version zuerst prüfen, eine neuere Datei könnte sonst an unbekannten Inhalten scheitern
                using (var raw = JsonDocument.Parse(json))
                {
                    if (raw.RootElement.ValueKind != JsonValueKind.Object
                        || !raw.RootElement.TryGetProperty("formatVersion", out var element)
                        || element.ValueKind != JsonValueKind.Number
                        || !element.TryGetInt32(out int version)
                        || version < 1)
                        throw new InvalidDataException("Die Datei ist keine SmaHo-Projektdatei.");

                    if (version > ProjectDocument.CurrentFormatVersion)
                        throw new InvalidDataException(
                            $"Die Datei stammt aus einer neueren Programmversion (Format {version}, unterstützt bis {ProjectDocument.CurrentFormatVersion}).");
                }

                var document = JsonSerializer.Deserialize<ProjectDocument>(json, Options);
                if (document == null || !IsComplete(document))
                    throw new InvalidDataException("Die Projektdatei ist unvollständig.");

                return document;
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException($"Die Projektdatei ist beschädigt: {ex.Message}", ex);
            }
        }

        public static ProjectDocument Load(string path) => Deserialize(File.ReadAllText(path));

        public static void Save(string path, string json)
        {
            // Erst vollständig daneben schreiben, damit ein Abbruch die vorhandene Datei nicht zerstört
            string temporaryPath = path + ".tmp";
            File.WriteAllText(temporaryPath, json);
            File.Move(temporaryPath, path, overwrite: true);
        }

        /// <summary>Schließt ausdrückliche null-Werte in der Datei aus.</summary>
        private static bool IsComplete(ProjectDocument document)
        {
            return document.Settings != null
                && document.IoNames != null && document.IoNames.All(n => n != null && n.Name != null)
                && document.Pages != null
                && document.Pages.All(p => p != null && p.Title != null && p.Description != null
                    && p.Gates != null && p.Gates.All(g => g != null)
                    && p.Nets != null && p.Nets.All(n => n != null
                        && n.Junctions != null && n.Junctions.All(j => j != null)
                        && n.Segments != null && n.Segments.All(s => s != null
                            && s.From != null && s.To != null && s.Points != null)));
        }

        /// <summary>Schreibt Linienführungen kompakt als "x,y x,y ..." statt mit einer Zeile je Zahl.</summary>
        private sealed class PointListConverter : JsonConverter<List<PointDocument>>
        {
            public override List<PointDocument> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            {
                if (reader.TokenType != JsonTokenType.String)
                    throw new JsonException("Linienführung erwartet.");

                var points = new List<PointDocument>();
                foreach (string pair in reader.GetString()!.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] parts = pair.Split(',');
                    if (parts.Length != 2 || !TryParse(parts[0], out double x) || !TryParse(parts[1], out double y))
                        throw new JsonException($"Ungültiger Punkt \"{pair}\".");

                    points.Add(new PointDocument(x, y));
                }

                return points;
            }

            public override void Write(Utf8JsonWriter writer, List<PointDocument> value, JsonSerializerOptions options)
            {
                writer.WriteStringValue(string.Join(' ', value.Select(p =>
                    string.Create(CultureInfo.InvariantCulture, $"{p.X},{p.Y}"))));
            }

            private static bool TryParse(string text, out double value)
            {
                return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
            }
        }
    }
}
