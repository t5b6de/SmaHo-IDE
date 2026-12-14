# AGENTS.md — SmaHo-C IDE

> **Purpose**: Lean entry point for AI coding agents working on **SmaHo-C IDE**.
> Read this first, then load only the relevant file in `docs/` for your task.

## 1. Project Goal
WPF desktop schematic editor (`.NET 8`, `net8.0-windows`) for a custom Smart Home microcontroller programmed with logic gates (similar to Siemens LOGO!).

- **Forward flow (planned)**: Draw logic schematic -> compile/serialize to microcontroller binary (C structs, spec TBD) -> upload via TCP protocol.
- **Reverse flow (planned)**: Read binary program from controller -> reconstruct schematic via auto-layout (no positions stored on MCU; positions live only in IDE project files).
- **Editing UX**: Multi-page canvases (cross-page signals planned via named virtual gates / property dialogs), gate property dialogs (for timers/delays/params), Undo/Redo (`Ctrl+Z` / `Ctrl+Y`, planned via Command pattern). Copy/Paste is intentionally deferred.
- **MCU semantics**: Sequential tick execution; feedback loops don't crash the MCU (e.g. `NOT` feedback oscillates at tick rate) but cause non-deterministic states -> detect & warn in IDE (LOGO!-like).

## 2. Repository Layout
| Path | Role | Status |
|---|---|---|
| `SmaHo-C IDE.sln` | VS solution (.NET 8 WPF, `Nullable=enable`) | Active |
| `SmaHo-C IDE/` | Schematic editor application | Partial WIP (`dev` branch) |
| `SmaHo-C Debugger/` | TCP raw-packet debugger for the MCU | Working baseline |
| `SmaHo-C IDE/Letzter Stand.txt` | Author's last working notes & snippet | Reference (superseded by `docs/`) |
| `docs/` | Focused deep-dive references for agents | See index below |

## 3. Core Architecture (`SmaHo-C IDE`)
Follows a pragmatic MVVM-like split coordinated by `Application/`:

1. `MainWindow.xaml(.cs)` -> hosts top `Menu` (no handlers yet), left `EditMode` toolbar (`EnumToBoolConverter`), and `PagesTabControl`. Instantiates `SchematicEditor` as `DataContext`.
2. `Application/SchematicEditor.cs` -> owns `IdManager`, `GateFactory`, `List<EditorPage>`, `List<LogicGateBaseModel>`, `List<GateConnectionModel>`, `CurrentEditMode`, and tab/page creation (`+` tab).
3. `Application/EditorPage.cs` -> per-tab controller for one `Canvas` (`1600x1130`), `_GateViewModels`, `_GateConnections` (`MultiPolylineConnector`), mouse hit-testing (`cAnchorHitRadius = 8.0`), gate placement, and line dragging.
4. `Helper/GateFactory.cs` & `IdManager.cs` -> allocates MCU-scoped gate IDs per category and creates `(Model, ViewModel, Control)` triples.
5. `Views/Controls/LogicGateBaseControl.cs` -> handles `Select` (drag-move) and `Remove` (fires `DeletionRequested`). Subclasses register line anchors into `LogicGateBaseViewModel`.
6. `Views/Controls/Routing/MultiPolylineConnector.cs` & `ViewModels/Routing/GateConnectionViewModel.cs` -> orthogonal 3-segment `Polyline` connections bound to gate `CurrentPosition`.

## 4. Current Status & Where Work Stopped
- **Working**: Multi-tab canvases, toolbar mode switching, placing/dragging/deleting `DIn`, `DOut`, `And`, `Or` gates, ID reuse on deletion, 2-gate point-to-point wiring with live position tracking, `SmaHo-C Debugger` TCP client + CRC8.
- **Incomplete / Stopped at**: Net & graph wiring (`MultiPolylineConnector` + `EditorPage.GetNearestAnchor`). Branching off existing lines, merging nets, normalizing input->output drag direction, deleting single wires, and cycle/short-circuit checks via graph/adjacency list are unfinished.
- **Unimplemented**: Controls for 16 remaining `GateType`s (`Nand`, `Nor`, `Xor`, `Not` are in the UI menu and throw `NotImplementedException` when placed!), Undo/Redo, Save/Load, MCU upload/download integration, auto-layout.

## 5. Known Bugs in Existing Code (Verify Before Touching)
- `Helper/IdManager.cs` (`GetId` & `FreeId`): `GateType.DIn` indexes `_DOut` and `GateType.DOut` indexes `_DIn` (swapped).
- `Helper/GateFactory.cs`: `GateType.VOut` instantiates `VirtualInputGateViewModel`/`Model` instead of `VirtualOutput...`.
- `ViewModels/LogicGateBaseViewModel.cs` (`GetSpecificAnchorFromIndex`): bounds check `(i - _InputAnchors.Length) > _OutputAnchors.Length` is off by one (should be `>=`).
- `Views/Controls/Routing/MultiPolylineConnector.cs`: `FromViewModel` crashes if `_GateConnections` is empty; `AddConnectionToNet` only validates against its own list instead of page-wide nets, and assumes `fromEp` is always output -> `toEp` input.
- `Application/SchematicEditor.cs`: `_CurrentPage.Title = ti.Name;` assigns empty string (`ti.Header` holds `"Seite N"`).

## 6. Deep-Dive Docs (Load on Demand)
- [docs/architecture.md](docs/architecture.md) — Detailed class map, anchor indexing, WPF bindings, and `SmaHo-C Debugger` MCU TCP/EEPROM protocol.
- [docs/routing-and-nets.md](docs/routing-and-nets.md) — Current routing/net logic, exact failure modes, and target graph/adjacency-list design.
- [docs/roadmap-and-specs.md](docs/roadmap-and-specs.md) — Gate types, MCU resource limits, Undo/Redo plan, project persistence, and binary/auto-layout placeholders.
