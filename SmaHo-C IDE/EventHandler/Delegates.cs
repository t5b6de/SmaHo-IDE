using SmaHo_C_IDE.Models;
using SmaHo_C_IDE.ViewModels;
using SmaHo_C_IDE.Views.Controls;

namespace SmaHo_C_IDE.EventHandler
{
    /// <summary>
    /// Handler für GateControl-Löschung.
    /// </summary>
    public delegate void GateDeletionRequestedEventHandler(LogicGateBaseControl sender, LogicGateBaseViewModel viewModel);

    public delegate void GateViewModelDeletedEventHandler(LogicGateBaseViewModel viewModel, LogicGateBaseModel model);
}
