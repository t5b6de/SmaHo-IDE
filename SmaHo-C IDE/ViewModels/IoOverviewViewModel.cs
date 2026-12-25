using SmaHo_C_IDE.Models;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;

namespace SmaHo_C_IDE.ViewModels
{
    /// <summary>
    /// Tabelle aller Ein-/Ausgänge, auch der nicht platzierten, zum Bearbeiten ihrer Namen.
    /// Arbeitet auf einer Kopie; übernommen wird sie erst durch <c>SchematicEditor.ApplyIoOverview</c>.
    /// </summary>
    public sealed class IoOverviewViewModel : INotifyPropertyChanged
    {
        private readonly ListCollectionView _view;
        private string _searchText = string.Empty;
        private bool _onlyUsed;

        public event PropertyChangedEventHandler? PropertyChanged;

        public IoOverviewViewModel(IoPortDirectory directory)
        {
            Groups =
            [
                new IoOverviewGroup(GateType.DIn, "Physische Eingänge"),
                new IoOverviewGroup(GateType.DOut, "Physische Ausgänge"),
                new IoOverviewGroup(GateType.VIn, "Virtuelle Eingänge"),
                new IoOverviewGroup(GateType.VOut, "Virtuelle Ausgänge")
            ];
            Rows = Groups
                .SelectMany(group => Enumerable.Range(0, IoPort.GetCount(group.Type)), (group, id) => new IoOverviewRow(
                    group, id, directory.Names.GetName(group.Type, id), directory.FindGate(group.Type, id)?.PageLabel))
                .ToList();

            foreach (var row in Rows)
                row.PropertyChanged += (_, _) => NotifyValidity();

            _view = new ListCollectionView(Rows) { Filter = row => Matches((IoOverviewRow)row) };
            _view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(IoOverviewRow.Group)));
        }

        public IReadOnlyList<IoOverviewGroup> Groups { get; }

        /// <summary>Alle Ports, unabhängig vom Filter.</summary>
        public List<IoOverviewRow> Rows { get; }

        /// <summary>
        /// Gefilterte und gruppierte Zeilen. Neu gefiltert wird nur beim Ändern von Suche oder Filter,
        /// damit eine Zeile nicht während der Eingabe ihres Namens verschwindet.
        /// </summary>
        public ICollectionView View => _view;

        /// <summary>
        /// Teil eines Namens, Portnummer oder Anfang einer Portbezeichnung wie "VQ1".
        /// Eine Suche klappt alle Gruppen auf, damit kein Treffer verborgen bleibt.
        /// </summary>
        public string SearchText
        {
            get => _searchText;
            set
            {
                if (_searchText == value) return;
                _searchText = value;
                if (!string.IsNullOrWhiteSpace(value))
                {
                    foreach (var group in Groups)
                        group.IsExpanded = true;
                }

                RefreshView(nameof(SearchText));
            }
        }

        /// <summary>Zeigt nur Ports, die platziert sind oder einen Namen haben.</summary>
        public bool OnlyUsed
        {
            get => _onlyUsed;
            set
            {
                if (_onlyUsed == value) return;
                _onlyUsed = value;
                RefreshView(nameof(OnlyUsed));
            }
        }

        public string CountText => $"{_view.Count} von {Rows.Count} Ports";

        public bool IsValid => Rows.TrueForAll(r => !r.HasError);

        /// <summary>
        /// Nennt den ersten ungültigen Namen, da dieser durch den Filter oder eine zugeklappte Gruppe verborgen sein kann. Leer, wenn alles gültig ist.
        /// </summary>
        public string ErrorText
        {
            get
            {
                var invalid = Rows.FindAll(r => r.HasError);
                return invalid.Count switch
                {
                    0 => string.Empty,
                    1 => $"{invalid[0].PortLabel}: {invalid[0].Error}",
                    _ => $"{invalid.Count} ungültige Namen. {invalid[0].PortLabel}: {invalid[0].Error}"
                };
            }
        }

        public string VirtualNameHint => IoPort.VirtualNameHint;

        private bool Matches(IoOverviewRow row)
        {
            if (OnlyUsed && !row.IsPlaced && IoPort.NormalizeName(row.Name) == null)
                return false;

            string search = SearchText.Trim();
            return search.Length == 0
                || row.PortLabel.StartsWith(search, StringComparison.OrdinalIgnoreCase)
                || row.Id.ToString(CultureInfo.InvariantCulture).StartsWith(search, StringComparison.Ordinal)
                || row.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase);
        }

        private void RefreshView(string propertyName)
        {
            _view.Refresh();
            Notify(propertyName);
            Notify(nameof(CountText));
        }

        private void NotifyValidity()
        {
            Notify(nameof(IsValid));
            Notify(nameof(ErrorText));
        }

        private void Notify(string propertyName) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    /// <summary>Auf- und zuklappbare Gruppe der Tabelle, siehe <see cref="IoOverviewViewModel"/>.</summary>
    public sealed class IoOverviewGroup(GateType type, string title) : INotifyPropertyChanged
    {
        private bool _isExpanded = true;

        public event PropertyChangedEventHandler? PropertyChanged;

        public GateType Type { get; } = type;

        public string Title { get; } = title;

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
    }

    /// <summary>Ein Port in der Tabelle, siehe <see cref="IoOverviewViewModel"/>.</summary>
    public sealed class IoOverviewRow : INotifyPropertyChanged
    {
        private readonly string _originalName;
        private string _name;

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <param name="pageLabel">Seite des Gatters; null, wenn der Port nicht platziert ist.</param>
        public IoOverviewRow(IoOverviewGroup group, int id, string? name, string? pageLabel)
        {
            Group = group;
            Id = id;
            PortLabel = IoPort.GetLabel(Type, id);
            PageText = pageLabel ?? string.Empty;
            IsPlaced = pageLabel != null;
            _originalName = _name = name ?? string.Empty;
        }

        public IoOverviewGroup Group { get; }

        public GateType Type => Group.Type;

        public int Id { get; }

        public string PortLabel { get; }

        public string PageText { get; }

        public bool IsPlaced { get; }

        public string Name
        {
            get => _name;
            set
            {
                if (_name == value) return;
                _name = value;
                Error = IoPort.ValidateName(value);

                // Leerer Name = alle Eigenschaften neu lesen
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
            }
        }

        public string BytesText => $"{IoPort.GetNameByteCount(Name)} / {IoPort.MaxNameBytes}";

        /// <summary>Fehlermeldung zum Namen; null, wenn er zulässig ist.</summary>
        public string? Error { get; private set; }

        public bool HasError => Error != null;

        public bool IsChanged => IoPort.NormalizeName(Name) != IoPort.NormalizeName(_originalName);
    }
}
