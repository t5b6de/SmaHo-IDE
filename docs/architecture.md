# Architecture & Protocol Reference

## 1. `SmaHo-C IDE` Class & File Map

Paths are relative to `SmaHo-C IDE/`, except `Models/`, which lies in the WPF-free library `SmaHo-C.Core/` (`net8.0`). Its namespaces are still `SmaHo_C_IDE.Models...`; in XAML they need `;assembly=SmaHo-C.Core`. `Core` exposes its internals to the IDE (`IoGateModel.SetPort`).

### Entry & Shell
- `MainWindow.xaml` / `MainWindow.xaml.cs`:
  - `Menu` items (`Datei`, `Bearbeiten`, `Ansicht`, `Werkzeuge`, `Hilfe`): all work except the controller and debug entries in `Werkzeuge`, which are disabled with the tooltip "Noch nicht verfügbar" until step E (roadmap §3). In detail: project files, recently opened projects, printing, PDF export and `Beenden` in `Datei` (`Close()`, so `OnClosing` prompts for unsaved changes), Undo/Redo (header shows the affected change) and cut/copy/paste and `Zeichnung hinzufügen` (`SchematicEditor.AddPage()`, the same as the `+` tab) in `Bearbeiten`, `Schaltplan prüfen` (`F7`) and `Einstellungen...` in `Werkzeuge`, and `Ansicht`: `Alles anzeigen` (`Home`), `Zoom 100 %` (`Ctrl+0`), `Raster` and `Gatter-Leiste` (show/hide the palette).
  - `Hilfe`: `Views/Dialogs/HelpWindow` is a short user guide as a `FlowDocument` in XAML, non-modal and open at most once; `AboutDialog` shows the version from `SmaHo-C IDE.csproj` (`<Version>`, scheme `year.month.release number`, e.g. `26.12.4` = 4th release, from December 2026; set by hand for every release) and `EepromLayout.MinFirmwareVersion`. **Changed tools, mouse actions or shortcuts must be updated in `HelpWindow.xaml`**; a test compares it with the shortcuts in the menu.
  - `WndProc` hook forwards `WM_MOUSEHWHEEL` (second/tilt wheel, no WPF event) to the current page.
  - Left `StackPanel` binds `ToggleButton.IsChecked` to `SchematicEditor.CurrentEditMode` via `Helper/EnumToBoolConverter.cs`.
  - `AddGate` button calls `SchematicEditor.StartPlacingLastType()`: places the type used last and shows the palette if it is hidden; without a last type it only shows the palette. All types are chosen in the palette (see "Gate Palette").
  - Bottom `StatusBar` displays `StatusText` (colored by `StatusSeverity`: `Info`, `Warning`, `Error`), `PageStatsText` and `ZoomText`. `Esc` cancels the active operation, or else clears the selection, or else returns to `EditMode.Select`; a right click on the drawing area cancels the active operation or ends placing or splitting; `Ctrl+A` selects all gates, texts and frames of the page and `Del` deletes the selection (both, like `Ctrl+C`/`X`/`V`, are left to a focused text field or menu); `Backspace` removes the last corner while click drawing.
  - `Views/Toolbar/` and `Views/Pages/` exist in `.csproj` as empty folders.

### Application Layer (`Application/`)
- `SchematicEditor.cs` (`INotifyPropertyChanged`):
  - Holds global `_logicGates` (`List<LogicGateBaseModel>`) and aggregated `_gateConnections` (`List<GateConnectionModel>`), plus `_pages` (`List<EditorPage>`).
  - Manages `TabControl`: keeps a trailing `"+"` `TabItem` to spawn new `EditorPage` instances (one `SchematicViewport` each, so every page keeps its own zoom and position).
  - `RefreshStatsAndConnections()` rebuilds `_gateConnections` from all pages and updates `PageStatsText` whenever a page raises `GraphChanged`.
  - Propagates `CurrentEditMode` (default `EditMode.Select`) and `IsActivated` to the active `EditorPage`.
- `EditorPage.cs` (texts and frames in the partial file `EditorPage.Annotations.cs`):
  - Subscribes to `SchematicViewport.Surface` (not the `Canvas`, which has size 0) `MouseLeftButtonDown`, `MouseMove`, `MouseLeftButtonUp`, `MouseRightButtonDown`, `MouseLeave`.
  - `EditMode.Select`: drags `JunctionNetNode`s and single wire legs (`SegmentDragSession`) on the canvas; a drag starting on empty space (also inside a frame) opens the selection rectangle. `LogicGateBaseControl` recognizes clicks and drags on gates, but only reports them (`Pressed`, `Clicked`, `Dragged`); `EditorPage` changes the selection and moves the gates (see "Selection").
  - `EditMode.AddGate`: invokes `GateRequested()`, attaches `EditState`, `DeletionRequested` and `SettingsRequested`, adds `ViewModel` to `_gateViewModels`, adds control to `_canvas`, centers it on the click (`CenterGateAt`). While hovering, `UpdateGatePreview` shows a half-transparent gate from `GatePreviewRequested()` (`GateFactory.CreatePreview`, placeholder ID, label `?`); it is display only (not hit-testable) and never enters `_gateViewModels`, the ID pool or the net graph. It is hidden over existing gates.
    - Clicks on existing gates are handled by `LogicGateBaseControl` and never place a gate; a double-click opens the settings dialog. Only the first click of a sequence sets `EditState.ClickedGate`, and the surface ignores clicks with `ClickCount >= 2`, so a double-click on empty space places exactly one gate and opens no dialog.
    - `EditorPage.ShowSettingsDialog` is the replaceable dialog call for tests.
  - `EditMode.AddText`, `EditMode.AddFrame`: see "Texts and Frames".
  - `EditMode.Connect`: magnetic snap ring (`cAnchorHitRadius = 10.0`, `cWireHitRadius = 8.0`; screen units, converted by `HitScale`, at most doubled when zoomed out), live preview of the real route (`Polyline`) colored by `NetGraphManager.CanConnect`, wiring by drag or by click drawing, delegates commit to `NetGraphManager.TryConnect`, which takes the previewed route unchanged. A double-click on a gate opens its settings dialog, unless the first click started a wire or one is being drawn (pins and wires take precedence); `EditorPage.CanvasOnMouseDown` handles this, not the gate control.
  - `EditMode.Remove`: hovering highlights wire segments in `Crimson`; clicking a wire calls `NetGraphManager.RemoveSegment`. Deleting gates (single or selection) runs through `EditorPage.DeleteGates` -> `NetGraphManager.RemoveGates`.
  - `EditMode.SplitWire`: hovering shows the split position (`UpdateSplitHover`, `SplitMarks`), a click splits the wire leg there (`HandleSplitAtPoint` -> `NetSegment.SplitLeg`, one undo step) or explains in the status bar why not. Gates behave as while placing (double-click opens the dialog), and a right click ends the tool (`ToolEndRequested`). See "Split Points" in [routing-and-nets.md](routing-and-nets.md).
- `NetGraphManager.cs`:
  - Page-level net & directed graph coordinator (merges, splits, junction pruning, cycle detection via BFS). See [routing-and-nets.md](routing-and-nets.md).
  - Owns the page's `CrossingMarkers` (`Views/Controls/Routing/`), which keeps the arcs at wire crossings up to date; each wire is drawn by a `WireLine`. See "Crossing Arcs" in [routing-and-nets.md](routing-and-nets.md).
- `GateGraph.cs`:
  - Directed signal flow between gates of **all** pages including signal flags, built on demand by `SchematicEditor.BuildGateGraph`; `ClosesCycle` checks a connection that is only planned, `IsInCycle` one that is already in the graph. The latter finds all loops once per graph (`LoopFinder`), because `UpdateFeedback` asks for every net after every change; a search per net took about 80 ms with 1000 gates.
- `SegmentDragSession.cs`:
  - One drag of a wire leg, including junctions that slide along with it.
- `PageSelection.cs`, `InnerWires.cs`, `ElementMoveSession.cs`:
  - Selected elements of a page (gates, texts, frames), the wires between the gates, and moving elements as a rigid group (see "Selection").
- `FrameResizeSession.cs`, `PageElementText.cs`:
  - Resizing one frame; names and counts of elements for status bar and undo descriptions.

### Gate Palette (`Helper/GatePalette.cs`, `ViewModels/GatePaletteViewModel.cs`, `Views/Controls/GatePalettePanel`)
- Tree between toolbar and drawing area. `GatePalette.Groups` is the **only place for groups and order**; names and tooltips come from `GateTypeInfo` (`GetDisplayName`, `GetToolTip`). A new gate type needs an entry there (checked by a test). The group "Beschriftung" lists `AnnotationType`s instead of gate types (`GatePaletteGroup.Annotations`, names in `AnnotationTypeInfo`).
- `SchematicEditor.Palette` holds the view model. The highlighted entry is derived from mode and type (`UpdateActivePaletteType`), so every way out of `EditMode.AddGate`, `AddText` or `AddFrame` ends the highlight. A collapsed group is highlighted instead of its active entry. The keyboard focus is only a frame: selecting an entry with the arrow keys places nothing, `Enter` does (on a group it expands or collapses).
- **Click or drag**: `GatePalettePanel` holds the mouse from pressing on and only reports `EntryActivated` or `EntryDragStarted`. `MainWindow` calls `StartPlacing`, `DragGate` or `DragText`; dragging `Rahmen` only starts the frame tool, because a frame is drawn with the mouse; `MainWindow.RunDragDrop` is replaceable for tests.
- **Dragging**: `DragGate` activates `EditMode.AddGate` for the preview and sets `EditorPage.AcceptsGateDrop` only while it runs, so files, other programs and other IDE windows cannot drop anything. Like a click, a drop never puts a gate on an existing one. The page returns to `EditMode.Select` **before** placing, so the result or error stays in the status bar. One undo step; a cancelled drag also ends in `EditMode.Select`.
- The shortcuts of `MainWindow` also work with the focus in the tree, including `Home` (`Alles anzeigen`).
- **Icons**: `Views/Symbols/GateTypeIcon` draws the shared `GateSymbols` (outline for signal flags), shrunk to the size of the element but never enlarged.
- **Settings**: `AppSettings.GatePalette` (visibility, width, expanded groups), saved by `MainWindow.SavePaletteSettings` right after a change, the width when the mouse is released. The names of `GatePaletteGroups` are part of the settings file, do not rename them.

### Selection (`Application/PageSelection.cs`)
- `EditorPage.Selection` holds the selected `Elements` (page order: gates, frames, texts), the `Gates` among them and the `Wires` between these. Gates, texts and frames are selected (`Views/Controls/IPageElement`); wires follow automatically. Also the basis of copy/paste.
- **Not part of the project**: no undo step, no effect on `IsModified`; exporting (saving) keeps it. It refers to live objects, so it is cleared on page change, mode change, undo/redo and load. Cancelling a drag also rebuilds the page, but `SchematicEditor.RevertPage` restores the selection by element position in the list.
- **Selecting** (`EditMode.Select` only): click = this element only, `Shift`/`Ctrl` click = add/remove, rectangle = elements that lie completely inside (`Shift`/`Ctrl` adds), click on empty space = clear. Wires and junctions take precedence over the rectangle, and dragging them keeps the selection. An already selected element changes the selection only on release without dragging, because pressing it may start a group drag. Clicks with `Shift`/`Ctrl` never count as a double-click.
- **Inner wires** (`NetGraphManager.FindInnerWires`): the parts of a net on the way between two pins of the group. A junction belongs to it only if at least two of its wires lead to selected gates; an unselected gate in between interrupts the path.
- **Moving** (`ElementMoveSession`, also for a single element): the dragged element snaps to the grid, all others and the inner junctions move by the same distance. Inner segments are shifted as a whole (`NetSegment.BeginRigidMove` / `MoveRigidly` / `EndRigidMove`) and ignore their end nodes meanwhile; outer segments adapt through their end nodes as usual. Frames take their content along (see "Texts and Frames").
- **Deleting**: `DeleteSelection` removes all elements at once (one graph update, one undo step). Does nothing while an operation is running.
- **Display**: `LogicGateBaseControl.OnRender` draws the frame behind the gate (not hit-testable, so it never covers a wire); one `WireSelectionHighlight` per page draws a halo behind all inner wires, whose own color and dashes stay visible. Colors are in `Views/SelectionBrushes.cs`. Do not use one extra line per wire: with several hundred gates that made selecting and dragging noticeably slow.
- Tests replace the modifier keys via `EditState.GetModifiers`.

### Copy / Paste (`SchematicEditor.Copy`, `Cut`, `Paste`, `Application/PastePlan.cs`)
- `Ctrl+C`, `Ctrl+X`, `Ctrl+V` and the entries in `Bearbeiten`; a focused text field or menu keeps the keys. Does nothing (with a message) while an operation is running.
- **Clipboard**: `Services/ISchematicClipboard`, implemented by `WindowsSchematicClipboard` with its own format name, UTF-8 bytes in a stream (WPF would store a string as a serialized .NET object). Windows may append null bytes, which are cut off. A locked clipboard becomes `ClipboardUnavailableException` after about 1 s; cutting then deletes nothing. **Tests must set `SchematicEditor.Clipboard`** to `FakeClipboard`, otherwise they overwrite the user's clipboard; `GetMousePosition` is replaceable too.
- **Content**: `Models/Project/FragmentDocument` = `formatVersion` (the one of the project file, so extending `PageDocument` covers both), `cutId` and a `PageDocument` with the selected gates, inner wires, texts and frames (at least one gate, text or frame). A copied frame brings only those elements inside it that are selected themselves. `NetGraphManager.Export(InnerWires, ...)` yields the same nets as deleting all other gates: branches to the outside vanish together with their junction, separated parts become nets of their own. I/O names are not included.
- **Validation**: `ProjectSerializer.DeserializeFragment` (version, completeness, types, coordinate range), then `SchematicEditor.CheckFragment` builds the part on a page that is never shown, with empty ID pools, so all rules of the project file apply. Any failure leaves the project unchanged.
- **Adapting** (`PastePlan.Apply`, never changes existing gates):
  - IDs: checks all pools first and refuses the whole paste, naming required and free IDs. Gates get the lowest free ID; I/O gates keep their port if it is free. All free wanted ports are taken before others move to the lowest free port.
  - Signal sources keep their name unless the project already has a source with it, then `Licht (2)`, `Licht (3)`… New names also avoid existing targets without source and the other pasted sources. Targets follow their pasted source.
  - Targets without pasted source lose their name, except on the first paste of a cut into the same project if the source still exists there. `SchematicEditor._pendingCutId` remembers the cut; a successful paste and `LoadProject` clear it, a refused paste does not. Undoing the paste does not bring it back.
- **Position**: center of the pasted elements at the mouse, or in the middle of the view if the mouse is outside or the menu was used. The upper left gate snaps to the grid, everything else moves by the same distance; without gates, the upper left text or frame snaps.
- Afterwards `EditMode.Select` is active and the pasted part selected (`EditorPage.Insert`). Paste and cut are one undo step each. The status bar reports changed ports, renamed signals, targets without source and new feedback.

### Texts and Frames (`EditorPage.Annotations.cs`, `Views/Controls/AnnotationControl.cs`)
- Documentation only. `TextAnnotation` = multi-line text in one of four sizes, optionally bold, wrapped only at explicit line breaks. `FrameAnnotation` = rectangle with the corner radius of the gate bodies (checked by a test), optional title and one of five colors. All colors are in `Views/AnnotationBrushes.cs`.
- **No effect on the logic**: no `GateType`, no ID, unknown to `NetGraphManager`, the router and the compiler. A test compares the EEPROM image with and without them.
- **Model**: `TextDocument` and `FrameDocument` (`Models/Project/AnnotationDocuments.cs`) are used directly by the controls, there is no separate view model. `AnnotationRules` holds the limits (text 2000 characters, title 100, frame at least 40 units = 10 mm) for dialogs, resizing and loading; `Check` throws `InvalidDataException` for invalid files and clipboard contents.
- **Hit testing** is geometric (`AnnotationControl.IsHit`), the controls themselves are not hit-testable: a text is hit on its whole area, a frame **only at border and title**. So the selection rectangle, wiring and placing work inside a frame as on empty space. Precedence: gate, resize handle, junction, wire, text/frame, empty space.
- **Order** (`Panel.ZIndex`): frames, texts, gates, wires, frame handles.
- **Placing**: `EditMode.AddText` asks for the text on click and creates nothing without input; `EditMode.AddFrame` draws the frame by dragging and refuses one that is too small. Both tools stay active like placing gates. A text dragged from the palette opens its dialog only after the Windows drag has ended (`PlaceDroppedText`).
- **Properties**: double-click in every mode except `Remove`, in the shared `GateSettingsDialog` (`TextSettingsViewModel`, `FrameSettingsViewModel`).
- **Moving a frame** takes along everything completely inside it at the start of the movement, also if the frame is part of a larger selection (`GetMovedElements`). With `Alt` held at that moment only the selected elements move. Moving an element inside a frame never moves the frame. Deleting a frame keeps its content.
- **Resizing**: `FrameHandles` shows eight handles if exactly one frame is selected and nothing else; `FrameResizeSession` snaps the dragged edges to the grid and keeps the minimum size. The content does not change.
- One undo step per change; `Esc` during moving, resizing or drawing restores the state before it.

### Viewport (`Views/Controls/SchematicViewport.cs`)
- `Surface` (clipping `Border`, receives all mouse input and capture) -> `Canvas` (size 0, `RenderTransform` = zoom + offset) plus two own `ScrollBar`s. Always query positions relative to `Canvas`; they are drawing coordinates independent of zoom.
- Input: wheel = zoom at the cursor (10 %-800 %), `Shift`+wheel = vertical, second wheel (with or without `Shift`) or `Ctrl+Shift`+wheel = horizontal, holding the middle button = pan (also while click drawing a wire).
- `GridLayer` lies behind `Surface` and draws the background and the visible grid (see "Visible Grid"). `Surface` itself is transparent and only receives the mouse.
- Scroll range = content + current view + half a view of margin, so it is always possible to scroll on; it stays fixed while a thumb is dragged. Technical limit: +/-100 000 units. Call `InvalidateExtent()` after content changes (`EditorPage` does so on `GraphChanged`, the viewport itself on mouse up). `ViewChanged` fires on every zoom/scroll.

### Project Model (`SmaHo-C.Core/Models/Project/`)
- `ProjectDocument` = settings + I/O names + pages; `PageDocument` = title + gates + nets + frames + texts; a net = junctions + segments with their route. Plain classes without WPF, the exact content of a project file.
- **Export**: `SchematicEditor.ExportProject` -> `EditorPage.Export` -> `NetGraphManager.Export`. Ends running drags (`ClearTransientVisuals`). Routes are cleaned (base resolution, no redundant points except split points), so export -> load -> export is identical.
- **Load**: `SchematicEditor.LoadProject` builds new grid, ID pools, pages and tabs completely and swaps them in only if nothing failed; otherwise `InvalidDataException` and the current project stays. Checks: IDs per pool, I/O names (existing port, one name each, length), one source per signal, times, pin indexes, one net per pin, one output per net, connected nets. Route ends that no longer meet their pins are adjusted, empty routes are auto-routed.
- **References**: gates have a page-local `key`, independent of the controller ID (which the user can change for I/O gates). `pin` is the global anchor index (inputs, then outputs), so the anchor order of existing gate types is part of the file format.
- **File** (`ProjectSerializer`): indented JSON, enum names as text, routes as `"x,y x,y"`. Files with a higher `formatVersion` are refused. Saving writes `<file>.tmp` first, then replaces the target.
- **Gate settings**: `LogicGateBaseModel.WriteSettings` / `ReadSettings`, overridden by `DelayGateModel` and `SignalFlagModel`.
- **Format versions**: 1 = initial; 2 = signal flags (`signal`, gates without `id`). 3 = names of inputs/outputs (`ioNames`); 4 = split points of wires as points on a straight line; 5 = texts and frames (`texts`, `frames`). Older files are still read and saved as the current version.
- **Unsaved changes**: `SchematicEditor.IsModified` compares the current export with the last saved text; no dirty flags needed. File dialogs and prompts live in `MainWindow` and are replaceable for tests (`ChooseFileToOpen`, `ChooseFileToSave`, `Ask`, `Confirm`, `ShowError`).
- `ProjectSettings` currently holds only the grid step. New projects start with the user's defaults (`AppSettings.NewProject`, passed to `ProjectDocument.CreateEmpty`).

### Application and Project Settings (`Services/AppSettings.cs`, `AppSettingsStore.cs`, `Views/Dialogs/SettingsDialog`)
- **`AppSettings`** (immutable record, per user): `GridDisplay` (visible, dots/lines), `Backup` (see "Automatic Backups"), `GatePalette` and `Print` (changed by using the palette and the print dialog, not in the settings dialog; `AppSettingsViewModel.ToSettings` keeps them) and `NewProject`, a `ProjectSettings` with the defaults for new projects. **`ProjectSettings`** belongs to the project file. Never mix the two: application settings must not change the project or `IsModified`.
- **File**: `%APPDATA%\SmaHo-C IDE\settings.json`. `AppSettingsStore.Load` never throws for a missing or unusable file: missing file or values = defaults; unreadable file = all defaults; invalid grid step = only `NewProject` reset; invalid palette width = only `GatePalette` reset; invalid print scale = only `Print` reset; invalid backup interval = only `Backup` reset. In the cases with an existing file `isDamaged` is set, the status bar shows a warning, and the file stays as it is until the user changes a setting. A failed save shows a message; the settings then apply until the program ends.
- **Tests never touch the user's file**: only `App.OnStartup` uses `AppSettingsStore.UserFilePath`. `new MainWindow()` and `new SchematicEditor(tabs)` work with the defaults and without a file; tests pass a store with a temporary path. Keep it that way.
- **Dialog** (`Werkzeuge > Einstellungen...`): tabs `Programm` and `Aktuelles Projekt`. `SettingsDialogViewModel` holds copies; after OK `MainWindow.Settings_Click` calls `ApplyProjectSettings` and `ApplyAppSettings` and saves only if the application settings changed. `MainWindow.ShowSettingsDialog` is replaceable for tests.
- `ProjectSettingsViewModel` + `ProjectSettingsView` are used twice: for the open project and for the defaults.
- Project settings behave like the grid step always did: unsaved change, but no undo step. `Ansicht > Raster` changes the same value.
- Every running IDE reads the file only at startup; with several windows the last one to save wins. Saving the palette or the print options (`MainWindow.SaveUsageSettings`) replaces only that part in the current file, so it does not undo what another window saved in the dialog.
- **New application setting**: property with default in `AppSettings` (own nested record per topic), `AppSettingsViewModel` including `ToSettings`, a `GroupBox` in `AppSettingsView`, and validation in `AppSettingsStore.Load` if a value can be invalid. **New project setting**: `ProjectSettings`, `ProjectSettingsViewModel`, the view, and `SchematicEditor.ProjectSettings` / `ApplyProjectSettings` / `LoadProject` plus a higher `CurrentFormatVersion`.

### Recently Opened Projects (`Services/RecentProjectsStore.cs`, `Helper/ProjectLabels.cs`)
- `Datei > Zuletzt geöffnet`: at most 10 projects, newest first, file name as text and full path as tooltip, `Liste leeren` at the end. Equal file names get as many parent folders as needed to tell them apart (`ProjectLabels`). Without entries the submenu is disabled.
- **File**: `%APPDATA%\SmaHo-C IDE\recent.json`, deliberately not part of `settings.json`: the settings dialog saves all settings as the window knows them and would overwrite entries of other windows, and a damaged list cannot affect the settings. `Load` drops invalid entries (no full path, invalid characters, backups, duplicates); an unusable file is an empty list, but a locked one throws, so it is never overwritten.
- **Several windows**: every change re-reads the file while holding `recent.json.lock` (retried for about half a second). `MainWindow.UpdateRecentMenu` reads it whenever `Datei` or the submenu opens.
- **Filled** by a successful `OpenFile` and `SaveProjectAs` (which includes the first save), not by saving again. Backups are never added; a recovered project appears once it is saved. Paths are compared without case. Errors only appear in the status bar.
- **Opening** (`MainWindow.OpenRecentAsync`): the menu never accesses the projects. After the click the file is searched in the background; if that takes more than 200 ms, the window content is disabled so that the project cannot change meanwhile (closing the window still works and cancels), and after 5 s (`ProjectSearchTimeout`) the file counts as not reachable. Not found: the current project stays open and the window offers to remove the entry. Found: usual prompt for unsaved changes, then opening.
- **Tests never touch the user's list**: only `App.OnStartup` uses `RecentProjectsStore.UserFilePath`; `new MainWindow()` keeps no list.

### Automatic Backups (`Application/AutoBackup.cs`, `Services/BackupSession.cs`, `BackupFiles.cs`, `SessionMarker.cs`)
- **Files**: `Name.smaho` -> `Name.shc0` (newest) to `Name.shc9` (oldest) in the same folder, each a complete project file. Interval and on/off in `AppSettings.Backup` (default 5 minutes). Saving, discarding and closing never delete them.
- **`AutoBackup`** (one per window, created by `MainWindow`): a `DispatcherTimer` calls `BackUpNow`, which only takes `SchematicEditor.CaptureForBackup()` = the current entry of the undo history plus the project settings. That costs nothing on the UI thread and does not touch running actions; a drag in progress is simply not included yet. Serializing and all file access run one after the other in the background. Errors only appear in the status bar, and the next interval tries again. `Close()` waits for running file access.
- **`BackupFiles.Add`** writes nothing if the content equals the newest backup, or if it is this window's own unchanged state and still in the row (otherwise two windows with different states would take turns and push out the older backups). Order: write and flush `Name.shc.tmp`, then rename from the back to the front, then move the new file to `.shc0`. Rows are shifted only up to the first gap, so an interrupted run loses at most the oldest backup and a retry loses nothing more. "Newest" is therefore the lowest *existing* number. `Name.shc.lock` (deleted on close) keeps other windows out meanwhile.
- **User profile** (`BackupSession.UserFolder` = `%LOCALAPPDATA%\SmaHo-C IDE`): `Backups\<guid>\` holds the backups of projects without a file (never saved, or an opened backup), deleted after the first save or a deliberate discard. An unchanged new project is not backed up.
- **Opened backup** (`SchematicEditor.OpenBackup`, also through `OpenProject`): `ProjectPath` is null and `IsModified` true, so saving asks for the target and suggests `TargetPath`, the original project. Until then new backups go to the user profile. `SaveProject` refuses `.shc#` as target.
- **Crash detection**: every window keeps its `SessionMarker` (`Sessions\<guid>.json`: paths, name, folder names and a hash of the last unsaved state, no project data) open for writing. After a crash Windows releases the file but leaves it; no process IDs, because Windows reuses them. `UnsavedState` is null when everything is in the project file, so nothing is offered after saving or discarding.
- **Offer** (`MainWindow.OfferCrashedSessions`, called by `App.OnStartup`): newest first. *Yes* opens the backup, *No* drops the offer (and deletes backups in the user profile), *Cancel* asks again at the next start. Projects still open in another window, or on a drive that is not reachable, are skipped and keep their marker. The backup is found by its hash, because another window may have added newer ones. The old marker lives until the recovering window has written its own backup, so a second crash loses nothing.
- **Tests never touch the user profile**: only `App.OnStartup` uses `BackupSession.UserFolder`; `new MainWindow()` makes no backups. Tests pass a temporary folder and `runInBackground: false`, call `BackUpNow` instead of waiting, and simulate a crash with `BackupSession.Dispose()`, which only releases the files.

### Printing and PDF Export (`Printing/`, `ViewModels/PrintViewModel.cs`, `Views/Dialogs/PrintPreviewDialog`)
- `Datei > Drucken...` (`Ctrl+P`) and `Datei > Exportieren (PDF)...` open the same dialog with a different `PrintTarget`. Preview, printer and PDF use the same sheets (`SheetLayout`) and the same drawing of a sheet (`SheetRenderer`).
- **Source**: `SchematicEditor.CreatePrintSource()` describes the project like the schematic check, without side effects (refused while an operation is running). `PageRenderer` loads it into a second, never shown `SchematicEditor` on its own STA thread (`Helper/StaTask`) and returns frozen drawings per element. So selection, handles, previews and grid cannot get into the output, and the UI stays responsive (1000 gates: about 1.5 s for the preview, UI blocked for at most about 30 ms). `WireOrders` keep the crossing arcs on the same wires as on screen.
  - Consequence: everything used by page controls must be free of thread affinity, so **static brushes, pens and geometries must be frozen**.
  - Colors: the copy runs with default `AppSettings`; dark mode or user colors must not change that. Separate output colors could be passed in here.
- **`SheetFormat`**: A4 to A1, 10 mm margin, optional title block, all in mm. **`SheetLayout.Create`**: fit to one sheet (never above 1:1, denominator rounded up to the two decimals shown) or a fixed scale from `ScaleDenominators`; pages that do not fit are split without overlap, row by row, centered over all their sheets. Empty pages yield no sheet and do not count. More than `MaxSheetCount` = 500 sheets are refused. A split sheet contains only elements that touch it, otherwise the searchable text would be on every part.
- **`IPrintOutput`**: `WindowsPrintOutput` is created **only by `App.OnStartup`**, like the settings file. `new MainWindow()` cannot print; tests use `FakePrintOutput`. **Tests must never print**: only `PdfFilePrinter` may be called directly, because it always writes to a given file.
- **PDF** (`PdfFilePrinter`): the pages are written as XPS to a temporary folder and passed to "Microsoft Print to PDF" through `StartXpsPrintJob` (`XpsPrint.dll`), the way to name the output file without the driver asking for it. Vector graphics, searchable text, all four paper sizes. The finished file is copied next to the target and then replaces it in one step, so an existing file survives errors and cancelling. The printer is found by driver **and** port `PORTPROMPT:`, because printers redirected by remote desktop can have the same driver.
- **Printer**: paper size and orientation are merged into the user's print ticket; an unsupported paper size is refused with a message. Closing the dialog cancels the preview and a PDF export, but not a print job, which then reports its result in the status bar.
- **Options** are remembered as `AppSettings.Print` once an output was started; an invalid scale resets only this part.

### Page Names (`Views/Controls/PageTabHeader`)
- The header of every page tab is a `PageTabHeader`: double-click edits the name, `Enter` applies it, `Esc` cancels. Leaving the field (click elsewhere, other tab, saving) applies a valid name and discards an empty one. Names are trimmed; `Enter` on an empty name shows a warning and keeps the field open.
- Names are stored in `PageDocument.Title` and may occur several times, so never use them as an identifier. New pages get `ProjectDocument.GetNewPageTitle(page count)` (`Neue Zeichnung n`; projects from older versions keep their stored titles).
- `SchematicEditor` applies the name via `EditorPage.Rename` (one undo step). While `IsRenamingPage` is true, `MainWindow` leaves all keys except the file shortcuts to the text field. `ExportProject` finishes a running rename; `Undo`, `Redo` and `LoadProject` cancel it.

### Deleting Pages
- Context menu of the page tab (`PageTabHeader.DeleteRequested`) -> `SchematicEditor.PageDeletionRequested` -> `MainWindow.DeletePage`, which shows all prompts, then `SchematicEditor.DeletePage`. The menu is disabled while the name is being edited.
- The last page cannot be deleted (`IsLastPage`); the window offers a new empty project instead, including the usual prompt for unsaved changes.
- Refused while signals connect the page with **other** pages; `GetCrossPageConnections` lists the signals and pages. Signals used only within the page, targets without source and unnamed flags do not block it.
- A page with gates, texts or frames (`EditorPage.IsEmpty` is false) needs a confirmation that names its content. `DeletePage` itself never asks, but throws `InvalidOperationException` for the last page and for connected pages.
- One undo step: `DeletePage` restores the current history state without the page (`TryRestoreState`), which also rebuilds the ID pools and so frees the gate IDs. Undo creates the page anew, zoomed to fit.

### Reordering Pages (`Views/Controls/PageTabDrag.cs`)
- Dragging a page tab, or `Nach links` / `Nach rechts` in its context menu -> `SchematicEditor.MovePage(page, newIndex)`. The order is that of `ProjectDocument.Pages`; one undo step without new page snapshots. The moved page becomes active; undo and redo keep the page that is active at that moment.
- `PageTabDrag` only finds the gap under the mouse (also with several rows of tabs), draws the marker as an adorner and reports `Dropped`. Nothing is reordered before the button is released. No marker = releasing changes nothing (old position, or more than 30 units above or below the tabs). `Esc`, `Ctrl+Z`, `LoadProject` and a lost mouse capture cancel.
- `PageTabHeader.Pressed` starts it, never while the name is being edited. `+` has no `PageTabHeader`, so it cannot be dragged; a drop behind it lands before it.
- **Tabs are only rearranged by `ArrangeTabs`** (also for undo and deletion), which moves the other tabs around the selected one. Never take the selected tab out of the `TabControl`: it would lose the keyboard focus, WPF could pass it to `+`, and that creates a page.
- Page numbers: `RefreshStatsAndConnections` renews the directories and, via `SchematicCheckViewModel.UpdatePageLabels`, the pages named in the check result. References use `EditorPage.Id`, so jumps stay correct.

### Cross-Page Signals (`SignalFlagModel`, `SignalFlagViewModel`, `SignalDirectory`, `SignalFlagControl`)
- `GateType.SignalSource` ("Signal-Ausgang", one input pin) takes a signal, any number of `SignalTarget` ("Signal-Eingang", one output pin) on any page return it. They are linked **only by the signal name** (trimmed, case-insensitive); one source per name, enforced by the dialog and on load. Page titles are display only; at runtime a page is referenced by `EditorPage.Id`.
- Flags exist only in the IDE: `HasControllerId = false`, no ID pool, no `id` in the project file.
- `SignalDirectory` is a snapshot of all flags, rebuilt in `SchematicEditor.RefreshStatsAndConnections` (after every change, undo, load, page switch and page rename). `SignalFlagViewModel.Update` takes the counterparts from it. Never keep a directory or `SignalLocation` longer than that.
- **Dialog**: source = enter the name, target = choose from the named sources. Renaming a source also renames its targets on all pages (`SignalSourceSettingsViewModel.Apply`), as one undo step.
- **Warnings** (orange flag): target without source, flag without name. The status bar counts targets without source in the whole project ("Offene Signale"); deleting a source names the affected pages. Targets keep their name, so a new source with that name connects them again.
- **Jump**: the text below the flag shows the page(s) of the counterpart; clicking it in `EditMode.Select` selects the page, centers the flag (`SchematicViewport.CenterOnWhenShown`) and lets it blink. A source with several targets opens a menu.

### I/O Ports and Names (`IoPort`, `IoNameTable`, `IoGateModel`, `IoGateViewModel`, `IoPortDirectory`)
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

### Netlist and Validation (`SmaHo-C.Core/Compiler/`)
- First compiler stage, WPF-free, called by `EepromCompiler` (see below): `NetlistCompiler.Compile(ProjectDocument)` -> `NetlistResult(Netlist?, Messages)`. The netlist is null as soon as there is an error.
- **`Netlist`**: one `NetlistSource` for **every** output of every placed gate, with all its sinks (none = not connected), sorted by type, ID and pin. `NetlistPin` = gate type + ID + pin; `Pin` is the firmware pin for sinks and the output index for sources (`Mds`: 0–2), **not** the global anchor index of the project file. Contains no signal flags, delay times or port names.
- **`CompilerMessage`**: severity, `MessageCode` (for code and tests, independent of the wording), German text and `Locations` (page index + gate key; key is null if no gate is involved). `Location` is the first one, the jump target, or null for names of ports without a placed gate (`EepromCompiler` only); a loop or duplicate lists all gates involved. Errors come first. Both parts refer to the compiled `ProjectDocument` and are invalid after the next change, because keys are renumbered on every export.
- **Steps**: `SchematicReader` checks types, IDs (`Models/GatePool.cs`), times and references and joins everything electrically connected into `SchematicNet`s, independent of how the file divides the nets: two nets at one pin are one net. `NetlistCompiler` then checks drivers, signals, loops and open connections and follows the flags from every output to its sinks.
- **Loops**: `LoopFinder` groups gates that reach each other, over all pages. Gates with `IsSequentialType` are left out of the graph, flags stay in it: a group of flags only is a `SignalLoop`, otherwise a `CombinationalLoop` naming the gates without the flags. Loops sharing a gate give one message.
- **No follow-up messages**: broken references mark the net (`IsIncomplete`) or gate (`HasUncertainWiring`), and checks that depend on it are skipped.
- **Warnings**: an output counts as used only if it reaches a gate input, so a signal source without targets does not count. A gate with several outputs is reported only if none is used. An input counts as connected if a wire is attached; if that wire carries no signal, the net or the signal source is reported instead, chained sources each on their own.
- New message: add a `MessageCode` in the block of its severity and a test in `NetlistCompilerTests` or `EepromCompilerTests`.

### EEPROM Image (`SmaHo-C.Core/Compiler/EepromCompiler.cs`, `EepromLayout.cs`)
- Second compiler stage and the entry point for callers: `EepromCompiler.Compile(ProjectDocument)` -> `EepromResult(Image?, Messages, Usage)`. Runs `NetlistCompiler` itself; `Messages` contains those of both stages. `Image` is the whole EEPROM (65536 bytes, unused = `0xFF`), null as soon as there is an error.
- **`EepromLayout`**: memory map and `gateInputId` scheme for firmware >= 2.2. Start addresses and gate numbers are derived from the pool sizes (`GatePool`, `IoPort`) as in the firmware's `logicgateconfig.h`; the tests contain the documented addresses as plain numbers.
- **List gates**: a source with 2–16 sinks gets one list, more are chained (15 sinks + reference to the next list). Lists are numbered in netlist order. More than 45 lists is `TooManyLists`, naming all branching sources.
- **`TooManyEvents`** (warning): a source puts more than `MaxEventsAtOnce` = 100 entries into the firmware queue (127 usable) through its lists, chain references included, so from 95 sinks on. Only direct sinks count, not what the triggered gates send on.
- **Gate settings** are written through the models (`FirmwareTypeCode`, `ReadSettings`), so defaults and the unused second time (0) follow the same rules as in the editor.
- **Names**: UTF-8 padded with `0x00`, also for ports without a gate; unnamed ports stay `0xFF`. Virtual inputs/outputs have their own areas at `0xA000` / `0xB000`, physical ones at `0xC000` / `0xE000`. `IoNameTable.Check` holds the rules for loading and compiling.

- **`Usage`** (`ResourceUsage`): used/available for every `ControllerResource`, also when there are errors. Gates and ports are counted from the document, lists by the compiler. `Used` of the lists is null as soon as `NetlistCompiler` reports an error (no netlist); with `TooManyLists` or `InvalidIoName` it is known and may exceed `Available`.

### Checking the Schematic (`SchematicCheckViewModel`, `Views/Controls/CheckResultPanel`)
- `SchematicEditor.CheckSchematic()` (menu `Werkzeuge > Schaltplan prüfen`, `F7`) compiles the current state and fills `SchematicEditor.Check`, shown by the collapsible panel above the status bar. Works without a controller; the image is dropped.
- **No side effects**: uses `EditorPage.Describe` instead of `ExportProject`, so running drags, click drawing and renaming a page continue. No undo step, no change of `IsModified`.
- Changes to texts and frames also mark the result as outdated, although they cannot affect it (like renaming a page).
- **Locations** are translated once, right after compiling, into `CheckLocation` (page ID + gate view model), because gate keys are renumbered on every export. `Describe(out gates)` returns the gates matching the keys. Gate labels keep the checked state; page numbers and names follow later changes (`UpdatePageLabels`).
- **Jump**: `JumpToLocation` shares `TryShow` with the signal flags. It does nothing except show a warning if the page is gone or no longer contains exactly this gate object (deleted, or page rebuilt by undo). Double-click or Enter on a message (`JumpToNextLocation`) cycles through its locations; each location is also a link of its own.
- **Outdated**: `MarkOutdated` is called for every recorded change (`RecordState`) and every restored state (`TryRestoreState`, also for a cancelled drag, which replaces the gate objects). The list stays, dimmed and with a notice, until the next check; undoing the change does not make it valid again. `LoadProject` clears it.

### Undo / Redo (`Application/UndoHistory.cs`)
- Snapshots instead of commands: each history entry is a `ProjectSnapshot`: all pages as `PageSnapshot(PageId, JSON, WireOrder)` plus the project-wide I/O names; unchanged pages share the same object. Max. 100 steps, in memory only, never part of the project file. Kept on save, reset by `LoadProject`. Also the source of the automatic backups, so a change without an undo step would be missing there (the grid step is added separately). `WireOrder` is the age of the wires for the crossing arcs, the only page content in the history that is not in the project file.
- **Recording**: `EditorPage.ChangeCompleted(description)` after every finished change -> `SchematicEditor.RecordPageChange` serializes that page and all pages with signal flags or I/O gates, because renaming a signal or swapping ports changes several pages in one step (`EditorPage.Describe`, which does not touch previews or running actions). Identical states are ignored. New pages are recorded in `AddPage`, deleted ones in `DeletePage`, a new order in `MovePage`.
- **Restoring**: `SchematicEditor.TryRestoreState` builds only the differing pages anew (new `EditorPage` + viewport, same `Id`, tab, zoom and position), rebuilds the ID pools for the whole project and swaps everything in only if nothing failed. It then shows a changed page; if only an I/O name differs, that is the page with the gate on this port. References to `EditorPage`, gates or nets are therefore invalid after an undo.
- **Running actions**: `Ctrl+Z`, `Ctrl+Y`, `Esc` and right click only cancel a running action; a started drag is reverted via `EditorPage.RevertRequested`. If a drag is interrupted otherwise (save, mode change, lost mouse capture), the reached position stays and becomes a step.
- The grid step is a working setting and not part of the history.

### Drawing Grid (`Helper/DrawingGrid.cs`)
- One instance per project, owned by `SchematicEditor`, passed to every `EditorPage` (`EditState.Grid`), `NetGraphManager`, net and segment. The step is stored in `ProjectSettings`, which also defines the default (`DefaultGridStepMillimeters`).
- Scale: 4 units = 1 mm. Base resolution `Resolution` = 0.1 unit (0.025 mm, about 0.001 inch); working grid `Step` is a multiple of it. `OrthogonalRouter.Epsilon` is half the base resolution.
- Changing the grid never moves anything. Elements snap to the absolute grid only when they are dragged by at least 4 screen px (a plain click changes nothing).
- Gate geometry: the origin snaps; all pins must lie on multiples of 20 units (5 mm) relative to it (x = 0 / 80, y = 20/40/60/80). Signal flags are wider (x = 0 / 100; 120 in older versions, wires of old files are fitted to the pin when loading). **Keep the multiples of 20 for new gate controls**, so pins are on every grid up to 5 mm.
- The grid gives way where it would block a connection: pins are always hit exactly; `Snap(value, guides, tolerance)` prefers a guide axis (pin, neighbour leg, last wire point) if it is closer than the grid point or if the grid is much finer than the snap range; `Midpoint` falls back to the base resolution if there is no grid point between two ends.

### Visible Grid (`Views/Controls/GridLayer.cs`, `Helper/GridSpacing.cs`)
- Display only: not hit-testable, not part of the `Canvas` (so it does not affect the scroll range or `Alles anzeigen`), not in the project file. Shows the working grid from the drawing origin, also at negative coordinates.
- `GridSpacing.GetInterval` picks every 1st, 2nd, 5th, 10th, 20th… grid line, so that at least 8 screen units lie between them. The default grid is complete from 80 % zoom upwards.
- Draws only the visible part in screen coordinates on every view change, so the effort does not depend on the size of the schematic. Each row of dots is one dashed line: single shapes would be tens of thousands, and a tiled brush was blurred and about three times slower in software rendering.
- `SchematicEditor` passes step and display settings to every viewport (`SetGrid`): in `CreatePage` and, for changes, in `UpdateVisibleGrid`.

### Gates (`Models/`, `ViewModels/`, `Views/Controls/`, `Helper/`)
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
  | `LogicAndGateControl` / `LogicOrGateControl` (file `LogicOrGate.xaml`) | 4/1 | `B{Id}` | symbol `&` / `≥1` |
  | `LogicNandGateControl` / `LogicNorGateControl` | 4/1 | `B{Id}` | `&` / `≥1` + negation circle |
  | `LogicXorGateControl` / `LogicNotGateControl` | 2/1, 1/1 | `B{Id}` | `=1` / `1` + negation circle |
  | `RsFlipFlopGateControl` / `TFlipFlopGateControl` | 2/1, 1/1 | `B{Id}` | signal curves next to their pins |
  | `DelayGateControl` (all 7 `Delay*` types) | 1 or 2 (`HasResetInput`) / 1 | `D{Id}` | timing diagram + `TimeText` |
  | `MdsGateControl` | 3/3 | `M{Id}` | changeover switch |
  | `SignalFlagControl` (both flag types, `100x54`) | 1/0, 0/1 | page(s) of the counterpart | signal name |
- **Gate Symbols (`Views/Symbols/`)**: `GateSymbols.xaml` holds one `Drawing` per `GateType` (key = enum value), loaded once, frozen and shared by all gates; the element `GateSymbol` (`Type`) draws it. Signal flags have no entry, their outline is the symbol.
  - Coordinates are those of the gate control. **Never scale a symbol on the drawing area** (only `GateTypeIcon` shrinks them for the palette), change its coordinates instead: all symbols use only `LinePen` / `DashedPen`, whose thickness is defined once as `LineThickness`. Checked by `GateSymbolTests`.
  - Delays: trigger on top, output below, dashed = start of the time. The MDS symbol shows the behaviour of firmware 2.2 (`Out` = 1 in ON, 0 in OFF).
- **I/O names on the gate (`Views/Symbols/IoNameLabel.cs`)**: wraps only between words; if the longest word is too wide, the font shrinks from 10 to 8, then the word ends with "…". The side margin is given up only if that saves a word from being cut (`Drainagepumpe`: 71 units at size 10, 57 at size 8, label width 57).
- **Models**: `StandardGateModel` (8 types) and `DelayGateModel` (7 types) carry `FirmwareTypeCode`; `DelayGateModel.HasResetInput` / `UsesTime2` describe the reset pin and the second time. `LogicGateBaseModel.IsSequential` marks gates that break feedback cycles; the rule itself is only in the static `IsSequentialType(type)`, which the compiler uses too.
- **Pin Table (`Models/GatePinLayout.cs`)**: `GatePinLayout.Get(type)` returns the names and number of inputs and outputs of every gate type, in firmware pin order (index of an input = pin number in the EEPROM). WPF-free, meant for the compiler. The controls still declare their anchors themselves; `GatePinLayoutTests` in `SmaHo-C IDE.Tests` compares count, order and pin labels with the table. A new gate type needs an entry there.
- **Creation (`Helper/GateFactory.cs`)**: `CreateGate(GateType)` reserves an ID and returns `(Model, Control)`; an exhausted pool throws `InvalidOperationException`, shown as an error in the status bar by `SchematicEditor`. `FreeId` releases the ID on deletion. `CreatePreview(GateType)` returns a control with `LogicGateBaseModel.PlaceholderId` and reserves nothing.
- **Helpers**: `GateTypeInfo.GetDisplayName` / `GetToolTip` (German display names and explanations), `TimeFormat` (100-ms units <-> text, accepts comma or dot).
- **ID Pools (`Helper/IdManager.cs`)**:
  - One array of used IDs per `Models/GatePool.cs`, which defines the pools and their sizes (inputs/outputs 256, virtual 128, standard gates 1000, delays 45, MDS 30).
  - Supports reserving next free (`id < 0`) or specific (`id >= 0`, for project loading).

### Gate Settings Dialogs (`ViewModels/Settings/`, `Views/Dialogs/`)
1. Double-click in every mode except `Remove` -> `LogicGateBaseControl.SettingsRequested` (only if `ViewModel.HasSettings`).
2. `EditorPage.GateSettingsHandler` creates the settings VM and calls `GateSettingsDialog.ShowFor(settings, owner)`.
3. `CreateSettingsViewModel()` returns a `GateSettingsViewModelBase` holding an editable copy of the model values; a `DataTemplate` in `GateSettingsDialog.xaml` selects the view.
4. OK runs `Validate()`; an error text keeps the dialog open. When valid, `EditorPage.ApplyGateSettings` calls `Apply()` (writes to the model) and then `NotifySettingsApplied()` (refreshes the gate's display). Cancel discards the copy.

Gates with settings: `DelayGateViewModel` (`DelayGateSettingsViewModel` + `DelayGateSettingsView`: Time 1 / Time 2 in seconds, 0–5400 s, 0.1 s resolution) and `SignalFlagViewModel` (`SignalSource…` / `SignalTargetSettingsViewModel` + views) and all `IoGateViewModel`s (`IoGateSettingsViewModel` + `IoGateSettingsView`). Texts and frames use the same dialog, but open it through `AnnotationControl.CreateSettingsViewModel` and `EditorPage.ApplyAnnotationSettings`.

---

## 2. `SmaHo-C Debugger` & MCU Wire Protocol

Located in `SmaHo-C Debugger/`. Functional WPF TCP client (default `10.0.10.145:8234`) useful as the reference for future IDE <-> MCU communication. The authoritative protocol description is `../SmahoC-Firmware/docs/uart-protokoll.md` (firmware repo); it describes the UART side, the Debugger sends the same packets over TCP.

### Frame Format (`Packet.cs`, `MainWindow.xaml.cs`)
```
[0x5A Sync] [Length = 1 + Payload.Length] [Command (1 byte)] [Payload (N bytes)]
```
- The firmware accepts `1 <= Length <= 149`; the Debugger's receive check still allows 150. There is no packet checksum and no escaping.
- **CRC-8** (`crc8()` in `SmaHo-C Debugger/MainWindow.xaml.cs`): Reflected polynomial `0x8C` (LSB-first, init `0x00`). For `WRITE_EE`, `payload[0x82] = crc8(payload, offset: 2, len: 0x80)` (2-byte page/block ID + 128 data bytes + 1 CRC byte).

### Known Commands (`ShcCommand.cs`)
| Hex | Name | Notes |
|---|---|---|
| `0xFF` | `ST` | Status, 1 byte: `G` ok, `F` expander failure, `I` invalid command, `M` missing data, `P` invalid parameter/CRC, `R` controller was reset |
| `0xFE` | `INFO` | ASCII text message |
| `0x01` | `PING` | Returns `ST+OK` |
| `0x02` / `0xA2` / `0xB2` | `OUT` / `OUT_CHG` / `VOUT_CHG` | `(portnum, state)` |
| `0x03` | `IN_CHG` | Input change |
| `0x04` / `0xA4` / `0xB4` | `STATE_REQ` / `MCP_STATE_RES` / `VIO_STATE_RES` | Port/expander state |
| `0x05` / `0xA5` | `INFO_REQ` / `INFO_RES` | Device info |
| `0x06` / `0xA6` / `0xB6` | `CFG_RNAME` / `CFG_ANAME` / `CFG_WNAME` | I/O pin names `(flag i/o, num, ...)`; **not implemented in the firmware**, access names via the EEPROM pages instead |
| `0x0D` | `VINP_SET` | Virtual input trigger `(index, state)` |
| `0x0E` | `LED_CTR` | LED control `(index, state)` |
| `0xCC` | `ENTER_CFG` | Enter programming mode; the logic keeps running, but only `PING`, `READ_EE`, `WRITE_EE`, `CFG_COMMIT` are accepted |
| `0x0A` / `0xAA` / `0xBA` | `READ_EE` / `DATA_EE` / `WRITE_EE` | EEPROM 128-byte page read/write + 2-byte page number (big endian, 0–511) + CRC; `WRITE_EE` only in programming mode, answered with a `DATA_EE` echo |
| `0x0F` | `CFG_COMMIT` | Leave programming mode; re-initializes the logic if pages were written |
