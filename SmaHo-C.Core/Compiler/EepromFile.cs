namespace SmaHo_C_IDE.Compiler
{
    /// <summary>
    /// EEPROM-Abbild als Datei: genau die <see cref="EepromLayout.Size"/> Byte des Speichers, ohne Kennung oder Version.
    /// </summary>
    public static class EepromFile
    {
        public const string FileExtension = ".bin";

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
