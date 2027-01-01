namespace SmaHo_C_IDE.Compiler
{
    /// <summary>Art einer Meldung beim Dekodieren, unabhängig vom Wortlaut.</summary>
    public enum DecodeMessageCode
    {
        // Fehler
        InvalidSize,

        /// <summary>Keine oder eine unbekannte Formatseite; weitere Meldungen gibt es dann nicht.</summary>
        InvalidFormat,
        InvalidGateType,
        InvalidTime,
        InvalidListCount,
        InvalidTarget,
        ListLoop,
        MultipleDrivers,

        // Warnungen
        UnusedEntryWithData,
        UnusedList,
        InvalidName,
    }

    /// <summary>
    /// Meldung zu einem EEPROM-Abbild mit einem Text für den Benutzer. Anders als <see cref="CompilerMessage"/> ohne
    /// Fundstelle, weil es zum Abbild noch keinen Schaltplan gibt.
    /// </summary>
    public sealed record DecodeMessage(MessageSeverity Severity, DecodeMessageCode Code, string Text);

    /// <summary>Sammelt Meldungen und kürzt lange Reihen gleicher Art, wie sie ein fremdes Abbild ergibt.</summary>
    internal sealed class DecodeMessageCollector
    {
        /// <summary>So viele Meldungen einer Art werden einzeln genannt.</summary>
        public const int MaxPerCode = 20;

        private readonly List<DecodeMessage> _messages = [];

        public bool HasErrors => _messages.Exists(m => m.Severity == MessageSeverity.Error);

        public void Error(DecodeMessageCode code, string text) => _messages.Add(new DecodeMessage(MessageSeverity.Error, code, text));

        public void Warning(DecodeMessageCode code, string text) => _messages.Add(new DecodeMessage(MessageSeverity.Warning, code, text));

        /// <summary>Fehler zuerst, Meldungen einer Art zusammen.</summary>
        public IReadOnlyList<DecodeMessage> ToList() => _messages
            .GroupBy(m => (m.Severity, m.Code))
            .OrderByDescending(g => g.Key.Severity)
            .ThenBy(g => g.Key.Code)
            .SelectMany(g => g.Count() <= MaxPerCode
                ? g
                : g.Take(MaxPerCode).Append(new DecodeMessage(g.Key.Severity, g.Key.Code,
                    $"… und {g.Count() - MaxPerCode} weitere {(g.Key.Severity == MessageSeverity.Error ? "Fehler" : "Warnungen")} dieser Art.")))
            .ToList();
    }
}
