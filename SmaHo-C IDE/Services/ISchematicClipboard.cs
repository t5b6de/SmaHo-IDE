using System.IO;

namespace SmaHo_C_IDE.Services
{
    /// <summary>Zwischenablage für kopierte Teile eines Schaltplans. In Tests ersetzbar.</summary>
    public interface ISchematicClipboard
    {
        /// <exception cref="ClipboardUnavailableException">Die Zwischenablage ist gesperrt.</exception>
        void Write(string text);

        /// <summary>Zuletzt mit <see cref="Write"/> abgelegter Text, auch aus einem anderen Fenster; null, wenn etwas anderes darin liegt.</summary>
        /// <exception cref="ClipboardUnavailableException">Die Zwischenablage ist gesperrt.</exception>
        /// <exception cref="InvalidDataException">Der Inhalt ist nicht lesbar.</exception>
        string? Read();
    }

    /// <summary>Ein anderes Programm hält die Zwischenablage gerade geöffnet.</summary>
    public sealed class ClipboardUnavailableException(Exception innerException)
        : Exception("Die Zwischenablage wird gerade von einem anderen Programm verwendet. Bitte erneut versuchen.", innerException);
}
