using SmaHo_C_IDE.Compiler;
using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using System.ComponentModel;

namespace SmaHo_C_IDE.ViewModels
{
    /// <summary>
    /// Fundstelle einer Meldung, aufgelöst zum Zeitpunkt der Prüfung. Seite und Gatter können inzwischen gelöscht oder
    /// durch Undo ersetzt sein; die Bezeichnung des Gatters zeigt den geprüften Stand, die der Seite den aktuellen
    /// (<see cref="SchematicCheckViewModel.UpdatePageLabels"/>).
    /// </summary>
    /// <param name="PageId">Nur zur Laufzeit gültig (<c>EditorPage.Id</c>).</param>
    /// <param name="Gate">Null, wenn kein Gatter beteiligt ist.</param>
    public sealed record CheckLocation(int PageId, string PageLabel, LogicGateBaseViewModel? Gate)
    {
        /// <summary>Bezeichnung wie in den Meldungen des Compilers, z. B. "B12".</summary>
        public string? GateLabel { get; } = Gate == null ? null : GetLabel(Gate.Model);

        public string Text => GateLabel == null ? $"Zeichnung {PageLabel}" : $"{GateLabel} (Zeichnung {PageLabel})";

        private static string GetLabel(LogicGateBaseModel gate)
        {
            if (gate is SignalFlagModel flag)
                return GateTypeInfo.GetDisplayName(gate.GateType) + (flag.SignalName == null ? " ohne Namen" : $" \"{flag.SignalName}\"");

            return $"{GatePool.Get(gate.GateType).Prefix}{gate.Id}";
        }
    }

    public sealed record CheckMessageViewModel(MessageSeverity Severity, string Text, IReadOnlyList<CheckLocation> Locations)
    {
        public bool IsError => Severity == MessageSeverity.Error;
        public string SeverityText => IsError ? "Fehler" : "Warnung";
    }

    public sealed record ResourceUsageViewModel(ResourceUsage Usage)
    {
        public string Name => Usage.Resource switch
        {
            ControllerResource.StandardGates => GateTypeInfo.GetPoolName(GateType.And),
            ControllerResource.Delays => GateTypeInfo.GetPoolName(GateType.DelayOn),
            ControllerResource.Mds => GateTypeInfo.GetPoolName(GateType.Mds),
            ControllerResource.Lists => "Listen (Verteiler)",
            ControllerResource.Inputs => GateTypeInfo.GetPoolName(GateType.DIn),
            ControllerResource.Outputs => GateTypeInfo.GetPoolName(GateType.DOut),
            ControllerResource.VirtualInputs => GateTypeInfo.GetPoolName(GateType.VIn),
            ControllerResource.VirtualOutputs => GateTypeInfo.GetPoolName(GateType.VOut),
            ControllerResource.Leds => GateTypeInfo.GetPoolName(GateType.Led),
            _ => Usage.Resource.ToString()
        };

        public string UsageText => $"{Usage.Used?.ToString() ?? "unbekannt"} / {Usage.Available}";
        public bool IsExceeded => Usage.IsExceeded;

        public string? ToolTip => Usage.Resource == ControllerResource.Lists
            ? "Jeder Ausgang mit mehreren Zielen belegt mindestens eine Liste."
                + (Usage.Used == null ? " Die Anzahl steht erst fest, wenn die Fehler im Schaltplan behoben sind." : string.Empty)
            : null;
    }

    /// <summary>
    /// Ergebnis der Schaltplanprüfung. Es bleibt nach Änderungen stehen, gilt dann aber als veraltet.
    /// </summary>
    public sealed class SchematicCheckViewModel : INotifyPropertyChanged
    {
        private bool _isExpanded;
        private CheckMessageViewModel? _lastMessage;
        private int _lastLocation;

        public event PropertyChangedEventHandler? PropertyChanged;

        public bool IsExpanded
        {
            get => _isExpanded;
            set
            {
                if (_isExpanded == value) return;
                _isExpanded = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
            }
        }

        /// <summary>False, solange das Projekt noch nicht geprüft wurde.</summary>
        public bool HasResult { get; private set; }

        /// <summary>Der Schaltplan wurde seit der Prüfung geändert.</summary>
        public bool IsOutdated { get; private set; }

        /// <summary>Fehler zuerst, dann Warnungen.</summary>
        public IReadOnlyList<CheckMessageViewModel> Messages { get; private set; } = [];

        public IReadOnlyList<ResourceUsageViewModel> Usage { get; private set; } = [];

        public int ErrorCount => Messages.Count(m => m.IsError);
        public int WarningCount => Messages.Count - ErrorCount;

        /// <summary>Geprüft und nichts zu beanstanden.</summary>
        public bool IsClean => HasResult && Messages.Count == 0;

        public string SummaryText => !HasResult ? "noch nicht geprüft (F7)"
            : IsClean ? "keine Fehler, keine Warnungen"
            : $"{ErrorCount} Fehler, {WarningCount} {(WarningCount == 1 ? "Warnung" : "Warnungen")}";

        /// <param name="expand">False lässt die Liste so weit auf- oder zugeklappt, wie sie ist.</param>
        public void ShowResult(IReadOnlyList<CheckMessageViewModel> messages, IEnumerable<ResourceUsage> usage, bool expand)
        {
            Set(true, messages, usage.Select(u => new ResourceUsageViewModel(u)).ToList());
            if (expand)
                IsExpanded = true;
        }

        public void Clear() => Set(false, [], []);

        public void MarkOutdated()
        {
            if (!HasResult || IsOutdated)
                return;

            IsOutdated = true;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsOutdated)));
        }

        /// <summary>
        /// Führt Nummern und Namen der Seiten nach, wenn sie verschoben, umbenannt oder gelöscht wurden.
        /// Fundstellen auf gelöschten Seiten behalten ihre Beschriftung.
        /// </summary>
        /// <param name="labels">Beschriftung je Seiten-ID.</param>
        public void UpdatePageLabels(IReadOnlyDictionary<int, string> labels)
        {
            bool IsStale(CheckLocation location) => labels.TryGetValue(location.PageId, out var label) && label != location.PageLabel;
            if (!Messages.Any(m => m.Locations.Any(IsStale)))
                return;

            var messages = Messages
                .Select(m => m.Locations.Any(IsStale)
                    ? m with { Locations = m.Locations.Select(l => IsStale(l) ? l with { PageLabel = labels[l.PageId] } : l).ToList() }
                    : m)
                .ToList();

            // Weiterspringen soll dort fortsetzen, wo es war
            int last = Messages.ToList().FindIndex(m => ReferenceEquals(m, _lastMessage));
            _lastMessage = last >= 0 ? messages[last] : null;
            Messages = messages;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Messages)));
        }

        /// <summary>
        /// Fundstelle für den nächsten Sprung: beim ersten Aufruf für eine Meldung die erste, danach reihum die weiteren.
        /// Null, wenn die Meldung keine hat.
        /// </summary>
        public CheckLocation? MoveToNextLocation(CheckMessageViewModel message)
        {
            if (message.Locations.Count == 0)
                return null;

            _lastLocation = ReferenceEquals(message, _lastMessage) ? (_lastLocation + 1) % message.Locations.Count : 0;
            _lastMessage = message;
            return message.Locations[_lastLocation];
        }

        private void Set(bool hasResult, IReadOnlyList<CheckMessageViewModel> messages, IReadOnlyList<ResourceUsageViewModel> usage)
        {
            HasResult = hasResult;
            IsOutdated = false;
            Messages = messages;
            Usage = usage;
            _lastMessage = null;

            // Leerer Name = alle Eigenschaften neu lesen
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        }
    }
}
