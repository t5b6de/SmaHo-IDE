# Gates: Controls, Symbols, Settings, Signals, I/O Ports

Paths are relative to `SmaHo-C IDE/`, except `Models/` and `Compiler/`, which lie in the WPF-free library `SmaHo-C.Core/`.

## Gates (`Models/`, `ViewModels/`, `Views/Controls/`, `Helper/`)
- **Base chain**: `LogicGateBaseModel (Id, GateType)` -> `LogicGateBaseViewModel (Model, CurrentPosition, Anchors)` -> `LogicGateBaseControl (UserControl, drag, delete & settings request)`.
- **Anchor indexing (`LogicGateBaseViewModel`)**:
  - `InitializePoints(inCount, outCount)` allocates `_InputAnchors` and `_OutputAnchors`.
  - `AddAnchorFromLine(Line, index, isInput)` reads `(X1, Y1)` for inputs and `(X2, Y2)` for outputs.
  - `Anchors` returns `_InputAnchors` concatenated with `_OutputAnchors`.
  - `GetSpecificAnchorFromIndex(i)` maps global anchor index back to `(localIndex, isInput)`.
- **Controls (all `80x103`, body `60x90`, ID label below)** — `Views/Controls/`:

  | Control | In / Out | ID label | Body content |
  |---|---|---|---|
  | `DigitalInputGateControl` / `DigitalOutputGateControl` | 0/1, 1/0 | `I{Id}` / `Q{Id}` | symbol `IN` / `OUT`, name |
  | `VirtualInputGateControl` / `VirtualOutputGateControl` | 0/1, 1/0 | `VI{Id}` / `VQ{Id}` | symbol `VIN` / `VOUT`, name |
  | `LedGateControl` | 2/0 | `P{Id}` | LED symbol, blink signal, board and marking (`Slave 1` / `USR2`) |
  | `LogicAndGateControl` / `LogicOrGateControl` (file `LogicOrGate.xaml`) | 4/1 | `B{Id}` | symbol `&` / `≥1` |
  | `LogicNandGateControl` / `LogicNorGateControl` | 4/1 | `B{Id}` | `&` / `≥1` + negation circle |
  | `LogicXorGateControl` / `LogicNotGateControl` | 2/1, 1/1 | `B{Id}` | `=1` / `1` + negation circle |
  | `RsFlipFlopGateControl` / `TFlipFlopGateControl` | 2/1, 1/1 | `B{Id}` | signal curves next to their pins |
  | `DelayGateControl` (all 7 `Delay*` types) | 1 or 2 (`HasResetInput`) / 1 | `D{Id}` | timing diagram + `TimeText` |
  | `MdsGateControl` | 3/3 | `M{Id}` | changeover switch |
  | `SignalFlagControl` (both flag types, `100x54`) | 1/0, 0/1 | page(s) of the counterpart | signal name |
- **Gate Symbols (`Views/Symbols/`)**: `GateSymbols.xaml` holds one `Drawing` per `GateType` (key = enum value), loaded once per pair of line and fill color, frozen and shared by all gates (cached by color value, because every print has its own dictionary); the element `GateSymbol` (`Type`) draws it. Signal flags have no entry, their outline is the symbol.
  - Coordinates are those of the gate control. **Never scale a symbol on the drawing area** (only `GateTypeIcon` shrinks them for the palette), change its coordinates instead: all symbols use only `LinePen` / `DashedPen`, whose thickness is defined once as `LineThickness`. Checked by `GateSymbolTests`.
  - The LED symbol (DIN EN 60617) must stay the first child of its group: lists show only this part, with the blink signal it would be too small (`GateTypeIcon.GetDrawing`).
  - Delays: trigger on top, output below, dashed = start of the time. The MDS symbol shows the behaviour of firmware 2.2 (`Out` = 1 in ON, 0 in OFF).
- **I/O names on the gate (`Views/Symbols/IoNameLabel.cs`)**: wraps only between words; if the longest word is too wide, the font shrinks from 10 to 8, then the word ends with "…". The side margin is given up only if that saves a word from being cut (`Drainagepumpe`: 71 units at size 10, 57 at size 8, label width 57).
- **Models**: `StandardGateModel` (8 types) and `DelayGateModel` (7 types) carry `FirmwareTypeCode`; `DelayGateModel.HasResetInput` / `UsesTime2` describe the reset pin and the second time. `LogicGateBaseModel.IsSequential` marks gates that break feedback cycles; the rule itself is only in the static `IsSequentialType(type)`, which the compiler uses too.
- **Pin Table (`Models/GatePinLayout.cs`)**: `GatePinLayout.Get(type)` returns the names and number of inputs and outputs of every gate type, in firmware pin order (index of an input = pin number in the EEPROM). WPF-free, meant for the compiler. The controls still declare their anchors themselves; `GatePinLayoutTests` in `SmaHo-C IDE.Tests` compares count, order and pin labels with the table. A new gate type needs an entry there.
- **Creation (`Helper/GateFactory.cs`)**: `CreateGate(GateType)` reserves an ID and returns `(Model, Control)`; an exhausted pool throws `InvalidOperationException`, shown as an error in the status bar by `SchematicEditor`. `FreeId` releases the ID on deletion. `CreatePreview(GateType)` returns a control with `LogicGateBaseModel.PlaceholderId` and reserves nothing.
- **Tooltip**: bound once in `LogicGateBaseControl` to `LogicGateBaseViewModel.ToolTipText` (label and function, e.g. "Gatter B28" / "T-Flipflop"). View models with more to say override it; never set `ToolTip` in the XAML of a gate.
- **Helpers**: `GateTypeInfo.GetDisplayName` / `GetToolTip` (German display names and explanations), `TimeFormat` (100-ms units <-> text, accepts comma or dot).
- **ID Pools (`Helper/IdManager.cs`)**:
  - One array of used IDs per `Models/GatePool.cs`, which defines the pools and their sizes (inputs/outputs 256, virtual 128, LEDs 16, standard gates 1000, delays 45, MDS 30).
  - Supports reserving next free (`id < 0`) or specific (`id >= 0`, for project loading).

## Gate Settings Dialogs (`ViewModels/Settings/`, `Views/Dialogs/`)
1. Double-click in every mode except `Remove` -> `LogicGateBaseControl.SettingsRequested` (only if `ViewModel.HasSettings`).
2. `EditorPage.GateSettingsHandler` creates the settings VM and calls `GateSettingsDialog.ShowFor(settings, owner)`.
3. `CreateSettingsViewModel()` returns a `GateSettingsViewModelBase` holding an editable copy of the model values; a `DataTemplate` in `GateSettingsDialog.xaml` selects the view.
4. OK runs `Validate()`; an error text keeps the dialog open. When valid, `EditorPage.ApplyGateSettings` calls `Apply()` (writes to the model) and then `NotifySettingsApplied()` (refreshes the gate's display). Cancel discards the copy.

Gates with settings: `DelayGateViewModel` (`DelayGateSettingsViewModel` + `DelayGateSettingsView`: Time 1 / Time 2 in seconds, 0–5400 s, 0.1 s resolution) and `SignalFlagViewModel` (`SignalSource…` / `SignalTargetSettingsViewModel` + views) and all `IoGateViewModel`s (`IoGateSettingsViewModel` + `IoGateSettingsView`, for LEDs `LedGateSettingsViewModel` + `LedGateSettingsView`; choosing and swapping ports is shared in `PortSettingsViewModelBase`). Texts and frames use the same dialog, but open it through `AnnotationControl.CreateSettingsViewModel` and `EditorPage.ApplyAnnotationSettings`.

## Cross-Page Signals (`SignalFlagModel`, `SignalFlagViewModel`, `SignalDirectory`, `SignalFlagControl`)
- `GateType.SignalSource` ("Signal-Ausgang", one input pin) takes a signal, any number of `SignalTarget` ("Signal-Eingang", one output pin) on any page return it. They are linked **only by the signal name** (trimmed, case-insensitive); one source per name, enforced by the dialog and on load. Page titles are display only; at runtime a page is referenced by `EditorPage.Id`.
- Flags exist only in the IDE: `HasControllerId = false`, no ID pool, no `id` in the project file.
- `SignalDirectory` is a snapshot of all flags, rebuilt in `SchematicEditor.RefreshStatsAndConnections` (after every change, undo, load, page switch and page rename). `SignalFlagViewModel.Update` takes the counterparts from it. Never keep a directory or `SignalLocation` longer than that.
- **Dialog**: source = enter the name, target = choose from the named sources. Renaming a source also renames its targets on all pages (`SignalSourceSettingsViewModel.Apply`), as one undo step.
- **Warnings** (orange flag): target without source, flag without name. The status bar counts targets without source in the whole project ("Offene Signale"); deleting a source names the affected pages. Targets keep their name, so a new source with that name connects them again.
- **Jump**: the text below the flag shows the page(s) of the counterpart; clicking it in `EditMode.Select` selects the page, centers the flag (`SchematicViewport.CenterOnWhenShown`) and lets it blink. A source with several targets opens a menu.

## I/O Ports and Names (`IoPort`, `IoNameTable`, `IoGateModel`, `IoGateViewModel`, `IoPortDirectory`)
- A port = category (`DIn`, `DOut`, `VIn`, `VOut`) + ID. The port number in the UI is the controller ID, counted from 0 as on the gate (`I0`, `Q0`, `VI0`, `VQ0`, following Siemens LOGO!). `Models/IoPort.cs` holds counts, label prefixes and the name rules.
- **Names belong to the port, not to the gate**: `SchematicEditor` owns one `IoNameTable` for the project, stored as `ProjectDocument.IoNames` (category + ID + name). Unplaced ports can have names, and a name survives deleting the gate or its page. Names need not be unique.
- **Limit**: 32 **bytes** in UTF-8 after trimming, no control characters (`IoPort.ValidateName`); same for virtual I/Os.
- `IoPortDirectory` is a snapshot of all placed I/O gates, rebuilt in `SchematicEditor.RefreshStatsAndConnections` like `SignalDirectory`; `IoGateViewModel` reads its name through it.
- **Dialog** (`IoGateSettingsViewModel`): the name field always shows the name of the entered port; only the name visible on OK is stored. An occupied port shows its page and needs the check box for swapping.
- **Swap / change port** (`IoPortDirectory.AssignPort`): only the IDs of the gates change, so names stay with the ports, wires and positions with the gates. A free port goes through `GateFactory.MoveToFreePort`, which updates the ID pool.
- **Overview table** (menu `Bearbeiten > Namen der Ein-/Ausgänge...`, `ViewModels/IoOverviewViewModel.cs`, `Views/Dialogs/IoOverviewDialog`): all 768 ports in four groups with name, bytes and page; edits names only, port numbers are read-only.
  - Works on a copy: `SchematicEditor.CreateIoOverview()` builds it, `ApplyIoOverview()` writes all changed names (also of rows hidden by the filter) as one undo step without touching any page snapshot. Cancel simply drops the copy.
  - OK is disabled while any name is invalid; the first error is named below the table because its row may be filtered out.
  - The filter ("only used or named", search by name part, port number or start of the port label) runs only when search or filter change, so a row never disappears while its name is typed.
  - Groups can be collapsed by their header; `IoOverviewGroup.IsExpanded` keeps the state while filtering. A search expands all groups so no hit stays hidden; Enter/arrow keys skip collapsed groups. The group template must contain an `Expander`, which `GroupItem` needs for virtualization.
  - Rows are virtualized within the groups (`VirtualizationMode=Standard`, because recycled text boxes would carry their undo stack to another port). Enter/Down and Shift+Enter/Up move between ports, Esc first reverts the current row.
- **On the gate**: the name wraps between words to at most three lines inside the body; words wider than the body and surplus lines are cut with "…", never broken inside a word. The tooltip shows it in full.

## User LEDs (`LedGateModel`, `LedGateViewModel`, `LedGateControl`)
- One fixed gate of the controller per user LED, 16 in total: ID = board * 4 + (USR number − 1), master first, then slaves 1–3. Pin 0 = Enable, pin 1 = mode (0 or open = steady, 1 = fast blinking). No output and nothing in the EEPROM except the target ID.
- **Two ways of counting**: the gate number `P0`–`P15` starts at 0 like all ports, the marking on the boards at `USR1`. `LedGateModel` is the only place that converts; the gate, its tooltip and the dialog always show board and marking.
- An LED is a port like an output (`IoPort.IsIoType`: own pool, keeps its number when pasted, swapping across pages), but **has no name**: the EEPROM has no space for one, so `IoPort.HasNames` is false and it is missing in the overview table. A name kept only in the project was rejected, it would be lost when reading the controller.
- **Firmware**: needs the latest state of 2.3. Older firmware ignores the IDs and the LED stays dark. Early states of 2.3 report the same number, so the IDE cannot check this and only mentions it (help, tooltip, dialog); `EepromLayout.MinFirmwareVersion` stays 2.2.
