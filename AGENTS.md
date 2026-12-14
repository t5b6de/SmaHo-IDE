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

1. `MainWindow.xaml(.cs)` -> hosts top `Menu` (no handlers yet), left `EditMode` toolbar with tooltips (`EnumToBoolConverter`), bottom `StatusBar` (`StatusText`, `StatusSeverity`, `PageStatsText`), and `PagesTabControl`. Instantiates `SchematicEditor` as `DataContext`.
2. `Application/SchematicEditor.cs` -> owns `IdManager`, `GateFactory`, `List<EditorPage>`, `List<LogicGateBaseModel>`, aggregated `List<GateConnectionModel>`, `CurrentEditMode` (default `Select`), and tab/page creation (`+` tab).
3. `Application/EditorPage.cs` -> per-tab controller for one `Canvas` (`1600x1130`), `_gateViewModels`, `NetGraphManager`, snap ring & live preview line, junction dragging, and wire/gate hit-testing (`cAnchorHitRadius = 10.0`, `cWireHitRadius = 8.0`).
4. `Application/NetGraphManager.cs` -> page-wide net coordinator: validates/merges/splits `MultiPolylineConnector` nets, manages `_pinOwnership`, derives `LogicalConnections` (`GateConnectionModel`), and detects feedback cycles via BFS (`IsReachable`).
5. `Helper/GateFactory.cs` & `IdManager.cs` -> allocates MCU-scoped gate IDs per category and creates `(Model, ViewModel, Control)` triples.
6. `Views/Controls/LogicGateBaseControl.cs` -> handles `Select` (drag-move) and `Remove` (fires `DeletionRequested`). Subclasses register line anchors into `LogicGateBaseViewModel`.
7. `Views/Controls/Routing/MultiPolylineConnector.cs` & `ViewModels/Routing/NetNode.cs`, `NetSegment.cs` -> graph-backed nets (`PinNetNode` / `JunctionNetNode` + orthogonal `NetSegment` `Polyline`s + junction dots, styled by driven/undriven/feedback state).

## 4. Current Status & Where Work Stopped
- **Working**: Multi-tab canvases, toolbar mode switching + tooltips + `Esc`/right-click cancel, status bar diagnostics, placing/dragging/deleting `DIn`, `DOut`, `And`, `Or` gates, ID reuse on deletion, full page-wide net wiring (pin-to-pin, pin-to-wire branching with solder dots, undriven input-to-input sub-nets, merging sub-nets, splitting/disconnecting single wire segments, BFS feedback cycle warnings), `SmaHo-C Debugger` TCP client + CRC8.
- **Unimplemented**: Controls for 16 remaining `GateType`s (`Nand`, `Nor`, `Xor`, `Not` are disabled in the UI menu as `(geplant)`), gate property dialogs, cross-page virtual signals, Undo/Redo, Save/Load, MCU upload/download integration, auto-layout.

## 5. Known Notes / Caveats
- `GateFactory.CreateView` only implements `DIn`, `DOut`, `And`, `Or`; remaining `GateType` values throw `NotImplementedException` (guarded in `SchematicEditor.GatePlaced`).
- `cMaxOutputUsage = 15` (`MultiPolylineConnector.MaxOutputUsage`) is enforced per net; verify exact MCU fanout limit when C-struct spec arrives.

## 6. Deep-Dive Docs (Load on Demand)
- [docs/architecture.md](docs/architecture.md) — Detailed class map, anchor indexing, WPF bindings, and `SmaHo-C Debugger` MCU TCP/EEPROM protocol.
- [docs/routing-and-nets.md](docs/routing-and-nets.md) — Current routing/net logic, exact failure modes, and target graph/adjacency-list design.
- [docs/roadmap-and-specs.md](docs/roadmap-and-specs.md) — Gate types, MCU resource limits, Undo/Redo plan, project persistence, and binary/auto-layout placeholders.
