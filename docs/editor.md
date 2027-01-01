# Editor: Window, Pages, Drawing Area

Read only the section you need. Paths are relative to `SmaHo-C IDE/`, except `Models/` and `Compiler/`, which lie in the WPF-free library `SmaHo-C.Core/`. Core namespaces are still `SmaHo_C_IDE.Models...`; in XAML they need `;assembly=SmaHo-C.Core`. `Core` exposes its internals to the IDE (`IoGateModel.SetPort`).

## Entry & Shell
- `MainWindow.xaml` / `MainWindow.xaml.cs`:
  - `Menu` items (`Datei`, `Bearbeiten`, `Ansicht`, `Werkzeuge`, `Hilfe`): all work except the debug entry in `Werkzeuge`, which is disabled with the tooltip "Noch nicht verfügbar". Reading and writing the controller (the entries exclude each other): [debugger-protocol.md](debugger-protocol.md). In detail: project files, recently opened projects, printing, PDF export, export of the EEPROM image ([compiler.md](compiler.md), "Exporting the Image") and `Beenden` in `Datei` (`Close()`, so `OnClosing` prompts for unsaved changes), Undo/Redo (header shows the affected change) and cut/copy/paste and `Zeichnung hinzufügen` (`SchematicEditor.AddPage()`, the same as the `+` tab) in `Bearbeiten`, `Schaltplan prüfen` (`F7`) and `Einstellungen...` in `Werkzeuge`, and `Ansicht`: `Alles anzeigen` (`Home`), `Zoom 100 %` (`Ctrl+0`), `Raster` and `Gatter-Leiste` (show/hide the palette).
  - `Hilfe`: `Views/Dialogs/HelpWindow` is a short user guide as a `FlowDocument` in XAML, non-modal and open at most once; `AboutDialog` shows the version from `SmaHo-C IDE.csproj` (`<Version>`, scheme `year.month.release number`, e.g. `26.12.4` = 4th release, from December 2026; set by hand for every release) and both firmware limits (`EepromLayout.MinFirmwareVersion` for images, `ControllerInfo.MinFirmware` for the connection). **Changed tools, mouse actions or shortcuts must be updated in `HelpWindow.xaml`**; a test compares it with the shortcuts in the menu.
  - `WndProc` hook forwards `WM_MOUSEHWHEEL` (second/tilt wheel, no WPF event) to the current page.
  - Left `StackPanel` binds `ToggleButton.IsChecked` to `SchematicEditor.CurrentEditMode` via `Helper/EnumToBoolConverter.cs`.
  - `AddGate` button calls `SchematicEditor.StartPlacingLastType()`: places the type used last and shows the palette if it is hidden; without a last type it only shows the palette. All types are chosen in the palette (see "Gate Palette").
  - Bottom `StatusBar` displays `StatusText` (colored by `StatusSeverity`: `Info`, `Warning`, `Error`), `PageStatsText` and `ZoomText`. `Esc` cancels the active operation, or else clears the selection, or else returns to `EditMode.Select`; a right click on the drawing area cancels the active operation or ends placing or splitting; `Ctrl+A` selects all gates, texts and frames of the page and `Del` deletes the selection (both, like `Ctrl+C`/`X`/`V`, are left to a focused text field or menu); `Backspace` removes the last corner while click drawing.
  - **Icons** (`Resources/`): `App.ico` is `ApplicationIcon` and belongs to `MainWindow`, every other window has its own. `AboutDialog` shows the logo from `App.png` (512 px), because WPF picks a small image of an `.ico` and scales it up on high DPI. `Project.ico` is for `.smaho` files in the Explorer and not used by the IDE itself: `FileIcon.targets` adds it to the exe as a second Windows icon (ID 32513, the program icon has 32512). It must not be a WPF `Resource` as well, that locks the file during the build. The files are generated from the SVG in `Tools/Symbole/` (steps in its `LIESMICH.md`), never edit them directly. In XAML refer to them relative to the file (`../../Resources/…`).
  - `Views/Toolbar/` and `Views/Pages/` exist in `.csproj` as empty folders.

## Application Layer (`Application/`)
- `SchematicEditor.cs` (`INotifyPropertyChanged`):
  - Holds global `_logicGates` (`List<LogicGateBaseModel>`) and aggregated `_gateConnections` (`List<GateConnectionModel>`), plus `_pages` (`List<EditorPage>`).
  - Manages `TabControl`: keeps a trailing `"+"` `TabItem` to spawn new `EditorPage` instances (one `SchematicViewport` each, so every page keeps its own zoom and position).
  - `RefreshStatsAndConnections()` rebuilds `_gateConnections` from all pages and updates `PageStatsText` whenever a page raises `GraphChanged`.
  - Propagates `CurrentEditMode` (default `EditMode.Select`) and `IsActivated` to the active `EditorPage`.
- `EditorPage.cs` (texts and frames in the partial file `EditorPage.Annotations.cs`):
  - Subscribes to `SchematicViewport.Surface` (not the `Canvas`, which has size 0) `MouseLeftButtonDown`, `MouseMove`, `MouseLeftButtonUp`, `MouseRightButtonDown`, `MouseLeave`.
  - `EditMode.Select`: drags `JunctionNetNode`s and single wire legs (`SegmentDragSession`) on the canvas; a drag starting on empty space (also inside a frame) opens the selection rectangle. `LogicGateBaseControl` recognizes clicks and drags on gates, but only reports them (`Pressed`, `Clicked`, `Dragged`); `EditorPage` changes the selection and moves the gates (see [editing.md](editing.md), "Selection").
  - `EditMode.AddGate`: invokes `GateRequested()`, attaches `EditState`, `DeletionRequested` and `SettingsRequested`, adds `ViewModel` to `_gateViewModels`, adds control to `_canvas`, centers it on the click (`CenterGateAt`). While hovering, `UpdateGatePreview` shows a half-transparent gate from `GatePreviewRequested()` (`GateFactory.CreatePreview`, placeholder ID, label `?`); it is display only (not hit-testable) and never enters `_gateViewModels`, the ID pool or the net graph. It is hidden over existing gates.
    - Clicks on existing gates are handled by `LogicGateBaseControl` and never place a gate; a double-click opens the settings dialog. Only the first click of a sequence sets `EditState.ClickedGate`, and the surface ignores clicks with `ClickCount >= 2`, so a double-click on empty space places exactly one gate and opens no dialog.
    - `EditorPage.ShowSettingsDialog` is the replaceable dialog call for tests.
  - `EditMode.AddText`, `EditMode.AddFrame`: see [editing.md](editing.md), "Texts and Frames".
  - `EditMode.Connect`: magnetic snap ring (`cAnchorHitRadius = 10.0`, `cWireHitRadius = 8.0`; screen units, converted by `HitScale`, at most doubled when zoomed out), live preview of the real route (`Polyline`) colored by `NetGraphManager.CanConnect`, wiring by drag or by click drawing, delegates commit to `NetGraphManager.TryConnect`, which takes the previewed route unchanged. A double-click on a gate opens its settings dialog, unless the first click started a wire or one is being drawn (pins and wires take precedence); `EditorPage.CanvasOnMouseDown` handles this, not the gate control.
  - `EditMode.Remove`: hovering highlights wire segments in `Crimson`; clicking a wire calls `NetGraphManager.RemoveSegment`. Deleting gates, texts and frames (single or selection) runs through `EditorPage.DeleteElements` -> `NetGraphManager.RemoveGates`.
  - `EditMode.SplitWire`: hovering shows the split position (`UpdateSplitHover`, `SplitMarks`), a click splits the wire leg there (`HandleSplitAtPoint` -> `NetSegment.SplitLeg`, one undo step) or explains in the status bar why not. Gates behave as while placing (double-click opens the dialog), and a right click ends the tool (`ToolEndRequested`). See [routing-and-nets.md](routing-and-nets.md), "Split Points" in [routing-and-nets.md](routing-and-nets.md).
- `NetGraphManager.cs`:
  - Page-level net & directed graph coordinator (merges, splits, junction pruning, cycle detection via BFS). See [routing-and-nets.md](routing-and-nets.md).
  - Owns the page's `CrossingMarkers` (`Views/Controls/Routing/`), which keeps the arcs at wire crossings up to date; each wire is drawn by a `WireLine`. See [routing-and-nets.md](routing-and-nets.md), "Crossing Arcs" in [routing-and-nets.md](routing-and-nets.md).
- `GateGraph.cs`:
  - Directed signal flow between gates of **all** pages including signal flags, built on demand by `SchematicEditor.BuildGateGraph`; `ClosesCycle` checks a connection that is only planned, `IsInCycle` one that is already in the graph. The latter finds all loops once per graph (`LoopFinder`), because `UpdateFeedback` asks for every net after every change; a search per net took about 80 ms with 1000 gates.
- `SegmentDragSession.cs`:
  - One drag of a wire leg, including junctions that slide along with it.
- `PageSelection.cs`, `InnerWires.cs`, `ElementMoveSession.cs`:
  - Selected elements of a page (gates, texts, frames), the wires between the gates, and moving elements as a rigid group (see [editing.md](editing.md), "Selection").
- `FrameResizeSession.cs`, `PageElementText.cs`:
  - Resizing one frame; names and counts of elements for status bar and undo descriptions.

## Viewport (`Views/Controls/SchematicViewport.cs`)
- `Surface` (clipping `Border`, receives all mouse input and capture) -> `Canvas` (size 0, `RenderTransform` = zoom + offset) plus two own `ScrollBar`s. Always query positions relative to `Canvas`; they are drawing coordinates independent of zoom.
- Input: wheel = zoom at the cursor (10 %-800 %), `Shift`+wheel = vertical, second wheel (with or without `Shift`) or `Ctrl+Shift`+wheel = horizontal, holding the middle button = pan (also while click drawing a wire).
- `GridLayer` lies behind `Surface` and draws the background and the visible grid (see "Visible Grid"). `Surface` itself is transparent and only receives the mouse.
- Scroll range = content + current view + half a view of margin, so it is always possible to scroll on; it stays fixed while a thumb is dragged. Technical limit: +/-100 000 units. Call `InvalidateExtent()` after content changes (`EditorPage` does so on `GraphChanged`, the viewport itself on mouse up). `ViewChanged` fires on every zoom/scroll.

## Drawing Grid (`Helper/DrawingGrid.cs`)
- One instance per project, owned by `SchematicEditor`, passed to every `EditorPage` (`EditState.Grid`), `NetGraphManager`, net and segment. The step is stored in `ProjectSettings`, which also defines the default (`DefaultGridStepMillimeters`).
- Scale: 4 units = 1 mm. Base resolution `Resolution` = 0.1 unit (0.025 mm, about 0.001 inch); working grid `Step` is a multiple of it. `OrthogonalRouter.Epsilon` is half the base resolution.
- Changing the grid never moves anything. Elements snap to the absolute grid only when they are dragged by at least 4 screen px (a plain click changes nothing).
- Gate geometry: the origin snaps; all pins must lie on multiples of 20 units (5 mm) relative to it (x = 0 / 80, y = 20/40/60/80). Signal flags are wider (x = 0 / 100; 120 in older versions, wires of old files are fitted to the pin when loading). **Keep the multiples of 20 for new gate controls**, so pins are on every grid up to 5 mm.
- The grid gives way where it would block a connection: pins are always hit exactly; `Snap(value, guides, tolerance)` prefers a guide axis (pin, neighbour leg, last wire point) if it is closer than the grid point or if the grid is much finer than the snap range; `Midpoint` falls back to the base resolution if there is no grid point between two ends.

## Visible Grid (`Views/Controls/GridLayer.cs`, `Helper/GridSpacing.cs`)
- Display only: not hit-testable, not part of the `Canvas` (so it does not affect the scroll range or `Alles anzeigen`), not in the project file. Shows the working grid from the drawing origin, also at negative coordinates.
- `GridSpacing.GetInterval` picks every 1st, 2nd, 5th, 10th, 20th… grid line, so that at least 8 screen units lie between them. The default grid is complete from 80 % zoom upwards.
- Draws only the visible part in screen coordinates on every view change, so the effort does not depend on the size of the schematic. Each row of dots is one dashed line: single shapes would be tens of thousands, and a tiled brush was blurred and about three times slower in software rendering.
- `SchematicEditor` passes step and display settings to every viewport (`SetGrid`): in `CreatePage` and, for changes, in `UpdateVisibleGrid`.

## Gate Palette (`Helper/GatePalette.cs`, `ViewModels/GatePaletteViewModel.cs`, `Views/Controls/GatePalettePanel`)
- Tree between toolbar and drawing area. `GatePalette.Groups` is the **only place for groups and order**; names and tooltips come from `GateTypeInfo` (`GetDisplayName`, `GetToolTip`). A new gate type needs an entry there (checked by a test). The group "Beschriftung" lists `AnnotationType`s instead of gate types (`GatePaletteGroup.Annotations`, names in `AnnotationTypeInfo`).
- `SchematicEditor.Palette` holds the view model. The highlighted entry is derived from mode and type (`UpdateActivePaletteType`), so every way out of `EditMode.AddGate`, `AddText` or `AddFrame` ends the highlight. A collapsed group is highlighted instead of its active entry. The keyboard focus is only a frame: selecting an entry with the arrow keys places nothing, `Enter` does (on a group it expands or collapses).
- **Click or drag**: `GatePalettePanel` holds the mouse from pressing on and only reports `EntryActivated` or `EntryDragStarted`. `MainWindow` calls `StartPlacing`, `DragGate` or `DragText`; dragging `Rahmen` only starts the frame tool, because a frame is drawn with the mouse; `MainWindow.RunDragDrop` is replaceable for tests.
- **Dragging**: `DragGate` activates `EditMode.AddGate` for the preview and sets `EditorPage.AcceptsDrop` only while it runs, so files, other programs and other IDE windows cannot drop anything. Like a click, a drop never puts a gate on an existing one. The page returns to `EditMode.Select` **before** placing, so the result or error stays in the status bar. One undo step; a cancelled drag also ends in `EditMode.Select`.
- The shortcuts of `MainWindow` also work with the focus in the tree, including `Home` (`Alles anzeigen`).
- **Icons**: `Views/Symbols/GateTypeIcon` draws the shared `GateSymbols` (outline for signal flags), shrunk to the size of the element but never enlarged.
- **Settings**: `AppSettings.GatePalette` (visibility, width, expanded groups), saved by `MainWindow.SavePaletteSettings` right after a change, the width when the mouse is released. The names of `GatePaletteGroups` are part of the settings file, do not rename them.

## Page Names (`Views/Controls/PageTabHeader`)
- The header of every page tab is a `PageTabHeader`: double-click edits the name, `Enter` applies it, `Esc` cancels. Leaving the field (click elsewhere, other tab, saving) applies a valid name and discards an empty one. Names are trimmed; `Enter` on an empty name shows a warning and keeps the field open.
- Names are stored in `PageDocument.Title` and may occur several times, so never use them as an identifier. The `*` for unsaved changes is not part of the name ([project-and-settings.md](project-and-settings.md), "Marks for Unsaved Changes"). New pages get `ProjectDocument.GetNewPageTitle(page count)` (`Neue Zeichnung n`; projects from older versions keep their stored titles).
- `SchematicEditor` applies the name via `EditorPage.Rename` (one undo step). While `IsRenamingPage` is true, `MainWindow` leaves all keys except the file shortcuts to the text field. `ExportProject` finishes a running rename; `Undo`, `Redo` and `LoadProject` cancel it.

## Deleting Pages
- Context menu of the page tab (`PageTabHeader.DeleteRequested`) -> `SchematicEditor.PageDeletionRequested` -> `MainWindow.DeletePage`, which shows all prompts, then `SchematicEditor.DeletePage`. The menu is disabled while the name is being edited.
- The last page cannot be deleted (`IsLastPage`); the window offers a new empty project instead, including the usual prompt for unsaved changes.
- Refused while signals connect the page with **other** pages; `GetCrossPageConnections` lists the signals and pages. Signals used only within the page, targets without source and unnamed flags do not block it.
- A page with gates, texts or frames (`EditorPage.IsEmpty` is false) needs a confirmation that names its content. `DeletePage` itself never asks, but throws `InvalidOperationException` for the last page and for connected pages.
- One undo step: `DeletePage` restores the current history state without the page (`TryRestoreState`), which also rebuilds the ID pools and so frees the gate IDs. Undo creates the page anew, zoomed to fit.

## Reordering Pages (`Views/Controls/PageTabDrag.cs`)
- Dragging a page tab, or `Nach links` / `Nach rechts` in its context menu -> `SchematicEditor.MovePage(page, newIndex)`. The order is that of `ProjectDocument.Pages`; one undo step without new page snapshots. The moved page becomes active; undo and redo keep the page that is active at that moment.
- `PageTabDrag` only finds the gap under the mouse (also with several rows of tabs), draws the marker as an adorner and reports `Dropped`. Nothing is reordered before the button is released. No marker = releasing changes nothing (old position, or more than 30 units above or below the tabs). `Esc`, `Ctrl+Z`, `LoadProject` and a lost mouse capture cancel.
- `PageTabHeader.Pressed` starts it, never while the name is being edited. `+` has no `PageTabHeader`, so it cannot be dragged; a drop behind it lands before it.
- **Tabs are only rearranged by `ArrangeTabs`** (also for undo and deletion), which moves the other tabs around the selected one. Never take the selected tab out of the `TabControl`: it would lose the keyboard focus, WPF could pass it to `+`, and that creates a page.
- Page numbers: `RefreshStatsAndConnections` renews the directories and, via `SchematicCheckViewModel.UpdatePageLabels`, the pages named in the check result. References use `EditorPage.Id`, so jumps stay correct.

## Colors (`Views/Coloring/`)
- `SchemeColors` = keys named after their meaning, `LightScheme.xaml` / `DarkScheme.xaml` = values of the user interface, `PrintScheme.xaml` = light scheme plus print-only colors. A test (`ColorSchemeTests`) refuses fixed colors anywhere else; only `Transparent` is allowed, it is needed for mouse hits.
- **Lookup**: the keys are `ComponentResourceKey`s, so WPF finds the light scheme in `Themes/Generic.xaml` when nothing else is set. That is why it also works without `App`, as in tests. A dictionary with the same keys further up wins: in `App.Resources` for all windows, or at the root of a tree as for printing.
- **Gate colors** chosen by the user (`AppSettings.GateColors`): one entry of a fixed list (`GateColor`, values `SchemeColors.GateColor*`) per gate group, no free color picker. `GateColorOverrides` puts them into the resources of the page `TabControl`, and only those that differ from the default: the hidden copy for printing runs with default settings, so its own colors stay in force.
  - The brushes are resolved when the settings are applied, so `GateColorOverrides` watches the scheme and applies the last choice again after a switch. The user keeps the chosen hue and gets its tone in the new scheme.
  - Mint is not in the list, it is too close to green and turquoise and marks the signal flags.
- **Light and dark**: see "Light and Dark Design".
- **Speed**: every page is rebuilt on undo and load, so each `DynamicResource` in a gate counts. `WireLine.SetColor` skips unchanged colors because the style of a net is set again for every added segment.

## Light and Dark Design (`Views/Coloring/`)
- **Principle**: light = nothing is added, so WPF draws the standard controls as always. Dark = one dictionary, `DarkTheme.xaml` (`DarkScheme.xaml` + `DarkControls.xaml`), in `App.Resources`. Never put styles for standard controls into the light design, its look must not change.
- **`ThemeSwitcher`** adds and removes that dictionary (`AppSettings.Theme`: light, dark, like Windows). A high contrast theme of Windows always wins, then nothing is added. It exists only in the running app (`App.OnStartup`); `new MainWindow()` stays light. Tests pass their own dictionary, usually `window.Resources`. `MainWindow` applies the setting in its constructor, before anything is visible.
- **Every window** needs `Style="{DynamicResource {x:Static coloring:ControlKeys.WindowStyle}}"`, because implicit styles do not reach derived window classes. The style also sets `WindowFrame.IsDark` for the title bar, which Windows draws (`DwmSetWindowAttribute`). A test finds windows without it.
- **`DarkControls.xaml`**: styles of the standard controls with the measures of the Windows templates (Aero2), so windows have the same size in both designs. Colors only through `ControlKeys`; many Windows templates follow the overridden `SystemColors` brushes. Own templates only where Windows uses fixed light colors, because **a new template rebuilds the content** of a control. Pitfalls:
  - Rows of `ListView` / `ListBox` with their own `ItemContainerStyle` get no implicit style. They set `ControlKeys.TableRowTemplate` / `ListRowTemplate` in a **trigger on `WindowFrame.IsDark`** (inherited by everything in the window). A plain setter breaks the light design: without a value the rows get their template too late, and `Enter` in the I/O table no longer finds the next field.
  - The built-in context menus of text fields and of the help are internal WPF classes that no style reaches, so the dark styles replace them.
  - `ComboBox` is only styled for lists without free input, `TabControl` only for tabs at the top.
- **Switching at run time** must not touch project, history, selection or a running action (`ThemeSwitcherTests`). Focus, mouse capture and unfinished input survive because WPF checks them only after the new layout. Exception: the rows of the I/O table get new text fields, there `IoOverviewDialog` restores focus and selection.
- **Values**: `DarkSchemeTests` checks contrast (text 4.5:1, lines 3:1, also on selections and frames) and the distance between states. New combinations of text and background belong into that test. `SchemeValues` holds what is not a color (opacity of an outdated check result).
- **Always light**: message boxes and file dialogs of Windows, and everything printed.
