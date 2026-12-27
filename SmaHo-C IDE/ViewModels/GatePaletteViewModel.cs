using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Services;
using System.ComponentModel;

namespace SmaHo_C_IDE.ViewModels
{
    /// <summary>Gattertyp in der Gatter-Leiste.</summary>
    public sealed class GatePaletteEntryViewModel(GateType type) : INotifyPropertyChanged
    {
        private bool _isActive;

        public event PropertyChangedEventHandler? PropertyChanged;

        public GateType Type { get; } = type;
        public string Name { get; } = GateTypeInfo.GetDisplayName(type);
        public string ToolTip { get; } = GateTypeInfo.GetToolTip(type);

        /// <summary>Dieser Typ wird gerade platziert.</summary>
        public bool IsActive
        {
            get => _isActive;
            internal set
            {
                if (_isActive == value) return;
                _isActive = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsActive)));
            }
        }
    }

    /// <summary>Ordner in der Gatter-Leiste.</summary>
    public sealed class GatePaletteGroupViewModel : INotifyPropertyChanged
    {
        private bool _isExpanded;

        public event PropertyChangedEventHandler? PropertyChanged;

        public GatePaletteGroups Key { get; }
        public string Title { get; }
        public IReadOnlyList<GatePaletteEntryViewModel> Entries { get; }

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

        /// <summary>Einer der Typen wird gerade platziert; zugeklappt trägt der Ordner die Hervorhebung.</summary>
        public bool HasActiveEntry => Entries.Any(e => e.IsActive);

        internal GatePaletteGroupViewModel(GatePaletteGroup group, bool isExpanded)
        {
            Key = group.Key;
            Title = group.Title;
            Entries = group.Types.Select(t => new GatePaletteEntryViewModel(t)).ToList();
            _isExpanded = isExpanded;
        }

        internal void SetActiveType(GateType type)
        {
            foreach (var entry in Entries)
                entry.IsActive = entry.Type == type;

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasActiveEntry)));
        }
    }

    /// <summary>
    /// Gatter-Leiste mit allen Gattertypen in Gruppen (<see cref="GatePalette"/>). Welcher Typ platziert wird,
    /// bestimmt allein der <c>SchematicEditor</c>.
    /// </summary>
    public sealed class GatePaletteViewModel : INotifyPropertyChanged
    {
        private bool _isVisible;
        private double _width;

        public event PropertyChangedEventHandler? PropertyChanged;

        public IReadOnlyList<GatePaletteGroupViewModel> Groups { get; }

        public bool IsVisible
        {
            get => _isVisible;
            set
            {
                if (_isVisible == value) return;
                _isVisible = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsVisible)));
            }
        }

        /// <summary>Breite in Bildschirmeinheiten, immer innerhalb der Grenzen von <see cref="GatePaletteSettings"/>.</summary>
        public double Width
        {
            get => _width;
            set
            {
                value = Math.Clamp(value, GatePaletteSettings.MinWidth, GatePaletteSettings.MaxWidth);
                if (_width == value) return;
                _width = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Width)));
            }
        }

        public GatePaletteViewModel(GatePaletteSettings settings)
        {
            _isVisible = settings.IsVisible;
            _width = settings.Width;
            Groups = GatePalette.Groups
                .Select(g => new GatePaletteGroupViewModel(g, settings.ExpandedGroups.HasFlag(g.Key)))
                .ToList();
        }

        public GatePaletteSettings ToSettings() => new()
        {
            IsVisible = IsVisible,
            Width = Width,
            ExpandedGroups = Groups.Where(g => g.IsExpanded).Aggregate(GatePaletteGroups.None, (keys, g) => keys | g.Key)
        };

        /// <param name="type">Typ, der gerade platziert wird; <see cref="GateType.None"/> = keiner.</param>
        internal void SetActiveType(GateType type)
        {
            foreach (var group in Groups)
                group.SetActiveType(type);
        }
    }
}
