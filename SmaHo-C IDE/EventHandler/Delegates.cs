using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.Views.Controls;

namespace SmaHo_C_IDE.EventHandler
{
    /// <summary>
    /// Handler für GateControl-Löschung.
    /// </summary>
    public delegate void GateDeletionRequestedEventHandler(LogicGateBaseControl sender, LogicGateBaseViewModel viewModel);

    /// <summary>
    /// Handler für das Öffnen des Einstellungsdialogs eines Gatters.
    /// </summary>
    public delegate void GateSettingsRequestedEventHandler(LogicGateBaseControl sender, LogicGateBaseViewModel viewModel);

    public delegate void GateViewModelDeletedEventHandler(LogicGateBaseViewModel viewModel, LogicGateBaseModel model);
}
