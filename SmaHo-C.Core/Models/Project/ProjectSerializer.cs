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

        /// <exception cref="InvalidDataException">Inhalt fremd, beschädigt oder aus einer neueren Programmversion.</exception>
        public static ProjectDocument Deserialize(string json) => Read<ProjectDocument>(json, FileTexts, IsComplete);

        /// <summary>Kopierter Teil einer Seite für die Zwischenablage.</summary>
        public static string SerializeFragment(FragmentDocument fragment) => JsonSerializer.Serialize(fragment, Options);

        /// <summary>
        /// Gegenstück zu <see cref="SerializeFragment"/>; der Text kann von einem beliebigen Programm stammen.
        /// IDs, Einstellungen, Leitungen, Texte und Rahmen werden wie bei einer Projektdatei erst beim Aufbau der Seite geprüft.
        /// </summary>
        /// <exception cref="InvalidDataException">Inhalt fremd, beschädigt oder aus einer neueren Programmversion.</exception>
        public static FragmentDocument DeserializeFragment(string json)
        {
            var fragment = Read<FragmentDocument>(json, FragmentTexts, f => f.Content != null && IsComplete(f.Content) && !IsEmpty(f.Content));
            var content = fragment.Content!;
            bool isValid = content.Gates.All(g => g.Type != GateType.None && Enum.IsDefined(g.Type) && IsInRange(g.X, g.Y))
                && content.Nets.All(n => n.Junctions.All(j => IsInRange(j.X, j.Y))
                    && n.Segments.All(s => s.Points.All(p => IsInRange(p.X, p.Y))));

            return isValid ? fragment : throw new InvalidDataException(FragmentTexts.Damaged);

            static bool IsEmpty(PageDocument page) => page.Gates.Count == 0 && page.Texts.Count == 0 && page.Frames.Count == 0;

            static bool IsInRange(double x, double y) =>
                Math.Abs(x) <= FragmentDocument.MaxCoordinate && Math.Abs(y) <= FragmentDocument.MaxCoordinate;
        }

        /// <param name="Newer">{0} = Version des Inhalts, {1} = höchste unterstützte.</param>
        /// <param name="Damaged">{0} = technische Einzelheiten.</param>
        private sealed record ErrorTexts(string Unknown, string Newer, string Incomplete, string Damaged);

        private static readonly ErrorTexts FileTexts = new(
            "Die Datei ist keine SmaHo-Projektdatei.",
            "Die Datei stammt aus einer neueren Programmversion (Format {0}, unterstützt bis {1}).",
            "Die Projektdatei ist unvollständig.",
            "Die Projektdatei ist beschädigt: {0}");

        private static readonly ErrorTexts FragmentTexts = new(
            "Die Zwischenablage enthält keinen Teil eines Schaltplans.",
            "Der Inhalt der Zwischenablage stammt aus einer neueren Programmversion (Format {0}, unterstützt bis {1}).",
            "Der Inhalt der Zwischenablage ist unvollständig.",
            "Der Inhalt der Zwischenablage ist beschädigt.");

        private static T Read<T>(string json, ErrorTexts texts, Func<T, bool> isComplete)
            where T : class
        {
            try
            {
                // Version zuerst prüfen, ein neuerer Inhalt könnte sonst an unbekannten Angaben scheitern
                using (var raw = JsonDocument.Parse(json))
                {
                    if (raw.RootElement.ValueKind != JsonValueKind.Object
                        || !raw.RootElement.TryGetProperty("formatVersion", out var element)
                        || element.ValueKind != JsonValueKind.Number
                        || !element.TryGetInt32(out int version)
                        || version < 1)
                        throw new InvalidDataException(texts.Unknown);

                    if (version > ProjectDocument.CurrentFormatVersion)
                        throw new InvalidDataException(string.Format(texts.Newer, version, ProjectDocument.CurrentFormatVersion));
                }

                var document = JsonSerializer.Deserialize<T>(json, Options);
                return document != null && isComplete(document) ? document : throw new InvalidDataException(texts.Incomplete);
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
            {
                // Außer JsonException: ungültige Unicode-Zeichen im Text
                throw new InvalidDataException(string.Format(texts.Damaged, ex.Message), ex);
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
                && document.Pages.All(p => p != null && IsComplete(p));
        }

        private static bool IsComplete(PageDocument page)
        {
            return page.Title != null && page.Description != null
                && page.Gates != null && page.Gates.All(g => g != null)
                && page.Nets != null && page.Nets.All(n => n != null
                    && n.Junctions != null && n.Junctions.All(j => j != null)
                    && n.Segments != null && n.Segments.All(s => s != null
                        && s.From != null && s.To != null && s.Points != null))
                && page.Frames != null && page.Frames.All(f => f != null)
                && page.Texts != null && page.Texts.All(t => t != null && t.Text != null);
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
