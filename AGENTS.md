# AGENTS.md — SmaHo-C IDE

> **Purpose**: Lean entry point for AI coding agents working on **SmaHo-C IDE**.
> Read this first, then load only the relevant file in `docs/` for your task.

## 1. Project Goal
WPF desktop schematic editor (`.NET 8`, `net8.0-windows`) for a custom Smart Home microcontroller programmed with logic gates (similar to Siemens LOGO!).

- **Forward flow (planned)**: Draw logic schematic -> compile to the controller's EEPROM image (format specified in the firmware repo, see §5) -> upload via the `0x5A` packet protocol (TCP).
- **Reverse flow (planned)**: Read binary program from controller -> reconstruct schematic via auto-layout (no positions stored on MCU; positions live only in IDE project files).
- **Editing UX**: Multi-page canvases (cross-page signals via named signal flags), gate property dialogs (for timers/delays/params), Undo/Redo (`Ctrl+Z` / `Ctrl+Y`, project snapshots). Multi-selection and Copy/Paste are planned (roadmap §2).
- **MCU semantics**: Event-driven, not cyclic: only signal *changes* travel from gate to gate through a 32-entry queue. Feedback through flip-flops, delays or MDS is fine. A purely combinational loop that keeps toggling (e.g. `NOT` onto itself) produces endless events and **blocks the logic permanently**. The editor only warns about such loops; the compiler (`NetlistCompiler`) rejects them.

## 2. Repository Layout
| Path | Role | Status |
|---|---|---|
| `SmaHo-C IDE.sln` | VS solution (.NET 8 WPF, `Nullable=enable`) | Active |
| `SmaHo-C IDE/` | Schematic editor application | Partial WIP (`dev` branch) |
| `SmaHo-C.Core/` | WPF-free library (`net8.0`): `Models/` incl. project file and pin table, `Compiler/` = netlist, validation and EEPROM image | Active |
| `SmaHo-C.Core.Tests/` | MSTest project without WPF for everything that needs only `Core`, run with `dotnet test SmaHo-C.Core.Tests` | Project file reading, pin table, netlist and validation, EEPROM image |
| `SmaHo-C IDE.Tests/` | MSTest project, run with `dotnet test "SmaHo-C IDE.Tests"` (STA, no window needed) | Project file, Undo/Redo, page rename and deletion, cross-page signal, I/O name and port, I/O overview table, gate placing, main window and viewport tests, gate controls compared with the pin table |
| `SmaHo-C Debugger/` | TCP raw-packet debugger for the MCU | Working baseline |
| `docs/` | Focused deep-dive references for agents | See index below |
| `../SmahoC-Firmware/` | Sibling repo with the controller firmware and its `docs/` (separate checkout, may be missing) | Source of truth for the MCU |

## 3. Core Architecture (`SmaHo-C IDE`)
Follows a pragmatic MVVM-like split coordinated by `Application/`. All `Models/` paths below lie in `SmaHo-C.Core/` (namespaces unchanged: `SmaHo_C_IDE.Models...`); `Core` must stay free of WPF and of references to the IDE:

1. `MainWindow.xaml(.cs)` -> hosts top `Menu` (only `Datei` without print/export, Undo/Redo and the I/O name table in `Bearbeiten`, and `Ansicht` have handlers), left `EditMode` toolbar with tooltips (`EnumToBoolConverter`), bottom `StatusBar` (`StatusText`, `StatusSeverity`, `PageStatsText`, `ZoomText`), and `PagesTabControl`. Instantiates `SchematicEditor` as `DataContext`.
2. `Application/SchematicEditor.cs` -> owns `IdManager`, `GateFactory`, `List<EditorPage>`, `List<LogicGateBaseModel>`, aggregated `List<GateConnectionModel>`, `CurrentEditMode` (default `Select`), tab/page creation (`+` tab), and the project state: `ExportProject()` / `LoadProject()` convert the whole schematic to and from the WPF-free `Models/Project/ProjectDocument` (see docs/architecture.md, "Project Model"). Undo/Redo restores page snapshots from `Application/UndoHistory.cs` (see docs/architecture.md, "Undo / Redo").
3. `Application/EditorPage.cs` -> per-tab controller for one `Views/Controls/SchematicViewport` (zoom/scroll over a practically unbounded `Canvas`, negative coordinates allowed; see docs/architecture.md), `_gateViewModels`, `NetGraphManager`, snap ring & live preview line, wiring by drag or by click drawing, junction/wire dragging, and wire/gate hit-testing (`cAnchorHitRadius = 10.0`, `cWireHitRadius = 8.0`, in screen units, scaled by zoom).
4. `Application/NetGraphManager.cs` -> page-wide net coordinator: validates/merges/splits `MultiPolylineConnector` nets, manages `_pinOwnership`, derives `LogicalConnections` (`GateConnectionModel`), and flags nets in feedback cycles using the project-wide `Application/GateGraph.cs` (BFS). Gates with `Model.IsSequential` (RS-/T-FF, delays, MDS) break cycles, as in the firmware. New wires are routed by `ViewModels/Routing/OrthogonalRouter.cs`; dragging wire legs runs through `Application/SegmentDragSession.cs`.
5. `Helper/GateFactory.cs` & `IdManager.cs` -> allocates MCU-scoped gate IDs per category and creates `(Model, ViewModel, Control)` triples. Throws `InvalidOperationException` when a pool is exhausted. `Helper/GateTypeInfo.cs` = display names, `Helper/TimeFormat.cs` = 100-ms tick <-> text, `Helper/DrawingGrid.cs` = project-wide drawing grid (see docs/architecture.md).
6. `Views/Controls/LogicGateBaseControl.cs` -> handles `Select` (drag-move, double-click fires `SettingsRequested` if `ViewModel.HasSettings`), `AddGate` (same double-click, a click never places a gate on top) and `Remove` (fires `DeletionRequested`). Subclasses register line anchors into `LogicGateBaseViewModel`; anchor order = firmware pin order (inputs, then outputs), as listed in `Models/GatePinLayout.cs` (checked by a test).
7. `Views/Controls/Routing/MultiPolylineConnector.cs` & `ViewModels/Routing/NetNode.cs`, `NetSegment.cs` -> graph-backed nets (`PinNetNode` / `JunctionNetNode` + orthogonal `NetSegment` `Polyline`s + junction dots, styled by driven/undriven/feedback state).
8. **Gate settings dialogs**: `LogicGateBaseViewModel.HasSettings` / `CreateSettingsViewModel()` return a `ViewModels/Settings/GateSettingsViewModelBase` (editable copy; `Validate()` + `Apply()`). `EditorPage.GateSettingsHandler` opens `Views/Dialogs/GateSettingsDialog` (shared OK/Cancel frame), which picks the content view via a `DataTemplate` per settings-VM type. To add settings for a gate: settings VM + view + `DataTemplate` entry + override the two members. Currently `DelayGateViewModel` (Time1/Time2), `SignalFlagViewModel` (signal name) and `IoGateViewModel` (port number and name).
9. **Cross-page signals**: `SignalSource` / `SignalTarget` flags linked only by signal name via `ViewModels/SignalDirectory.cs` (rebuilt on every change); IDE only, no controller ID (see docs/architecture.md, "Cross-Page Signals").
10. **I/O ports and names**: names belong to the port (category + ID), not to the gate, and live project-wide in `Models/IoNameTable.cs`, owned by `SchematicEditor`; `ViewModels/IoPortDirectory.cs` finds placed ports and swaps them; `ViewModels/IoOverviewViewModel.cs` + `Views/Dialogs/IoOverviewDialog` edit the names of all ports in one table (see docs/architecture.md, "I/O Ports and Names").

## 4. Current Status & Where Work Stopped
- **Working**: Multi-tab canvases, zoom/scroll/pan on an unbounded drawing area, toolbar mode switching + tooltips + `Esc`/right-click cancel, status bar diagnostics, configurable snap grid (`Ansicht > Raster`, default 2.5 mm; not drawn yet), gate preview under the cursor while placing, placing/dragging/deleting all gate types from the firmware (`DIn`, `DOut`, `VIn`, `VOut`, `And`, `Or`, `Nand`, `Nor`, `Xor`, `Not`, `RSFlipFlop`, `TFlipFlop`, 7 `Delay*` via one `DelayGateControl`, `Mds` with 3 outputs), delay time settings dialog (double-click in every mode except `Remove`), ID reuse on deletion, full page-wide net wiring (pin-to-pin, pin-to-wire branching with solder dots, undriven input-to-input sub-nets, merging sub-nets, splitting/disconnecting single wire segments, BFS feedback cycle warnings), overlap-avoiding orthogonal auto-routing, click drawing of wires (KiCad/Eagle style), dragging wire legs with sliding junctions, `SmaHo-C Debugger` TCP client + CRC8.
- **Project files**: new/open/save/save as (`.smaho`, JSON), prompt for unsaved changes, automated round-trip tests.
- **Cross-page signals**: signal flags with dialog, multi-page rename, jump to the counterpart, warnings for targets without source, feedback detection across pages.
- **Pages**: renamed by double-clicking the tab (see docs/architecture.md, "Page Names"); names are not unique and never an identifier. Deleted via the context menu of the tab, unless signals connect them with other pages (see "Deleting Pages" there).
- **I/O names**: port number and name (max. 32 bytes UTF-8) of all physical and virtual I/Os via dialog, swapping occupied ports across pages, overview table of all ports (`Bearbeiten > Namen der Ein-/Ausgänge...`), port labels `I`/`Q`/`VI`/`VQ` as in LOGO!, shortened name on the gate, full name in the tooltip.
- **Undo/Redo**: all schematic changes including page creation, renaming and deletion, up to 100 steps, in memory only; `Esc` during a drag restores the state before it.
- **Where work stopped**: project model, persistence and Undo/Redo are in place, the models are split off into `SmaHo-C.Core` (compiler step A), and `NetlistCompiler` checks a `ProjectDocument` and turns it into a netlist (step B, see docs/architecture.md, "Netlist and Validation"). `EepromCompiler` builds the complete EEPROM image from it (step C, see "EEPROM Image" there). The IDE calls neither yet. Next: step D, IDE integration (roadmap §3).
- **Rule**: everything that belongs to a schematic must be part of `ProjectDocument`. When adding a property, extend export, import and the tests, and raise `CurrentFormatVersion`. Every finished user change must raise `EditorPage.ChangeCompleted`, otherwise it has no undo step. Changes that reach other pages must be covered by `SchematicEditor.RecordPageChange` (so far: pages with signal flags or I/O gates); project-wide data belongs into `ProjectSnapshot` (so far: I/O names).
- **Unimplemented**: menu actions (except `Ansicht`, Undo/Redo, I/O name table, project files and `Beenden`), application settings dialog and visible background grid (see roadmap §2), graphical gate symbols instead of text labels (LOGO!Soft-like, see roadmap §2), menu entry and message list for the compiler, MCU upload/download integration, auto-layout, wire crossing markers.

## 5. Known Notes / Caveats
- Gate semantics, pin layout, EEPROM structs and the packet protocol are specified in the sibling firmware repo: `../SmahoC-Firmware/docs/logikprozessor.md`, `eeprom-speicherlayout.md` and `uart-protokoll.md`. Only firmware >= 2.1 has the correct EEPROM layout. `StandardGateModel.FirmwareTypeCode` / `DelayGateModel.FirmwareTypeCode` hold the EEPROM type codes; delay times are in 100 ms, max `DelayGateModel.MaxTime` = 54000.
- List gates (fan-out, `GATE_COUNT_LIST = 30`) are not user-visible; `EepromCompiler` creates them from sources with > 1 sink.
- `MultiPolylineConnector.MaxOutputUsage = 15` inputs per net is an IDE limit, not a firmware one: a list holds 16 targets and lists can be chained.
- `GateConnectionModel` is not suitable for the compiler, which uses `Compiler/Netlist.cs` instead: `FromGateId`/`ToGateId` are only unique within one ID pool (`I0`, `B0`, `D0` all have ID 0) and it carries no `GateType`; `FromIndex`/`ToIndex` are global anchor indices, so an output index is offset by the gate's input count. Signal flags appear in it with ID -1.

## 6. Deep-Dive Docs (Load on Demand)
- [docs/architecture.md](docs/architecture.md) — Detailed class map, anchor indexing, WPF bindings, and `SmaHo-C Debugger` MCU TCP/EEPROM protocol.
- [docs/routing-and-nets.md](docs/routing-and-nets.md) — Net graph, router, wiring interaction, wire dragging, feedback detection, and open routing extensions.
- [docs/roadmap-and-specs.md](docs/roadmap-and-specs.md) — Gate types, MCU resource limits, project persistence, EEPROM compiler/upload plan, and auto-layout.
