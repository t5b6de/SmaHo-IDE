using SmaHo_C_IDE.Services;

namespace SmaHo_C_IDE.ViewModels.Settings
{
    /// <summary>Bearbeitbare Kopie der Programmeinstellungen.</summary>
    public sealed class AppSettingsViewModel(AppSettings settings) : SettingsViewModelBase
    {
        private bool _isGridVisible = settings.GridDisplay.IsVisible;
        private GridDisplayStyle _gridStyle = settings.GridDisplay.Style;

        public bool IsGridVisible
        {
            get => _isGridVisible;
            set => SetField(ref _isGridVisible, value);
        }

        public GridDisplayStyle GridStyle
        {
            get => _gridStyle;
            set => SetField(ref _gridStyle, value);
        }

        /// <summary>Vorgaben für neue Projekte.</summary>
        public ProjectSettingsViewModel NewProject { get; } = new(settings.NewProject);

        /// <summary>Die bearbeiteten Einstellungen; was der Dialog nicht anbietet (Gatter-Leiste, Druckoptionen), bleibt unverändert.</summary>
        public AppSettings ToSettings() => settings with
        {
            GridDisplay = new GridDisplaySettings { IsVisible = IsGridVisible, Style = GridStyle },
            NewProject = NewProject.ToSettings()
        };
    }
}
