using SmaHo_C_IDE.Helper;
using SmaHo_C_IDE.Models.Project;

namespace SmaHo_C_IDE.ViewModels.Settings
{
    public sealed record GridStepOption(double Millimeters, string Text);

    /// <summary>
    /// Bearbeitbare Kopie von <see cref="ProjectSettings"/>, sowohl für das offene Projekt als auch für die
    /// Vorgaben neuer Projekte.
    /// </summary>
    public sealed class ProjectSettingsViewModel : SettingsViewModelBase
    {
        private double _gridStepMillimeters;

        public ProjectSettingsViewModel(ProjectSettings settings)
        {
            _gridStepMillimeters = settings.GridStepMillimeters;

            // Eine Datei kann auch ein gültiges Raster enthalten, das nicht zur Auswahl steht
            GridSteps = DrawingGrid.AvailableStepsMillimeters
                .Append(_gridStepMillimeters)
                .Distinct()
                .Order()
                .Select(step => new GridStepOption(step, DrawingGrid.GetStepText(step)))
                .ToList();
        }

        public IReadOnlyList<GridStepOption> GridSteps { get; }

        public double GridStepMillimeters
        {
            get => _gridStepMillimeters;
            set => SetField(ref _gridStepMillimeters, value);
        }

        public ProjectSettings ToSettings() => new() { GridStepMillimeters = GridStepMillimeters };
    }
}
