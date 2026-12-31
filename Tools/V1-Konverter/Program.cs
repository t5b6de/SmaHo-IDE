using SmaHo_C_IDE.Models.Project;
using System.Text;

namespace SmaHo_C_IDE.V1
{
    /// <summary>Wandelt ein ausgelesenes EEPROM der Firmware 1.20 in ein Projekt und einen Bericht um.</summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            if (args.Length != 1)
            {
                Console.Error.WriteLine("Aufruf: V1-Konverter <EEPROM-Datei.bin>");
                return 2;
            }

            try
            {
                return Convert(Path.GetFullPath(args[0]));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                Console.Error.WriteLine(ex.Message);
                return 1;
            }
        }

        private static int Convert(string source)
        {
            string projectPath = Path.ChangeExtension(source, ProjectSerializer.FileExtension);
            string reportPath = Path.ChangeExtension(source, ".txt");

            // Das Projekt kann schon von Hand angepasst sein
            foreach (string path in new[] { projectPath, reportPath })
            {
                if (File.Exists(path))
                    throw new IOException($"Die Datei gibt es schon, sie wird nicht überschrieben: {path}");
            }

            var dump = new V1Dump(File.ReadAllBytes(source));
            var result = V1Converter.Convert(dump);
            if (result.Project == null)
            {
                Console.Error.WriteLine("Die Konfiguration lässt sich nicht umwandeln, es wurde nichts geschrieben:");
                foreach (string error in result.Errors)
                    Console.Error.WriteLine($"- {error}");
                return 1;
            }

            ProjectSerializer.Save(projectPath, ProjectSerializer.Serialize(result.Project));
            File.WriteAllText(reportPath, Report.Create(dump, result, Path.GetFileName(source)), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            Console.WriteLine($"{result.Functions.Count} Funktionen auf {result.Project.Pages.Count} Zeichnungen umgewandelt, {result.Warnings.Count} Hinweise.");
            Console.WriteLine($"Projekt: {projectPath}");
            Console.WriteLine($"Bericht: {reportPath}");
            return 0;
        }
    }
}
