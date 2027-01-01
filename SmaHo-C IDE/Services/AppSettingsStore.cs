using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models.Project;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SmaHo_C_IDE.Services
{
    /// <summary>
    /// Einstellungsdatei (JSON) eines Benutzers. Nur <see cref="App"/> verwendet <see cref="UserFilePath"/>;
    /// Tests geben einen eigenen Pfad an.
    /// </summary>
    public sealed class AppSettingsStore(string path)
    {
        public static string UserFilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SmaHo-C IDE", "settings.json");

        private static readonly JsonSerializerOptions Options = new()
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter(null, allowIntegerValues: false) }
        };

        /// <summary>
        /// Liest die Einstellungen. Fehlt die Datei oder ist sie nicht lesbar, gelten die Standardwerte;
        /// die Datei selbst bleibt dabei unverändert.
        /// </summary>
        /// <param name="isDamaged">Die Datei ist vorhanden, konnte aber nicht oder nicht vollständig übernommen werden.</param>
        public AppSettings Load(out bool isDamaged)
        {
            isDamaged = false;
            try
            {
                var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options);
                if (settings is { GridDisplay: not null, GateColors: not null, GatePalette: not null, Print: not null, Backup: not null, Controller: not null, NewProject: not null })
                {
                    if (!DrawingGrid.IsValidStep(settings.NewProject.GridStepMillimeters))
                    {
                        isDamaged = true;
                        settings = settings with { NewProject = new ProjectSettings() };
                    }

                    if (!settings.GatePalette.IsValid)
                    {
                        isDamaged = true;
                        settings = settings with { GatePalette = new GatePaletteSettings() };
                    }

                    if (!settings.Print.IsValid)
                    {
                        isDamaged = true;
                        settings = settings with { Print = new PrintSettings() };
                    }

                    if (!settings.Backup.IsValid)
                    {
                        isDamaged = true;
                        settings = settings with { Backup = new BackupSettings() };
                    }

                    if (!settings.Controller.IsValid)
                    {
                        isDamaged = true;
                        settings = settings with { Controller = new ControllerSettings() };
                    }

                    return settings;
                }
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return new AppSettings();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException)
            {
                // Standardwerte, siehe unten
            }

            isDamaged = true;
            return new AppSettings();
        }

        /// <exception cref="IOException">Datei nicht beschreibbar.</exception>
        /// <exception cref="UnauthorizedAccessException">Kein Schreibrecht.</exception>
        public void Save(AppSettings settings)
        {
            if (Path.GetDirectoryName(path) is { Length: > 0 } directory)
                Directory.CreateDirectory(directory);

            ProjectSerializer.Save(path, JsonSerializer.Serialize(settings, Options));
        }
    }
}
