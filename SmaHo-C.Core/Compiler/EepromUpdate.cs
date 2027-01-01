namespace SmaHo_C_IDE.Compiler
{
    public enum EepromWriteKind
    {
        /// <summary>Namen; die laufende Logik liest sie nicht.</summary>
        Names,

        /// <summary>Leert vorübergehend eine Seite mit Eingängen oder Verzögerungen, damit nichts mehr die Logik anstößt.</summary>
        Silence,

        /// <summary>Endgültiger Inhalt einer Seite der Logik.</summary>
        Logic
    }

    public sealed record EepromWrite(int Page, byte[] Data, EepromWriteKind Kind);

    /// <summary>
    /// Weg vom vorhandenen zum gewünschten Inhalt des EEPROM. Die Steuerung liest ihre Logik laufend daraus und arbeitet
    /// während des Schreibens weiter, daher ist die Reihenfolge wichtig:
    /// <list type="number">
    /// <item>Namen: ohne Einfluss auf die Logik. Scheitert es hier, läuft die alte vollständig weiter.</item>
    /// <item>Alle Auslöser leeren, also Eingänge und Verzögerungen. Danach entsteht kein Ereignis mehr, und die Ausgänge
    /// bleiben stehen, egal wie alte und neue Gatter zusammenpassen.</item>
    /// <item>Gatter, dann Verzögerungen, zuletzt die Eingänge: Ausgelöst wird die Logik erst wieder, wenn sie vollständig ist.</item>
    /// </list>
    /// Ändert sich nur eine Seite oder ändern sich nur Eingänge, entsteht kein gefährlicher Mischzustand und das Leeren entfällt.
    /// </summary>
    public sealed class EepromUpdate
    {
        private static readonly int FirstGatePage = GetPage(EepromLayout.GatesStart);
        private static readonly int LogicPageCount = GetPage(EepromLayout.LogicEnd - 1) + 1;
        private static readonly int FirstNamePage = GetPage(EepromLayout.NamesStart);
        private static readonly int FirstDelayPage = GetPage(EepromLayout.DelaysStart);
        private static readonly int LastDelayPage = GetPage(EepromLayout.DelaysEnd - 1);

        private EepromUpdate(IReadOnlyList<int> changedPages, IReadOnlyList<EepromWrite> writes)
        {
            ChangedPages = changedPages;
            Writes = writes;
        }

        /// <summary>Seiten, die sich im Ergebnis unterscheiden, aufsteigend.</summary>
        public IReadOnlyList<int> ChangedPages { get; }

        /// <summary>Schreibvorgänge in ihrer Reihenfolge. Geleerte Seiten kommen zweimal vor.</summary>
        public IReadOnlyList<EepromWrite> Writes { get; }

        /// <summary>Seiten mit Logik und Namen. Der freie Bereich dazwischen wird weder verglichen noch geschrieben.</summary>
        public static IReadOnlyList<int> ManagedPages { get; } =
            [.. Enumerable.Range(0, LogicPageCount), .. Enumerable.Range(FirstNamePage, GetPage(EepromLayout.Size) - FirstNamePage)];

        public static ReadOnlySpan<byte> GetPageData(byte[] image, int page) =>
            image.AsSpan(page * EepromLayout.PageSize, EepromLayout.PageSize);

        /// <exception cref="ArgumentException">Kein vollständiges Abbild.</exception>
        public static EepromUpdate Create(byte[] current, byte[] target)
        {
            if (current.Length != EepromLayout.Size || target.Length != EepromLayout.Size)
                throw new ArgumentException($"Ein Abbild hat {EepromLayout.Size} Byte.");

            var changed = ManagedPages.Where(p => !GetPageData(current, p).SequenceEqual(GetPageData(target, p))).ToList();
            var writes = changed.Where(p => p >= FirstNamePage).Select(p => CreateWrite(p, EepromWriteKind.Names)).ToList();
            var logic = changed.Where(p => p < LogicPageCount).ToList();
            if (logic.Count <= 1 || logic.TrueForAll(p => p < FirstGatePage))
            {
                writes.AddRange(logic.Select(p => CreateWrite(p, EepromWriteKind.Logic)));
                return new EepromUpdate(changed, writes);
            }

            byte[] empty = Enumerable.Repeat(EepromLayout.Unused, EepromLayout.PageSize).ToArray();
            int[] inputPages = Enumerable.Range(0, FirstGatePage).ToArray();
            int[] delayPages = Enumerable.Range(FirstDelayPage, LastDelayPage - FirstDelayPage + 1).ToArray();

            writes.AddRange(inputPages.Concat(delayPages)
                .Where(p => !GetPageData(current, p).SequenceEqual(empty))
                .Select(p => new EepromWrite(p, empty, EepromWriteKind.Silence)));
            writes.AddRange(logic.Except(inputPages).Except(delayPages).Select(p => CreateWrite(p, EepromWriteKind.Logic)));

            // Diese Seiten sind jetzt leer, also auch unveränderte wiederherstellen
            writes.AddRange(delayPages.Concat(inputPages)
                .Where(p => !GetPageData(target, p).SequenceEqual(empty))
                .Select(p => CreateWrite(p, EepromWriteKind.Logic)));
            return new EepromUpdate(changed, writes);

            EepromWrite CreateWrite(int page, EepromWriteKind kind) => new(page, GetPageData(target, page).ToArray(), kind);
        }

        private static int GetPage(int address) => address / EepromLayout.PageSize;
    }
}
