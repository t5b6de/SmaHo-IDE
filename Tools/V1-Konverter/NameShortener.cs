using SmaHo_C_IDE.Models;
using System.Text.RegularExpressions;

namespace SmaHo_C_IDE.V1
{
    /// <summary>Kürzt Namen auf die 32 Byte der Firmware 2.x, und zwar nur so weit wie nötig.</summary>
    public static class NameShortener
    {
        private const int MinWordLength = 4;

        /// <summary>In dieser Reihenfolge, bis der Name passt.</summary>
        private static readonly (string Pattern, string Replacement)[] Steps =
        [
            (@"\s+", " "),
            ("[Bb]eleuchtung", "Bel."),
            ("steckdose", "stkd."),
            ("Steckdose", "Stkd."),
            (@"\bRechts\b", "re."),
            (@"\bLinks\b", "li."),
            (@"\brechts\b", "re."),
            (@"\blinks\b", "li."),
            ("chaltung", "chalt."),
            (@"\s+-\s+", "-"),
            (@",\s+", ","),
        ];

        public static string Shorten(string name)
        {
            foreach (var (pattern, replacement) in Steps)
            {
                if (Fits(name))
                    return name;
                name = Regex.Replace(name, pattern, replacement);
            }

            if (Fits(name))
                return name;

            foreach (string candidate in new[] { name, name.Replace(" (", "(") })
            {
                string shortened = ShortenWords(candidate);
                if (Fits(shortened))
                    return shortened;
            }

            int length = name.Length;
            while (!Fits(name[..length] + "…") || char.IsHighSurrogate(name[length - 1]))
                length--;
            return name[..length].TrimEnd() + "…";
        }

        /// <summary>
        /// Kürzt reihum das jeweils längste Wort. Anders als beim Abschneiden am Ende bleiben ähnliche Namen so unterscheidbar.
        /// </summary>
        private static string ShortenWords(string name)
        {
            var words = Regex.Matches(name, @"\p{L}+(?!\p{L}|\.)").Select(w => (w.Index, w.Length, Kept: w.Length)).ToList();
            string shortened = name;
            while (!Fits(shortened))
            {
                int longest = Enumerable.Range(0, words.Count).DefaultIfEmpty(-1).MaxBy(i => i < 0 ? 0 : words[i].Kept);
                if (longest < 0 || words[longest].Kept <= MinWordLength)
                    break;

                // Der Punkt belegt selbst ein Zeichen, ein einzelner Buchstabe weniger bringt daher nichts
                var word = words[longest];
                words[longest] = word with { Kept = Math.Max(MinWordLength, word.Kept - (word.Kept == word.Length ? 2 : 1)) };

                shortened = name;
                foreach (var (index, length, kept) in words.Where(w => w.Kept < w.Length).Reverse())
                    shortened = $"{shortened[..(index + kept)]}.{shortened[(index + length)..]}";
            }

            return shortened;
        }

        private static bool Fits(string name) => IoPort.GetNameByteCount(name) <= IoPort.MaxNameBytes;
    }
}
