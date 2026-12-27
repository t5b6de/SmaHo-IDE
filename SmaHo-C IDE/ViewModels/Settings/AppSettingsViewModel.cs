using SmaHo_C_IDE.Services;

namespace SmaHo_C_IDE.ViewModels.Settings
{
    public sealed record BackupIntervalOption(int Minutes, string Text);

    /// <summary>Bearbeitbare Kopie der Programmeinstellungen.</summary>
    public sealed class AppSettingsViewModel(AppSettings settings) : SettingsViewModelBase
    {
        private bool _isGridVisible = settings.GridDisplay.IsVisible;
        private GridDisplayStyle _gridStyle = settings.GridDisplay.Style;

        private bool _isBackupEnabled = settings.Backup.IsEnabled;
        private int _backupIntervalMinutes = settings.Backup.IntervalMinutes;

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

        public bool IsBackupEnabled
        {
            get => _isBackupEnabled;
            set => SetField(ref _isBackupEnabled, value);
        }

        public int BackupIntervalMinutes
        {
            get => _backupIntervalMinutes;
            set => SetField(ref _backupIntervalMinutes, value);
        }

        /// <summary>Auswahl der Abstände; ein anderer gültiger Wert aus der Einstellungsdatei bleibt wählbar.</summary>
        public IReadOnlyList<BackupIntervalOption> BackupIntervals { get; } = new[] { 1, 2, 5, 10, 15, 30, 60 }
            .Append(settings.Backup.IntervalMinutes)
            .Distinct()
            .Order()
            .Select(minutes => new BackupIntervalOption(minutes, minutes == 1 ? "1 Minute" : $"{minutes} Minuten"))
            .ToList();

        /// <summary>Vorgaben für neue Projekte.</summary>
        public ProjectSettingsViewModel NewProject { get; } = new(settings.NewProject);

        /// <summary>Die bearbeiteten Einstellungen; was der Dialog nicht anbietet (Gatter-Leiste, Druckoptionen), bleibt unverändert.</summary>
        public AppSettings ToSettings() => settings with
        {
            GridDisplay = new GridDisplaySettings { IsVisible = IsGridVisible, Style = GridStyle },
            Backup = new BackupSettings { IsEnabled = IsBackupEnabled, IntervalMinutes = BackupIntervalMinutes },
            NewProject = NewProject.ToSettings()
        };
    }
}
