using SmaHo_C_IDE.Models;
using System.Globalization;
using System.Text;

namespace SmaHo_C_IDE.V1
{
    /// <summary>Bericht zu einer umgewandelten Datei, Grundlage für die spätere Anpassung von Hand.</summary>
    public static class Report
    {
        /// <summary>Ab hier hängen die Eingänge an Erweiterungsplatinen (<c>MCP_BUS_COUNT * 8</c>).</summary>
        private const int FirstExternalInput = 64;

        private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

        public static string Create(V1Dump dump, V1Result result, string sourceName)
        {
            var text = new StringBuilder();
            string title = $"Umwandlung von Firmware 1.20: {sourceName}";
            text.AppendLine(title).AppendLine(new string('=', title.Length)).AppendLine();
            text.AppendLine("Bezeichnungen: I = Eingang, Q = Ausgang, B = Standardgatter, D = Verzögerungsglied, M = MDS.");
            text.AppendLine("Die Namen in diesem Bericht sind ungekürzt.");

            var functions = result.Functions;
            var driven = functions.SelectMany(f => f.Groups).SelectMany(V1Function.GetOutputs).ToHashSet();
            var usedGroups = functions.SelectMany(f => f.Groups).Select(g => g.Index).ToHashSet();
            var usedMds = functions.Where(f => f.Mds != null).Select(f => f.Mds!.Index).ToHashSet();

            Section($"Funktionen ({functions.Count})", functions.Select(f => Describe(dump, f)), separate: true);
            Section("Gekürzte Namen (höchstens 32 Byte, Umlaute zählen doppelt)", GetShortenedNames(dump));
            Section("Ausgänge ohne Funktion (schaltet ioBroker direkt oder sie sind unbenutzt)",
                Enumerable.Range(0, V1Converter.OutputCount).Where(o => dump.OutputNames[o] != null && !driven.Contains(o)).Select(o => Output(dump, o)),
                "Sie stehen mit ihrem Namen im Projekt, aber nicht in einer Zeichnung.");
            Section("Eingänge ohne Funktion (wertet ioBroker aus oder sie sind unbenutzt)",
                dump.Inputs.Where(i => i.Type == V1InputType.Unconfigured && i.Name != null).Select(Input),
                "Sie stehen mit ihrem Namen im Projekt, aber nicht in einer Zeichnung.");
            Section("Ungenutzte Gruppen (kein Eingang steuert sie an)",
                dump.Groups.Where(g => g.Outputs != null && !usedGroups.Contains(g.Index)).Select(g => DescribeUnused(dump, g)),
                "Die Zeiten galten nur für Zeitfunktionen, sonst können es zufällige Reste sein.");
            Section("Ungenutzte MDS", dump.Mds.Where(m => m.IsConfigured && !usedMds.Contains(m.Index))
                .Select(m => $"MDS {m.Index}{Quote(m.Name)}: Gruppen Out {m.Output}, On {m.LedA}, Off {m.LedB}"));
            Section("Weggelassen (Ausgänge und Eingänge ab 128)", GetOmitted(dump, functions));
            Section("Unterschiede zum alten Verhalten", GetDifferences(functions), separate: true);
            Section("Hinweise der Schaltplanprüfung", result.Warnings);
            return text.ToString();

            void Section(string heading, IEnumerable<string> lines, string? note = null, bool separate = false)
            {
                text.AppendLine().AppendLine(heading).AppendLine(new string('-', heading.Length));
                var all = lines.ToList();
                if (all.Count == 0)
                    all.Add("Keine");
                else if (note != null)
                    text.AppendLine(note);
                text.AppendLine(string.Join(separate ? Environment.NewLine + Environment.NewLine : Environment.NewLine, all));
            }
        }

        private static string Describe(V1Dump dump, V1Function function)
        {
            var lines = new List<string>();
            if (function.Mds is { } mds)
            {
                lines.Add($"MDS {mds.Index}{Quote(mds.Name)} -> {function.GateLabel}");
                lines.Add(function.Signal != null
                    ? $"  Signal: {Input(function.Signal)}"
                    : "  Signal: fehlt, In bleibt offen. In AUTO ist Out daher immer aus. Vermutlich gleicht ioBroker dieses MDS mit einer anderen Steuerung ab.");
                lines.AddRange(function.Buttons.Select(b => $"  Modus-Taster: {Input(b)}"));
                if (function.Buttons.Count == 0)
                    lines.Add("  Modus-Taster: keiner, bleibt immer in AUTO");
                foreach (var (role, group) in new[] { "Out", "On", "Off" }.Zip(function.Groups))
                    AddOutputs($"{role} (Gruppe {group.Index}{Quote(group.Name)})", group);
            }
            else
            {
                var group = function.Groups[0];
                string type = function.Type switch
                {
                    V1InputType.Button => "Taster (T-Flipflop",
                    V1InputType.DelayButton => "Zeittaster (flankengetriggertes Wischrelais",
                    _ => "Blinkschalter (RS-Flipflop mit Ein-/Ausschaltverzögerung"
                };
                lines.Add($"Gruppe {group.Index}{Quote(group.Name)}: {type} {function.GateLabel})");
                lines.AddRange(function.Buttons.Select(b => $"  Eingang: {Input(b)}"));
                if (function.Type != V1InputType.Button)
                    lines.Add($"  Zeiten: ein {Time(group.OnTime)}, aus/Sperre {Time(group.OffTime)}");
                AddOutputs("Ausgang", group);
            }

            return string.Join(Environment.NewLine, lines);

            void AddOutputs(string role, V1Group group)
            {
                var outputs = V1Function.GetOutputs(group).ToList();
                lines.AddRange(outputs.Select(o => $"  {role}: {Output(dump, o)}"));
                if (outputs.Count == 0)
                    lines.Add($"  {role}: kein Ausgang, bleibt offen");
            }
        }

        private static IEnumerable<string> GetShortenedNames(V1Dump dump) => dump.Inputs.Select(i => (Label: $"I{i.Index}", i.Name))
            .Concat(dump.OutputNames.Take(V1Converter.OutputCount).Select((name, o) => (Label: $"Q{o}", Name: name)))
            .Where(n => n.Name != null && NameShortener.Shorten(n.Name) != n.Name)
            .Select(n => $"{n.Label}: \"{n.Name}\" -> \"{NameShortener.Shorten(n.Name!)}\"");

        private static string DescribeUnused(V1Dump dump, V1Group group)
        {
            string outputs = group.Outputs!.Count == 0 ? "ohne Ausgänge" : string.Join(", ", group.Outputs.Select(o => Output(dump, o)));
            return $"Gruppe {group.Index}{Quote(group.Name)}: {outputs}; ein {Time(group.OnTime)}, aus {Time(group.OffTime)}";
        }

        private static IEnumerable<string> GetOmitted(V1Dump dump, IReadOnlyList<V1Function> functions)
        {
            foreach (var group in functions.SelectMany(f => f.Groups).DistinctBy(g => g.Index))
            {
                foreach (int output in group.Outputs!.Where(o => o >= V1Converter.OutputCount))
                    yield return $"{Output(dump, output)} aus Gruppe {group.Index}{Quote(group.Name)}";
            }

            for (int o = V1Converter.OutputCount; o < dump.OutputNames.Count; o++)
            {
                if (dump.OutputNames[o] != null)
                    yield return $"Name von {Output(dump, o)}";
            }

            foreach (var (index, name) in dump.UnusedInputNames)
                yield return $"Name von I{index} \"{name}\"";
        }

        /// <summary>Nur was auf diese Datei zutrifft.</summary>
        private static IEnumerable<string> GetDifferences(IReadOnlyList<V1Function> functions)
        {
            var timers = functions.Where(f => f.Type is V1InputType.DelayButton or V1InputType.BlinkSwitch).ToList();
            var mds = functions.Where(f => f.Mds != null).ToList();
            var shared = functions.Where(f => f.Buttons.Count > 1).ToList();
            var external = functions.SelectMany(f => f.Inputs).Where(i => i.Index >= FirstExternalInput).OrderBy(i => i.Index).ToList();

            if (functions.Any(f => f.Type == V1InputType.Button))
                yield return Join("Direktes Schalten durch ioBroker (Befehl OUT)",
                    "Früher kehrte ein Taster den wirklichen Zustand des ersten Ausgangs der Gruppe um. Jetzt merkt sich das T-Flipflop",
                    "seinen Zustand selbst und erfährt von OUT nichts. Schaltet ioBroker einen dieser Ausgänge direkt, scheint der nächste",
                    "Tastendruck wirkungslos. ioBroker sollte solche Ausgänge später über virtuelle Eingänge schalten.",
                    "Betroffen sind alle Taster mit T-Flipflop.");
            if (shared.Count > 0)
                yield return Join("Mehrere Taster gleichzeitig",
                    "Früher zählte jeder Tastendruck. Jetzt sind die Taster einer Funktion über OR verknüpft: Solange einer gedrückt ist,",
                    "bewirkt ein zweiter nichts. Das gilt auch für Taster, die beim Start gedrückt sind.",
                    $"Betroffen: {JoinGates(shared)}.");
            if (timers.Count > 0)
                yield return Join("Zeiten",
                    "Alle Zeiten sind um 0,1 s länger als früher, weil die neue Firmware einen Takt mehr zählt. Eingetragen sind die alten",
                    $"Werte. Betroffen: {JoinGates(timers)}.");
            if (external.Count > 0)
                yield return Join($"Eingänge ab I{FirstExternalInput} beim Start (Erweiterungsplatinen)",
                    "Früher wurden sie beim Start nicht ausgewertet: Ein schon aktives Signal wirkte erst, wenn sich an derselben",
                    "Achtergruppe von Eingängen etwas änderte. Jetzt wirkt es sofort. Betroffen:",
                    string.Join(Environment.NewLine, external.Select(i => $"  {Input(i)}")));
            if (mds.Count > 0)
                yield return Join("MDS und ioBroker",
                    "Die Befehle MDS_SET (Modus setzen) und MDS_CHG (Modus melden) gibt es nicht mehr. ioBroker erkennt den Modus nur noch",
                    "an den LED-Ausgängen und braucht zum Umschalten einen virtuellen Eingang an \"Modus +\" oder \"Modus −\".",
                    $"Betroffen: {JoinGates(mds)}.");
            yield return Join("Weitere Befehle von ioBroker",
                "SMART_SET (Tasterauswertung in der Steuerung abschalten) und TRG_INP (Tastendruck vortäuschen) gibt es nicht mehr.",
                "Die Logik läuft immer. Falls ioBroker bisher SMART_SET benutzt hat, würden Taster sonst doppelt ausgewertet.");

            static string Join(params string[] lines) => string.Join(Environment.NewLine, lines);

            static string JoinGates(IEnumerable<V1Function> functions) =>
                string.Join(", ", functions.Select(f => $"{f.GateLabel} ({(f.Mds != null ? $"MDS {f.Mds.Index}" : $"Gruppe {f.Groups[0].Index}")})"));
        }

        private static string Input(V1Input input) => $"I{input.Index}{Quote(input.Name)}";

        private static string Output(V1Dump dump, int output) => $"Q{output}{Quote(dump.OutputNames[output])}";

        private static string Quote(string? name) => name == null ? string.Empty : $" \"{name}\"";

        private static string Time(ushort time) => time switch
        {
            ushort.MaxValue => "nicht gesetzt",
            > DelayGateModel.MaxTime => $"{time} × 0,1 s (unzulässig lang)",
            _ => $"{(time / 10.0).ToString("0.0", German)} s"
        };
    }
}
