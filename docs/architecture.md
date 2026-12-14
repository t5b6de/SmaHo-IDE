# Architecture & Protocol Reference

## 1. `SmaHo-C IDE` Class & File Map

### Entry & Shell
- `MainWindow.xaml` / `MainWindow.xaml.cs`:
  - `Menu` items (`Datei`, `Bearbeiten`, `Werkzeuge`, `Hilfe`) are UI placeholders without click/command bindings.
  - Left `StackPanel` binds `ToggleButton.IsChecked` to `SchematicEditor.CurrentEditMode` via `Helper/EnumToBoolConverter.cs`.
  - `AddGate` button opens a `ContextMenu` with `MenuItem.Tag` = `GateType` (`DIn`, `DOut`, `And`, `Nand`, `Or`, `Nor`, `Xor`, `Not`). Clicking sets `_Editor.AddGateType(gateType)` and `CurrentEditMode = EditMode.AddGate`.
  - `Views/Toolbar/` and `Views/Pages/` exist in `.csproj` as empty folders.

### Application Layer (`Application/`)
- `SchematicEditor.cs` (`INotifyPropertyChanged`):
  - Holds global lists `_LogicGates` (`List<LogicGateBaseModel>`) and `_GateConnections` (`List<GateConnectionModel>`), plus `_Pages` (`List<EditorPage>`).
  - Manages `TabControl`: keeps a trailing `"+"` `TabItem` to spawn new `EditorPage` instances (`1600x1130` `Canvas` inside `ScrollViewer`).
  - Propagates `CurrentEditMode` and `IsActivated` to the active `EditorPage`.
- `EditorPage.cs`:
  - Subscribes to `Canvas` `MouseLeftButtonDown`, `MouseMove`, `MouseLeftButtonUp`.
  - `EditMode.AddGate`: invokes `GateRequested()`, attaches `EditState` and `DeletionRequested`, adds `ViewModel` to `_GateViewModels`, adds control to `_Canvas`, calls `SetPosition(x - w/2, y - h/2)`.
  - `EditMode.Connect`: draws `_TemporaryLine` on drag; on `MouseUp` calls `GetNearestAnchor` (hit radius `8.0`) at start/end and calls `AddConnectionToPage`.
  - Removing a gate removes its `LogicGateBaseViewModel` from `_GateViewModels`; `CollectionChanged` disposes the VM, notifies `SchematicEditor`, and calls `MultiPolylineConnector.RemovePartial`.

### Gates (`Models/`, `ViewModels/`, `Views/Controls/`, `Helper/`)
- **Base chain**: `LogicGateBaseModel (Id, GateType)` -> `LogicGateBaseViewModel (Model, CurrentPosition, Anchors)` -> `LogicGateBaseControl (UserControl, drag & delete)`.
- **Anchor indexing (`LogicGateBaseViewModel`)**:
  - `InitializePoints(inCount, outCount)` allocates `_InputAnchors` and `_OutputAnchors`.
  - `AddAnchorFromLine(Line, index, isInput)` reads `(X1, Y1)` for inputs and `(X2, Y2)` for outputs.
  - `Anchors` returns `_InputAnchors` concatenated with `_OutputAnchors`.
  - `GetSpecificAnchorFromIndex(i)` maps global anchor index back to `(localIndex, isInput)`.
- **Implemented Controls (all `80x103`, body `60x90`, ID label below)**:
  - `DigitalInputGateControl` (`0 in`, `1 out`, label `I{Id}`)
  - `DigitalOutputGateControl` (`1 in`, `0 out`, label `O{Id}`)
  - `LogicAndGateControl` (`4 in`, `1 out`, label `B{Id}`, symbol `&`)
  - `LogicOrGateControl` (`4 in`, `1 out`, label `B{Id}`, symbol `≥1`)
- **ID Pools (`Helper/IdManager.cs`)**:
  - Fixed arrays reflecting MCU constants: `DIn[256]`, `DOut[256]`, `VIn[64]`, `VOut[64]`, `DefaultGateIDs[250]`, `DelayGateIDs[30]`, `MdsGateIds[20]`.
  - Supports reserving next free (`id < 0`) or specific (`id >= 0`, for project loading).
  - **Bug**: `DIn` and `DOut` pools are swapped in both `GetId` and `FreeId`.

---

## 2. `SmaHo-C Debugger` & MCU Wire Protocol

Located in `SmaHo-C Debugger/`. Functional WPF TCP client (default `10.0.10.145:8234`) useful as the reference for future IDE <-> MCU communication.

### Frame Format (`Packet.cs`, `MainWindow.xaml.cs`)
```
[0x5A Sync] [Length = 1 + Payload.Length] [Command (1 byte)] [Payload (N bytes)]
```
- Max frame length checked on receive: `1 <= Length <= 150` (MCU buffer limit).
- **CRC-8** (`crc8()` in `SmaHo-C Debugger/MainWindow.xaml.cs`): Reflected polynomial `0x8C` (LSB-first, init `0x00`). For `WRITE_EE`, `payload[0x82] = crc8(payload, offset: 2, len: 0x80)` (2-byte page/block ID + 128 data bytes + 1 CRC byte).

### Known Commands (`ShcCommand.cs`)
| Hex | Name | Notes |
|---|---|---|
| `0xFF` | `ST` | Status |
| `0xFE` | `INFO` | Info |
| `0x01` | `PING` | Returns `ST+OK` |
| `0x02` / `0xA2` / `0xB2` | `OUT` / `OUT_CHG` / `VOUT_CHG` | `(portnum, state)` |
| `0x03` | `IN_CHG` | Input change |
| `0x04` / `0xA4` / `0xB4` | `STATE_REQ` / `MCP_STATE_RES` / `VIO_STATE_RES` | Port/expander state |
| `0x05` / `0xA5` | `INFO_REQ` / `INFO_RES` | Device info |
| `0x06` / `0xA6` / `0xB6` | `CFG_RNAME` / `CFG_ANAME` / `CFG_WNAME` | I/O pin names `(flag i/o, num, ...)` |
| `0x0D` | `VINP_SET` | Virtual input trigger `(index, state)` |
| `0x0E` | `LED_CTR` | LED control `(index, state)` |
| `0xCC` | `ENTER_CFG` | Enter programming mode (static logic) |
| `0x0A` / `0xAA` / `0xBA` | `READ_EE` / `DATA_EE` / `WRITE_EE` | EEPROM 128-byte page read/write + 2-byte page ID (+ CRC) |
| `0x0F` | `CFG_COMMIT` | Reload config / soft reboot |
