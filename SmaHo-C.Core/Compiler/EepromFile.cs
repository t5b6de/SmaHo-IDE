namespace SmaHo_C_IDE.Compiler
{
    /// <summary>
    /// EEPROM-Abbild als Datei: genau die <see cref="EepromLayout.Size"/> Byte des Speichers. Das Format steht in
    /// der letzten Seite (<see cref="EepromFormat"/>), Dateien im Format 2.2 haben noch keine.
    /// </summary>
    public static class EepromFile
    {
        public const string FileExtension = ".bin";

        /// <summary>Liest ein Abbild. Der Inhalt ist damit noch nicht geprüft, das macht <see cref="EepromDecoder"/>.</summary>
        /// <exception cref="InvalidDataException">Falsche Größe; die Datei wird dann nicht gelesen.</exception>
        public static byte[] Load(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length != EepromLayout.Size)
                throw new InvalidDataException($"Die Datei hat {stream.Length} Byte. Ein vollständiges EEPROM-Abbild hat genau {EepromLayout.Size} Byte.");

            byte[] image = new byte[EepromLayout.Size];
            stream.ReadExactly(image);
            return image;
        }

        /// <summary>Eine vorhandene Datei wird erst ersetzt, wenn das Abbild vollständig geschrieben ist.</summary>
        /// <exception cref="ArgumentException">Kein vollständiges Abbild.</exception>
        public static void Save(string path, byte[] image)
        {
            if (image.Length != EepromLayout.Size)
                throw new ArgumentException($"Ein Abbild hat {EepromLayout.Size} Byte, nicht {image.Length}.", nameof(image));

            string temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
            try
            {
                File.WriteAllBytes(temporaryPath, image);
                File.Move(temporaryPath, path, overwrite: true);
            }
            catch
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Der ursprüngliche Fehler ist der wichtigere
                }

                throw;
            }
        }
    }
}
