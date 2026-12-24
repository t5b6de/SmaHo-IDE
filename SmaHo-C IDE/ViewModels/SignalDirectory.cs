using SmaHo_C_IDE.Models;

namespace SmaHo_C_IDE.ViewModels
{
    /// <summary>
    /// Fundstelle einer Signal-Flagge. Verwiesen wird über <paramref name="PageId"/> (nur zur Laufzeit gültig);
    /// Titel und Nummer der Seite dienen nur der Anzeige, weil Seitennamen mehrfach vorkommen dürfen.
    /// </summary>
    public sealed record SignalLocation(int PageId, int PageNumber, string PageTitle, SignalFlagViewModel Flag)
    {
        /// <summary>Auch bei gleichnamigen Seiten eindeutig.</summary>
        public string PageLabel => $"{PageNumber}: {PageTitle}";
    }

    /// <summary>
    /// Momentaufnahme aller Signal-Flaggen des Projekts, wird nach jeder Änderung neu erstellt.
    /// Verknüpft Quellen und Ziele ausschließlich über den Signalnamen.
    /// </summary>
    public sealed class SignalDirectory
    {
        private readonly List<SignalLocation> _sources;
        private readonly ILookup<string, SignalLocation> _targets;

        public SignalDirectory(IEnumerable<SignalLocation> flags)
        {
            All = flags.ToList();
            _sources = All
                .Where(l => l.Flag.IsSource && l.Flag.SignalName != null)
                .OrderBy(l => l.Flag.SignalName, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            _targets = All
                .Where(l => !l.Flag.IsSource && l.Flag.SignalName != null)
                .ToLookup(l => l.Flag.SignalName!, SignalFlagModel.NameComparer);
        }

        public IReadOnlyList<SignalLocation> All { get; }

        /// <summary>Alle benannten Quellen, nach Namen sortiert.</summary>
        public IReadOnlyList<SignalLocation> Sources => _sources;

        /// <summary>Anzahl der Ziele, die kein Signal erhalten (Quelle fehlt oder noch keine gewählt).</summary>
        public int UnresolvedTargetCount => All.Count(l => !l.Flag.IsSource && FindSource(l.Flag.SignalName) == null);

        /// <summary>Name eines Signals mit mehr als einer Quelle; null, wenn alle eindeutig sind.</summary>
        public string? FindDuplicateSource() => _sources
            .GroupBy(l => l.Flag.SignalName!, SignalFlagModel.NameComparer)
            .FirstOrDefault(g => g.Count() > 1)?.Key;

        public SignalLocation? FindSource(string? name) => name == null
            ? null
            : _sources.Find(l => SignalFlagModel.NameComparer.Equals(l.Flag.SignalName, name));

        public IReadOnlyList<SignalLocation> FindTargets(string? name) => name == null ? [] : _targets[name].ToList();

        /// <summary>Gegenstellen einer Flagge: alle Ziele einer Quelle bzw. die Quelle eines Ziels.</summary>
        public IReadOnlyList<SignalLocation> FindCounterparts(SignalFlagViewModel flag)
        {
            if (flag.IsSource)
                return FindTargets(flag.SignalName);

            return FindSource(flag.SignalName) is { } source ? [source] : [];
        }
    }
}
