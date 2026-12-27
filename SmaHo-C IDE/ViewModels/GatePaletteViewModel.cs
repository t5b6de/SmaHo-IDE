using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.Services;
using System.ComponentModel;

namespace SmaHo_C_IDE.ViewModels
{
    /// <summary>Gattertyp oder Beschriftung in der Gatter-Leiste.</summary>
    public sealed class GatePaletteEntryViewModel : INotifyPropertyChanged
    {
        private bool _isActive;

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary><see cref="GateType.None"/> bei Beschriftungen.</summary>
        public GateType Type { get; }

        /// <summary>Null bei Gattern.</summary>
        public AnnotationType? Annotation { get; }

        public string Name { get; }
        public string ToolTip { get; }

        public GatePaletteEntryViewModel(GateType type)
        {
            Type = type;
            Name = GateTypeInfo.GetDisplayName(type);
            ToolTip = GateTypeInfo.GetToolTip(type);
        }

        public GatePaletteEntryViewModel(AnnotationType annotation)
        {
            Annotation = annotation;
            Name = AnnotationTypeInfo.GetDisplayName(annotation);
            ToolTip = AnnotationTypeInfo.GetToolTip(annotation);
        }

        /// <summary>Dieser Eintrag wird gerade platziert.</summary>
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
            Entries = group.Types.Select(t => new GatePaletteEntryViewModel(t))
                .Concat(group.Annotations.Select(a => new GatePaletteEntryViewModel(a)))
                .ToList();
            _isExpanded = isExpanded;
        }

        internal void SetActive(GateType type, AnnotationType? annotation)
        {
            foreach (var entry in Entries)
                entry.IsActive = entry.Annotation != null ? entry.Annotation == annotation : entry.Type == type;

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasActiveEntry)));
        }
    }

    /// <summary>
    /// Gatter-Leiste mit allen Gattertypen und Beschriftungen in Gruppen (<see cref="GatePalette"/>). Was platziert wird,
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

        /// <param name="type">Gattertyp, der gerade platziert wird; <see cref="GateType.None"/> = keiner.</param>
        /// <param name="annotation">Beschriftung, die gerade platziert wird; null = keine.</param>
        internal void SetActive(GateType type, AnnotationType? annotation)
        {
            foreach (var group in Groups)
                group.SetActive(type, annotation);
        }
    }
}
