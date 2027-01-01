namespace SmaHo_C_IDE.Compiler
{
    public enum MessageSeverity
    {
        Warning,

        /// <summary>Der Schaltplan lässt sich nicht übersetzen.</summary>
        Error,
    }

    /// <summary>Art einer Meldung, unabhängig vom Wortlaut.</summary>
    public enum MessageCode
    {
        // Fehler
        InvalidGateType,
        InvalidId,
        DuplicateId,
        InvalidTime,
        UnknownPin,
        InvalidReference,
        MultipleDrivers,
        DuplicateSignalSource,
        UnnamedSignal,
        SignalTargetWithoutSource,
        SignalLoop,
        CombinationalLoop,
        InvalidIoName,
        TooManyLists,

        // Warnungen
        GateWithoutInput,
        GateOutputUnused,
        UndrivenNet,
        UndrivenSignalSource,
        UnconnectedIo,
        LedWithoutEnable,
        TooManyEvents,
    }

    /// <summary>
    /// Fundstelle im <see cref="Models.Project.ProjectDocument"/>.
    /// </summary>
    /// <param name="PageIndex">Index in <c>ProjectDocument.Pages</c>; Seitennamen sind nicht eindeutig.</param>
    /// <param name="GateKey"><c>GateDocument.Key</c> auf dieser Seite; null, wenn kein Gatter beteiligt ist.</param>
    public readonly record struct MessageLocation(int PageIndex, int? GateKey);

    /// <summary>Meldung der Schaltplanprüfung mit einem Text für den Benutzer.</summary>
    public sealed class CompilerMessage
    {
        internal CompilerMessage(MessageSeverity severity, MessageCode code, string text, IReadOnlyList<MessageLocation> locations)
        {
            Severity = severity;
            Code = code;
            Text = text;
            Locations = locations;
        }

        public MessageSeverity Severity { get; }

        public MessageCode Code { get; }

        public string Text { get; }

        /// <summary>
        /// Alle beteiligten Stellen, z. B. jedes Gatter einer Schleife. Leer nur bei Angaben, die im Schaltplan
        /// nicht vorkommen: Namen von Ports ohne platziertes Gatter.
        /// </summary>
        public IReadOnlyList<MessageLocation> Locations { get; }

        /// <summary>Stelle, zu der die Oberfläche springt; null, wenn es keine gibt.</summary>
        public MessageLocation? Location => Locations.Count > 0 ? Locations[0] : null;

        public override string ToString() => $"{Severity} {Code}: {Text}";
    }

    /// <summary>Sammelt Meldungen, damit die Prüfung nicht beim ersten Fehler abbricht.</summary>
    internal sealed class MessageCollector
    {
        private readonly List<CompilerMessage> _messages = [];

        public bool HasErrors => _messages.Exists(m => m.Severity == MessageSeverity.Error);

        public void AddRange(IEnumerable<CompilerMessage> messages) => _messages.AddRange(messages);

        public void Error(MessageCode code, string text, params MessageLocation[] locations) =>
            _messages.Add(new CompilerMessage(MessageSeverity.Error, code, text, locations));

        public void Warning(MessageCode code, string text, params MessageLocation[] locations) =>
            _messages.Add(new CompilerMessage(MessageSeverity.Warning, code, text, locations));

        /// <summary>Fehler zuerst, darin nach Seiten geordnet, Meldungen ohne Fundstelle am Anfang.</summary>
        public IReadOnlyList<CompilerMessage> ToSortedList() => _messages
            .OrderByDescending(m => m.Severity)
            .ThenBy(m => m.Location?.PageIndex ?? -1)
            .ToList();
    }
}
