using SmaHo_C_IDE.Services;

namespace SmaHo_C_IDE.ViewModels.Settings
{
    public sealed record BackupIntervalOption(int Minutes, string Text);

    public sealed record ThemeOption(AppTheme Theme, string Name);

    public sealed record GateColorOption(GateColor Color, string Name);

    /// <summary>Farbauswahl für eine Gattergruppe.</summary>
    public sealed class GateColorChoice(string group, GateColor color, GateColor standard) : SettingsViewModelBase
    {
        private GateColor _color = color;

        public static IReadOnlyList<GateColorOption> Options { get; } =
        [
            new(GateColor.Yellow, "Gelb"),
            new(GateColor.Orange, "Orange"),
            new(GateColor.Red, "Rot"),
            new(GateColor.Pink, "Rosa"),
            new(GateColor.Purple, "Lila"),
            new(GateColor.Blue, "Blau"),
            new(GateColor.Turquoise, "Türkis"),
            new(GateColor.Green, "Grün"),
            new(GateColor.Gray, "Grau")
        ];

        public string Group => group;

        public GateColor Color
        {
            get => _color;
            set => SetField(ref _color, value);
        }

        public void Reset() => Color = standard;
    }

    /// <summary>Bearbeitbare Kopie der Programmeinstellungen.</summary>
    public sealed class AppSettingsViewModel(AppSettings settings) : SettingsViewModelBase
    {
        private AppTheme _theme = settings.Theme;

        private bool _isGridVisible = settings.GridDisplay.IsVisible;
        private GridDisplayStyle _gridStyle = settings.GridDisplay.Style;

        private bool _isBackupEnabled = settings.Backup.IsEnabled;
        private int _backupIntervalMinutes = settings.Backup.IntervalMinutes;

        private string _controllerAddress = settings.Controller.Address;
        private string _controllerPort = settings.Controller.Port.ToString();

        public static IReadOnlyList<ThemeOption> Themes { get; } =
        [
            new(AppTheme.Light, "Hell"),
            new(AppTheme.Dark, "Dunkel"),
            new(AppTheme.System, "Wie Windows")
        ];

        public AppTheme Theme
        {
            get => _theme;
            set => SetField(ref _theme, value);
        }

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

        public string ControllerAddress
        {
            get => _controllerAddress;
            set
            {
                if (SetField(ref _controllerAddress, value))
                    OnControllerChanged();
            }
        }

        /// <summary>Als Text, damit sich auch eine unfertige Eingabe anzeigen lässt.</summary>
        public string ControllerPort
        {
            get => _controllerPort;
            set
            {
                if (SetField(ref _controllerPort, value))
                    OnControllerChanged();
            }
        }

        /// <summary>Fehler in Adresse oder Port; leer = in Ordnung.</summary>
        public string ControllerErrorText
        {
            get
            {
                if (!ControllerSettings.IsValidAddress(ControllerAddress.Trim()))
                    return "Bitte nur eine IP-Adresse oder einen Namen eintragen, den Port getrennt.";

                return TryGetPort(out _) ? string.Empty : $"Der Port muss eine Zahl von {ControllerSettings.MinPort} bis {ControllerSettings.MaxPort} sein.";
            }
        }

        /// <summary>Lassen sich die Eingaben übernehmen?</summary>
        public bool IsValid => ControllerErrorText.Length == 0;

        private bool TryGetPort(out int port) =>
            int.TryParse(ControllerPort, out port) && port is >= ControllerSettings.MinPort and <= ControllerSettings.MaxPort;

        private void OnControllerChanged()
        {
            OnPropertyChanged(nameof(ControllerErrorText));
            OnPropertyChanged(nameof(IsValid));
        }

        public GateColorChoice StandardGateColor { get; } =
            new("Grundfunktionen, Flipflops, Ein-/Ausgänge", settings.GateColors.Standard, new GateColorSettings().Standard);
        public GateColorChoice DelayGateColor { get; } =
            new("Zeitfunktionen", settings.GateColors.Delay, new GateColorSettings().Delay);
        public GateColorChoice MdsGateColor { get; } =
            new("Modus-Schalter", settings.GateColors.Mds, new GateColorSettings().Mds);
        public GateColorChoice VirtualIoGateColor { get; } =
            new("Virtuelle Ein-/Ausgänge", settings.GateColors.VirtualIo, new GateColorSettings().VirtualIo);

        public IReadOnlyList<GateColorChoice> GateColors => [StandardGateColor, DelayGateColor, MdsGateColor, VirtualIoGateColor];

        public void ResetGateColors()
        {
            foreach (var choice in GateColors)
                choice.Reset();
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
            Theme = Theme,
            GridDisplay = new GridDisplaySettings { IsVisible = IsGridVisible, Style = GridStyle },
            GateColors = new GateColorSettings
            {
                Standard = StandardGateColor.Color,
                Delay = DelayGateColor.Color,
                Mds = MdsGateColor.Color,
                VirtualIo = VirtualIoGateColor.Color
            },
            Backup = new BackupSettings { IsEnabled = IsBackupEnabled, IntervalMinutes = BackupIntervalMinutes },
            Controller = IsValid && TryGetPort(out int port)
                ? new ControllerSettings { Address = ControllerAddress.Trim(), Port = port }
                : settings.Controller,
            NewProject = NewProject.ToSettings()
        };
    }
}
