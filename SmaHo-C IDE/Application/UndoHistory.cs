using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.Application
{
    /// <summary>Serialisierter Inhalt einer Seite. <paramref name="PageId"/> gilt nur zur Laufzeit (<see cref="EditorPage.Id"/>).</summary>
    /// <param name="WireOrder">Alter der Leitungen (<see cref="NetGraphManager.DescribeDrawOrder"/>); steht nicht in der Projektdatei.</param>
    public sealed record PageSnapshot(int PageId, string Content, string WireOrder = "");

    /// <summary>Ein Stand des Projekts: alle Seiten in ihrer Reihenfolge und die projektweiten Namen der Ein-/Ausgänge.</summary>
    public sealed record ProjectSnapshot(IReadOnlyList<PageSnapshot> Pages, IReadOnlyList<IoNameDocument> IoNames)
    {
        public bool HasSameContent(ProjectSnapshot other) =>
            Pages.SequenceEqual(other.Pages) && IoNames.SequenceEqual(other.IoNames);

        /// <summary>True, wenn beide Stände dieselbe Projektdatei ergeben; <see cref="PageSnapshot.WireOrder"/> steht dort nicht.</summary>
        public bool HasSameFileContent(ProjectSnapshot other) =>
            Pages.Select(p => p.Content).SequenceEqual(other.Pages.Select(p => p.Content)) && IoNames.SequenceEqual(other.IoNames);

        /// <summary>IDs der Seiten, die es in <paramref name="other"/> nicht oder mit anderem Inhalt oder Namen gibt. Die Reihenfolge zählt nicht.</summary>
        public IReadOnlySet<int> FindPagesChangedSince(ProjectSnapshot other)
        {
            var contents = other.Pages.ToDictionary(p => p.PageId, p => p.Content);
            return Pages
                .Where(p => !contents.TryGetValue(p.PageId, out string? content) || content != p.Content)
                .Select(p => p.PageId)
                .ToHashSet();
        }
    }

    /// <summary>Unveränderlicher Stand für die automatische Sicherung, auch außerhalb des Oberflächen-Threads verwendbar.</summary>
    /// <param name="SavedText">Zuletzt gespeicherter Stand; leer, wenn es keinen gibt.</param>
    public sealed record BackupState(ProjectSettings Settings, ProjectSnapshot Snapshot, string SavedText)
    {
        /// <summary>Inhalt der vollständigen Projektdatei, wie <see cref="SchematicEditor.ExportProject"/> ihn ergäbe.</summary>
        public string ToText() => ProjectSerializer.Serialize(new ProjectDocument
        {
            Settings = Settings,
            IoNames = [.. Snapshot.IoNames],
            Pages = Snapshot.Pages.Select(p => ProjectSerializer.DeserializePage(p.Content)).ToList()
        });
    }

    /// <summary>
    /// Verlauf der Projektstände für Undo/Redo, nur im Arbeitsspeicher. Jeder Stand enthält alle Seiten;
    /// unveränderte Seiten teilen sich denselben <see cref="PageSnapshot"/> und kosten daher keinen Speicher.
    /// </summary>
    public sealed class UndoHistory
    {
        public const int MaxSteps = 100;

        private readonly List<Entry> _entries = [new Entry(string.Empty, new ProjectSnapshot([], []))];
        private int _index;

        public ProjectSnapshot Current => _entries[_index].State;

        public bool CanUndo => _index > 0;
        public bool CanRedo => _index < _entries.Count - 1;

        /// <summary>Beschreibung der Änderung, die <see cref="Undo"/> zurücknimmt; null, wenn nichts zurückzunehmen ist.</summary>
        public string? UndoDescription => CanUndo ? _entries[_index].Description : null;

        /// <summary>Beschreibung der Änderung, die <see cref="Redo"/> wiederholt; null, wenn nichts zu wiederholen ist.</summary>
        public string? RedoDescription => CanRedo ? _entries[_index + 1].Description : null;

        public ProjectSnapshot? UndoTarget => CanUndo ? _entries[_index - 1].State : null;
        public ProjectSnapshot? RedoTarget => CanRedo ? _entries[_index + 1].State : null;

        /// <summary>Verwirft den Verlauf, z. B. nach dem Öffnen eines anderen Projekts.</summary>
        public void Reset(ProjectSnapshot state)
        {
            _entries.Clear();
            _entries.Add(new Entry(string.Empty, state));
            _index = 0;
        }

        /// <summary>Nimmt einen neuen Stand auf. Gibt false zurück, wenn sich gegenüber dem aktuellen nichts geändert hat.</summary>
        public bool Record(string description, ProjectSnapshot state)
        {
            if (state.HasSameContent(Current))
                return false;

            _entries.RemoveRange(_index + 1, _entries.Count - _index - 1);
            _entries.Add(new Entry(description, state));
            if (_entries.Count > MaxSteps + 1)
                _entries.RemoveAt(0);

            _index = _entries.Count - 1;
            return true;
        }

        public void Undo()
        {
            if (!CanUndo)
                throw new InvalidOperationException("Nichts rückgängig zu machen.");
            _index--;
        }

        public void Redo()
        {
            if (!CanRedo)
                throw new InvalidOperationException("Nichts zu wiederholen.");
            _index++;
        }

        private sealed record Entry(string Description, ProjectSnapshot State);
    }
}
