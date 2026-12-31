# AGENTS.md — SmaHo-C IDE

> Entry point for AI coding agents. Find your task in §3, then read **only** the named section (`grep -n "^## " docs/<file>`), not whole files.

## 1. Project Goal
WPF desktop schematic editor (`.NET 10`, `net10.0-windows`) for a custom Smart Home microcontroller programmed with logic gates (similar to Siemens LOGO!).

- **Forward flow**: draw schematic -> compile to the controller's EEPROM image (done, checked with `F7`) -> upload over TCP (on hold until there is a test controller, roadmap §3).
- **Reverse flow** (done for image files, from the controller on hold, roadmap §4): read the EEPROM -> reconstruct the schematic with auto-layout. Positions live only in project files.
- **MCU semantics**: event-driven, not cyclic: only signal *changes* travel from gate to gate through a queue (127 usable entries). Feedback through flip-flops, delays or MDS is fine. A purely combinational loop that keeps toggling (e.g. `NOT` onto itself) **blocks the logic permanently**. The editor only warns; the compiler rejects such loops.
- What users can do: `README.md` (German). What is open: [docs/roadmap-and-specs.md](docs/roadmap-and-specs.md) §2 and §5.

## 2. Repository Layout
| Path | Role |
|---|---|
| `SmaHo-C.Core/` | Library without WPF (`net10.0`): `Models/` incl. project file and pin table, `Compiler/`, `Layout/`. Must never reference WPF or the IDE |
| `SmaHo-C IDE/` | Editor (WPF): `Application/` (logic of editor and pages), `ViewModels/`, `Views/`, `Services/`, `Helper/`, `Printing/` |
| `SmaHo-C.Core.Tests/`, `SmaHo-C IDE.Tests/` | MSTest; tests that need only `Core` belong into the first |
| `SmaHo-C Debugger/` | TCP raw-packet debugger, reference for the future upload |
| `../SmahoC-Firmware/docs/` | Sibling repo (may be missing), **source of truth** for gate behaviour (`logikprozessor.md`), EEPROM (`eeprom-speicherlayout.md`) and packets (`uart-protokoll.md`). Target: firmware >= 2.2 |

## 3. Where to Find What
Code paths are relative to `SmaHo-C IDE/`; `Models/`, `Compiler/` and `Layout/` lie in `SmaHo-C.Core/`. Test classes are in `SmaHo-C IDE.Tests/`, those marked (C) in `SmaHo-C.Core.Tests/`.

| Task | Start in | Read | Tests |
|---|---|---|---|
| Menu, shortcuts, status bar, prompts, help | `MainWindow.xaml(.cs)`, `Views/Dialogs/HelpWindow.xaml` | editor.md, "Entry & Shell" | `MainWindowTests`, `MenuTests` |
| Project-wide coordination, pages, modes | `Application/SchematicEditor.cs` | editor.md, "Application Layer" | by topic |
| Mouse behaviour on the drawing area, tools | `Application/EditorPage.cs` | editor.md, "Application Layer" | `PlaceGateTests`, `WireDrawingTests` |
| Page tabs: name, delete, order | `Views/Controls/PageTabHeader`, `PageTabDrag.cs` | editor.md, "Page Names" ff. | `PageRenameTests`, `PageDeleteTests`, `PageMoveTests` |
| Zoom, scrolling | `Views/Controls/SchematicViewport.cs` | editor.md, "Viewport" | `ViewportTests` |
| Snapping / visible grid | `Helper/DrawingGrid.cs` / `Views/Controls/GridLayer.cs` | editor.md, "Drawing Grid" / "Visible Grid" | `VisibleGridTests` |
| Colors, light and dark design | `Views/Coloring/` | editor.md, "Colors" / "Light and Dark Design"; how-to.md, "New Color" | `ColorSchemeTests`, `DarkSchemeTests`, `ThemeSwitcherTests` |
| Gate palette | `Helper/GatePalette.cs`, `Views/Controls/GatePalettePanel` | editor.md, "Gate Palette" | `GatePaletteTests` |
| Selecting, moving, deleting | `Application/PageSelection.cs`, `ElementMoveSession.cs` | editing.md, "Selection" | `SelectionTests` |
| Copy / paste | `SchematicEditor.Copy` / `Paste`, `Application/PastePlan.cs` | editing.md, "Copy / Paste" | `CopyPasteTests` |
| Texts and frames | `Application/EditorPage.Annotations.cs`, `Views/Controls/AnnotationControl.cs` | editing.md, "Texts and Frames" | `AnnotationTests`, also (C) |
| Gate types, pins, look, IDs | `Helper/GateFactory.cs`, `Models/GatePinLayout.cs`, `Views/Symbols/`, `Helper/IdManager.cs` | gates.md, "Gates" | `GatePinLayoutTests`, also (C), `GateSymbolTests`, `IdManagerTests` |
| Properties dialog of an element | `ViewModels/Settings/`, `Views/Dialogs/GateSettingsDialog` | gates.md, "Gate Settings Dialogs" | by gate |
| Signals between pages | `ViewModels/SignalDirectory.cs`, `SignalFlagViewModel.cs` | gates.md, "Cross-Page Signals" | `SignalFlagTests` |
| Ports and names of inputs/outputs | `Models/IoNameTable.cs`, `ViewModels/IoPortDirectory.cs`, `IoOverviewViewModel.cs` | gates.md, "I/O Ports and Names" | `IoNameTests`, `IoOverviewTests` |
| Wires: nets, connecting, routing, dragging | `Application/NetGraphManager.cs`, `ViewModels/Routing/`, `Application/SegmentDragSession.cs` | routing-and-nets.md §1 | `WireDrawingTests`, `LargeNetTests` |
| Wires: splitting / arcs at crossings | `NetSegment.Splits` / `ViewModels/Routing/WireCrossings.cs` | routing-and-nets.md, "Split Points" / "Crossing Arcs" | `WireSplitTests`, `WireCrossingTests` |
| Feedback loops in the editor | `Application/GateGraph.cs` | routing-and-nets.md, "Page-Wide Coordinator" | `GateGraphTests` |
| Project file, loading, saving | `Models/Project/`, `SchematicEditor.ExportProject` / `LoadProject` | project-and-settings.md, "Project Model" | `ProjectFileTests`, `ProjectSerializerTests` (C) |
| Undo / Redo | `Application/UndoHistory.cs` | project-and-settings.md, "Undo / Redo" | `UndoRedoTests` |
| Program and project settings | `Services/AppSettings.cs`, `AppSettingsStore.cs`, `Views/Dialogs/SettingsDialog` | project-and-settings.md, "Application and Project Settings" | `AppSettingsTests` |
| Recent projects | `Services/RecentProjectsStore.cs` | project-and-settings.md, "Recently Opened Projects" | `RecentProjectsTests` |
| Backups, crash recovery | `Application/AutoBackup.cs`, `Services/Backup*.cs` | project-and-settings.md, "Automatic Backups" | `BackupTests`, `BackupFilesTests` |
| Schematic check (`F7`) | `ViewModels/SchematicCheckViewModel.cs`, `Views/Controls/CheckResultPanel` | compiler.md, "Checking the Schematic" | `SchematicCheckTests` |
| Compiler, EEPROM image | `Compiler/NetlistCompiler.cs`, `EepromCompiler.cs`, `EepromLayout.cs` | compiler.md | `NetlistCompilerTests` (C), `EepromCompilerTests` (C) |
| Reading an EEPROM image back | `Compiler/EepromDecoder.cs` | compiler.md, "Decoding an Image" | `EepromDecoderTests` (C) |
| Automatic layout of a decoded image | `Layout/AutoLayout.cs`, `CircuitLayout.cs` | compiler.md, "Automatic Layout" | `AutoLayoutTests` (C), `AutoLayoutLoadTests` |
| Export / import of the EEPROM image (`.bin`) | `MainWindow.ExportImage` / `ImportImageAsync`, `Compiler/EepromFile.cs` | compiler.md, "Exporting the Image" / "Importing an Image" | `ExportImageTests`, `ImportImageTests`, `EepromFileTests` (C) |
| Printing, PDF | `Printing/`, `ViewModels/PrintViewModel.cs` | printing.md | `PrintDialogTests`, `PrintSheetTests` |
| One-time converter for firmware 1.20 dumps | `Tools/V1-Konverter/` (from the repository root) | Tools/V1-Konverter/LIESMICH.md | `V1ConverterTests` (C) |
| Debugger, packets | `SmaHo-C Debugger/` | debugger-protocol.md | – |

**Step-by-step lists** for a new gate type, tool, setting, project file property or element: [docs/how-to.md](docs/how-to.md).

## 4. Rules
- **Project content**: everything that belongs to a schematic must be part of `ProjectDocument`. New property: export, import, tests, and a higher `CurrentFormatVersion`.
- **Undo**: every finished user change must raise `EditorPage.ChangeCompleted`, otherwise it has no undo step and is missing in backups. Changes that reach other pages must be covered by `SchematicEditor.RecordPageChange` (so far: pages with signal flags or I/O gates); project-wide data belongs into `ProjectSnapshot` (so far: I/O names).
- **After undo, load and cancelled drags** pages are built anew: never keep references to `EditorPage`, gates or nets. Refer to a page by `EditorPage.Id`, never by its title.
- **Colors** only in `Views/Coloring/`, by meaning, used through `DynamicResource` or `SchemeBrushes`; no brushes or pens in static fields. Every color needs a light and a dark value, every window the style `ControlKeys.WindowStyle`.
- **Printing** draws a hidden copy of the project on another thread: static geometries and other shared WPF objects of page controls must be frozen.
- **Routes**: pass `NetSegment.Splits` to every `OrthogonalRouter.Simplify` call on an existing route.
- **Gate properties** are edited in the shared `GateSettingsDialog`, no separate dialogs or inline editing.
- **Tests never touch the user's data**: user profile and printers are connected only in `App.OnStartup`, keep it that way. The clipboard is connected by default, so tests must replace `SchematicEditor.Clipboard` (`FakeClipboard`). Use `FakePrintOutput` and temporary folders.
- **Tests never depend on the user's keyboard, mouse or focus** (`TestEnvironment`): Windows reports keys pressed in other programs too. Query modifier keys only through `KeyboardModifiers.Current`, set them in tests with `KeyboardState`. Before keys that a WPF control evaluates itself, call `KeyboardState.ReleaseAllForWpf`. In a window use fixed points, not `Mouse.GetPosition`. Windows shown by tests stay off-screen, not activated and without a taskbar button.
- **Wording**: user-facing texts are German. A tab is called **"Zeichnung"** there (UI, messages, printout, README), never "Seite"; a printed sheet is a "Blatt". In code, comments and `docs/` it stays `Page` / "Seite" / "page".
- **Help**: changed tools, mouse actions or shortcuts must be updated in `Views/Dialogs/HelpWindow.xaml`.

## 5. Pitfalls
- `GateConnectionModel` is not suitable for the compiler, which uses `Compiler/Netlist.cs`: gate IDs are only unique within one pool (`I0`, `B0`, `D0` all have ID 0), it carries no `GateType`, `FromIndex`/`ToIndex` are global anchor indices (an output index is offset by the gate's input count), and signal flags appear with ID -1.
- Pin order = anchor order = firmware pin order (inputs, then outputs) and part of the file format. Never reorder the anchors of an existing gate.
- Nets have no limit for inputs in the editor; only the check reports what the controller cannot hold. List gates (fan-out) are created by `EepromCompiler` and invisible to the user.
- Images do not fit firmware <= 2.1, whose smaller limits lead to other addresses and gate IDs.

## 6. Build and Test
```powershell
dotnet build "SmaHo-C IDE.sln" --artifacts-path <temporary folder>
dotnet test "SmaHo-C IDE.Tests" --no-build --artifacts-path <same folder> --filter "FullyQualifiedName~SelectionTests"
```
- Always build into a temporary folder: the IDE is often running and locks its normal output folder.
- While working, run the test classes from §3; run both test projects completely before finishing. The IDE tests need no visible window. Tests that render images can fail in a locked or disconnected remote desktop session: repeat them before changing code.

## 7. Keeping These Docs Useful
- `AGENTS.md` is loaded in every session: a new feature gets at most one row in §3 (and a rule in §4 if others can break it). No feature lists, no status reports, no change history.
- Details go into the matching section in `docs/`: what the code does not show, such as reasons, rules and pitfalls. A new topic gets its own `## ` section.
- When a roadmap item is done, delete it there. Keep only decisions and rejected alternatives, in one line.

| File in `docs/` | Content |
|---|---|
| [editor.md](docs/editor.md) | Main window, editor and page logic, viewport, grid, palette, page tabs, colors, light and dark design |
| [editing.md](docs/editing.md) | Selection, copy/paste, texts and frames |
| [gates.md](docs/gates.md) | Gate classes, symbols, pin table, ID pools, properties dialogs, signals, I/O ports |
| [routing-and-nets.md](docs/routing-and-nets.md) | Nets, router, drawing and dragging wires, splits, arcs, feedback |
| [project-and-settings.md](docs/project-and-settings.md) | Project file, undo, settings, recent projects, backups |
| [compiler.md](docs/compiler.md) | Netlist, validation, EEPROM image, decoding, automatic layout, schematic check |
| [printing.md](docs/printing.md) | Sheets, printer, PDF |
| [debugger-protocol.md](docs/debugger-protocol.md) | Packets and commands of the controller |
| [how-to.md](docs/how-to.md) | Step-by-step lists for typical extensions |
| [roadmap-and-specs.md](docs/roadmap-and-specs.md) | Open work, decisions, controller limits and EEPROM format, ideas |
