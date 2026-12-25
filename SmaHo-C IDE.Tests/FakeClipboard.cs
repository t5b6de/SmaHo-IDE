using SmaHo_C_IDE.Services;

namespace SmaHo_C_IDE.Tests
{
    /// <summary>Ersetzt die Windows-Zwischenablage, damit Tests den Inhalt des Benutzers nicht überschreiben.</summary>
    internal sealed class FakeClipboard : ISchematicClipboard
    {
        public string? Text { get; set; }

        /// <summary>Verhält sich, als hielte ein anderes Programm die Zwischenablage geöffnet.</summary>
        public bool IsLocked { get; set; }

        public void Write(string text)
        {
            ThrowIfLocked();
            Text = text;
        }

        public string? Read()
        {
            ThrowIfLocked();
            return Text;
        }

        private void ThrowIfLocked()
        {
            if (IsLocked)
                throw new ClipboardUnavailableException(new InvalidOperationException());
        }
    }
}
