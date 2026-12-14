# Roadmap & Future Specifications

## 1. Remaining Gate Types (`Models/GateType.cs`)
MCU capacity hints from `Helper/IdManager.cs`:
- `GATE_COUNT_STD = 250` (`And`, `Nand`, `Or`, `Nor`, `Xor`, `Not`, `RSFlipFlop`, `TFlipFlop`)
- `GATE_COUNT_DELAY = 30` (`DelayOn`, `DelayOff`, `DelayOnOff`, `DelayStoreOn`, `DelayPulse`, `DelayTriggerPulse`, `DelayStairLight`)
- `GATE_COUNT_MDS = 20` (`Mds` — multi-function / selector / data switch? Exact parameters TBD)
- `GATE_COUNT_LIST = 30`, `GATE_LIST_ENTRIES = 16` (referenced in `IdManager.cs` comment, not yet modeled)
- I/O: `DIn` (256), `DOut` (256), `VIn` (64), `VOut` (64) — note `IdManager` currently swaps `DIn`/`DOut` arrays, and `GateFactory` maps `VOut` to `VirtualInput...`.

**Currently missing Controls/Views**: Everything except `DIn`, `DOut`, `And`, `Or`.
> Note: `Nand`, `Nor`, `Xor`, `Not` are already listed in `MainWindow.xaml` ContextMenu and will throw `NotImplementedException` in `GateFactory.CreateView`! Also check `Not` pin count (1 input, 1 output vs 4 inputs on standard gates) and parameter UIs for `Delay*` / `Mds`.

## 2. Editing Features & Cross-Page Signals
- **Gate Property Dialogs (Planned)**:
  - Gates will receive property/configuration dialogs (e.g., timing parameters for `Delay*` gates, `Mds` settings, I/O identifiers/names, and cross-page signal selection).
- **Cross-Page Signal Routing (Planned)**:
  - Large schematics are split across multiple `EditorPage` tabs. Instead of drawing wires across tabs, a signal can be assigned to a **named virtual gate / off-page connector** on one page and picked up on other pages via a counterpart gate using a dropdown/property dialog.
  - *Open design detail*: Clarify once the C-struct spec arrives whether cross-page connectors compile away as pure IDE net aliases or map directly to MCU virtual I/Os (`VIn`/`VOut`) / flags.
- **Undo / Redo (`Ctrl+Z` / `Ctrl+Y`)**:
  - Required for all schematic mutations: add/delete gate, move gate (commit on `MouseUp`, not every `MouseMove`), add/delete connection, change gate parameters/IDs, add/remove page.
  - Best implemented via a Command stack (`IUndoableCommand` with `Execute()` / `Undo()`) inside `SchematicEditor` or per `EditorPage`.
- **Copy / Paste**: Intentionally omitted for now (design direction not yet decided).
- **Project File Persistence (Save / Open)**:
  - Must store **editor-only metadata** not present on the MCU: page tabs, gate `(X, Y)` canvas positions, wire routing/intermediate points, comments/labels.

## 3. MCU Binary Compilation & Upload (Placeholder — Spec Pending)
- Target microcontroller runs logic defined by **C structs** packed into **128-byte EEPROM pages** (see `SmaHo-C Debugger`: `ENTER_CFG = 0xCC`, `WRITE_EE = 0xBA` with 2-byte page ID + 128-byte data + CRC-8 `0x8C`, `CFG_COMMIT = 0x0F`).
- **Execution & Feedback Semantics**: The MCU processes the logic sequentially in ticks. Feedback loops do not cause runtime errors on the MCU, but can produce workload-dependent oscillation (e.g. `NOT` self-feedback acting as a tick-rate clock) and non-deterministic states — document/warn accordingly in IDE & controller docs.
- **Pending from user**: Exact C struct definitions, endianness, pin encoding, page layout, and gate parameter binary formats.
- **Compiler pipeline (to build once spec arrives)**:
  1. Validate schematic (no undriven nets, valid IDs, feedback/cycle warnings).
  2. Topological sort / gate indexing (handling feedback edges cleanly).
  3. Serialize gates + connections + parameters into byte pages + CRC-8.
  4. Transmit over TCP using the `0x5A` framing protocol from `SmaHo-C Debugger`.

## 4. Reverse Flow: MCU Download -> Auto-Layout Schematic (Placeholder)
- Read EEPROM pages from controller via `READ_EE` (`0x0A`) / `DATA_EE` (`0xAA`).
- Deserialize C structs back into `LogicGateBaseModel` + `GateConnectionModel` graph.
- **Auto-layout requirement**: Controller binary contains **no `(X, Y)` positions**. IDE must compute clean layered/left-to-right coordinates (e.g., Sugiyama-style topological layering: Inputs on left -> logic layers -> Outputs on right) and route wires cleanly.
- Coordinates are only persisted once the user saves a `.smaho` (project) file.
