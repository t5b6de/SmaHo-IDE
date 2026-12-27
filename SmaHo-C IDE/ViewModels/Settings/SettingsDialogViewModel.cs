using SmaHo_C_IDE.Models.Project;
using SmaHo_C_IDE.Services;

namespace SmaHo_C_IDE.ViewModels.Settings
{
    /// <summary>
    /// Inhalt des Einstellungsdialogs: Programm (pro Benutzer) und offenes Projekt. Arbeitet auf einer Kopie,
    /// die der Aufrufer nach OK übernimmt.
    /// </summary>
    public sealed class SettingsDialogViewModel(AppSettings app, ProjectSettings project)
    {
        public AppSettingsViewModel App { get; } = new(app);
        public ProjectSettingsViewModel Project { get; } = new(project);
    }
}
