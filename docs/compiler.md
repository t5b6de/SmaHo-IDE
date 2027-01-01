# Compiler and Schematic Check

Paths are relative to `SmaHo-C IDE/`, except `Models/` and `Compiler/`, which lie in the WPF-free library `SmaHo-C.Core/`.

## Netlist and Validation (`SmaHo-C.Core/Compiler/`)
- First compiler stage, WPF-free, called by `EepromCompiler` (see below): `NetlistCompiler.Compile(ProjectDocument)` -> `NetlistResult(Netlist?, Messages)`. The netlist is null as soon as there is an error.
- **`Netlist`**: one `NetlistSource` for **every** output of every placed gate, with all its sinks (none = not connected), sorted by type, ID and pin. `NetlistPin` = gate type + ID + pin; `Pin` is the firmware pin for sinks and the output index for sources (`Mds`: 0–2), **not** the global anchor index of the project file. Contains no signal flags, delay times or port names.
- **`CompilerMessage`**: severity, `MessageCode` (for code and tests, independent of the wording), German text and `Locations` (page index + gate key; key is null if no gate is involved). `Location` is the first one, the jump target, or null for names of ports without a placed gate (`EepromCompiler` only); a loop or duplicate lists all gates involved. Errors come first. Both parts refer to the compiled `ProjectDocument` and are invalid after the next change, because keys are renumbered on every export.
- **Steps**: `SchematicReader` checks types, IDs (`Models/GatePool.cs`), times and references and joins everything electrically connected into `SchematicNet`s, independent of how the file divides the nets: two nets at one pin are one net. `NetlistCompiler` then checks drivers, signals, loops and open connections and follows the flags from every output to its sinks.
- **Loops**: `LoopFinder` groups gates that reach each other, over all pages. Gates with `IsSequentialType` are left out of the graph, flags stay in it: a group of flags only is a `SignalLoop`, otherwise a `CombinationalLoop` naming the gates without the flags. Loops sharing a gate give one message.
- **No follow-up messages**: broken references mark the net (`IsIncomplete`) or gate (`HasUncertainWiring`), and checks that depend on it are skipped.
- **Warnings**: an output counts as used only if it reaches a gate input, so a signal source without targets does not count. A gate with several outputs is reported only if none is used. An input counts as connected if a wire is attached; if that wire carries no signal, the net or the signal source is reported instead, chained sources each on their own. An LED with a wired mode pin but an open Enable pin gets its own warning (`LedWithoutEnable`), because it can never light up.
- New message: add a `MessageCode` in the block of its severity and a test in `NetlistCompilerTests` or `EepromCompilerTests`.

## EEPROM Image (`SmaHo-C.Core/Compiler/EepromCompiler.cs`, `EepromLayout.cs`)
- Second compiler stage and the entry point for callers: `EepromCompiler.Compile(ProjectDocument)` -> `EepromResult(Image?, Messages, Usage)`. Runs `NetlistCompiler` itself; `Messages` contains those of both stages. `Image` is the whole EEPROM (65536 bytes, unused = `0xFF`), null as soon as there is an error.
- **`EepromLayout`**: memory map and `gateInputId` scheme of format 2.3. Start addresses and gate numbers are derived from the pool sizes (`GatePool`, `IoPort`) as in the firmware's `logicgateconfig.h`; the tests contain the documented addresses as plain numbers.
- **List gates**: a source with 2–16 sinks gets one list, more are chained (15 sinks + reference to the next list). Lists are numbered in netlist order. More than 45 lists is `TooManyLists`, naming all branching sources.
- **`TooManyEvents`** (warning): a source puts more than `MaxEventsAtOnce` = 100 entries into the firmware queue (127 usable) through its lists, chain references included, so from 95 sinks on. Only direct sinks count, not what the triggered gates send on.
- **Gate settings** are written through the models (`FirmwareTypeCode`, `ReadSettings`), so defaults and the unused second time (0) follow the same rules as in the editor.
- Field offsets inside the structs are constants in `EepromLayout`, shared with the decoder.
- **Names**: UTF-8 padded with `0x00`, also for ports without a gate; unnamed ports stay `0xFF`. Virtual inputs/outputs have their own areas at `0xA000` / `0xB000`, physical ones at `0xC000` / `0xE000`; Q252–Q255 are at `0x9F80` because the format page took their place. `IoNameTable.Check` holds the rules for loading and compiling.

- **User LEDs** exist only as target IDs, `0xF400 + 4 * LED + pin` with pin 0 or 1; they occupy no memory and the memory map is unchanged. The decoder rejects pins 2 and 3 and everything from `0xF440` to `0xF7FF`.
- **`Usage`** (`ResourceUsage`): used/available for every `ControllerResource`, also when there are errors. Gates and ports are counted from the document, lists by the compiler. `Used` of the lists is null as soon as `NetlistCompiler` reports an error (no netlist); with `TooManyLists` or `InvalidIoName` it is known and may exceed `Available`.

## Format Page (`SmaHo-C.Core/Compiler/EepromFormat.cs`)
- The last page (511, `0xFF80`) holds the version of the memory format (2.3), 124 reserved bytes and a CRC-16 over the first 126 bytes, **little endian** (big endian in packets). Every compiled image has it. Without a valid page of exactly its own version the firmware runs with empty logic.
- **The format version is not the firmware version**, even while both are 2.3: `EepromFormat.Current` / `Legacy` versus `ControllerInfo.MinFirmware` and `EepromLayout.MinFirmwareVersion`. Early states of 2.3 report the same firmware number, run the logic but do not know the page.
- `EepromFormat.Read` sorts an image into `Valid`, `UnknownVersion`, `Empty`, `Missing` (blank page with content: format 2.2 **or an interrupted upload**), `LegacyNames` (names of Q252–Q255 from format 2.2) and `Damaged`. The check for names is strict on purpose, so that the remains of a format page never become names.
- `Upgrade` returns a copy in the current format. Only `Empty` may be upgraded without asking the user. Names already at `0x9F80` stay if there are none at the old address.
- `KeepReserved` takes over the reserved bytes of the controller, which may hold settings of newer firmware.
- The CRC-16 exists here and in `SmaHo-C.Protocol`, because the libraries must not know each other; `ControllerReadTests` compares them.

## Decoding an Image (`SmaHo-C.Core/Compiler/EepromDecoder.cs`)
- `EepromDecoder.Decode(byte[])` -> `EepromDecodeResult(Project?, Netlist?, Messages)`, the reverse of `EepromCompiler`; both results are null as soon as there is an error.
- **Format first**: everything except `Valid` and `Empty` is refused with the single error `InvalidFormat`. Callers ask the user and pass the result of `EepromFormat.Upgrade`.
- **`Project`**: one page with all gates at the origin and one net per source, with a segment without points from the output to each input. It can be compiled again at once and gives the same image, but still needs a layout ("Automatic Layout"). **`Netlist`** is the same graph, in the form of `NetlistCompiler`, as input for the layout.
- **Any content is allowed.** The format page protects only itself, so types, times, targets, pins and drivers are all checked and errors refuse the image. Follow-up messages of an invalid gate are left out, and more than 20 messages of one kind are cut short.
- **Lists** are followed with a set of visited lists per source: loops end, and lists that point to the same next list many times do not multiply the paths. A loop is an error even if no source leads to it.
- **Accepted silently**, because the firmware ignores it too: the pin of a list target, list entries without a target, the same input twice from one source, an unused second time up to the limit, anything in the free area.
- **Warnings** (the part is dropped): data in an entry marked as empty, a list without a source, an unreadable port name.
- Combinational loops are decoded without a message; the schematic check reports them afterwards, where the user can see and fix them.
- Unconnected inputs, outputs, LEDs and MDS are lost, since only standard gates and delays have a type field. Names of ports are kept anyway.

## Automatic Layout (`SmaHo-C.Core/Layout/AutoLayout.cs`)
- `AutoLayout.Arrange(project, netlist)` turns the result of the decoder into a complete project with positions, pages, routes and junctions. The input stays unchanged. The result depends only on the content, not on the order of gates or nets.
- **Pages**: electrically connected gates stay together. Small circuits are stacked below each other, ordered by their lowest input (circuits without an input last); next to a full stack the next one starts, until the A3 sheet (`SheetWidth` × `SheetHeight`) is full. A circuit larger than the sheet gets its own page, and the page begun before it is filled further.
- **One circuit** (`CircuitLayout`, layered drawing after Sugiyama): columns (`ColumnAssignment`: longest path, inputs in the first and outputs in the last column, feedback found by depth-first search) -> order inside the columns (`CrossingReduction`) -> heights (`HeightAssignment`) -> vertical wire pieces in the channels between the columns (`ChannelRouter`) -> routes and junctions (`WireBuilder`). Wires across several columns pass through reserved gaps (nodes without a gate), feedback runs back below the gates.
- **Several candidates**: crossings can only be estimated before heights and tracks are known. `CrossingReduction` therefore returns several orders, and `CircuitLayout` keeps the one with the lowest cost of the finished wires. Choosing by the estimate alone tangled small circuits with two feedbacks.
- **Large nets** count less when aligning rows (weight divided by the number of branches), otherwise a single "all off" input pulls all rooms of a house together.
- **Large circuits**: long chains wrap into rows, very high columns are split, and fewer candidates are tried (`MediumGraph`, `LargeGraph`). A full image takes about a second.
- **Sizes**: `GateGeometry` repeats the size and the pins of the gate controls, `AutoLayout` the size of the sheet, because `Core` cannot reference the IDE. `GatePinLayoutTests` and `AutoLayoutLoadTests` compare them.
- **`DrawingAssert`** (tests) defines what counts as readable: nothing overlaps, wires touch gates only at pins, different nets only cross in the middle of straight pieces, every junction has at least three wires. Use it for every change of the layout, together with a look at rendered circuits: it does not notice detours or needless crossings.

## Importing an Image (`MainWindow.ImportImageAsync`, `SchematicEditor.OpenImported`)
- `Datei > Importieren (EEPROM-Abbild)...`: prompt for unsaved changes, file, then reading, decoding and layout in the background. The window is locked meanwhile (`RunLockedAsync`, shared with the search for recent projects) so that the current project cannot change; closing the window cancels. Everything after choosing the file is `OpenImageAsync`, shared with reading the controller ([debugger-protocol.md](debugger-protocol.md)).
- **Format**: without a valid format page a question follows after loading, then the image is read as format 2.2 and the final notice says so. An unknown version is refused.
- The pages can only be built on the UI thread, which takes seconds for a full image. Status bar and wait cursor are drawn before that.
- **Result**: an unsaved project named after the file, with the user's defaults for new projects. `ProjectPath` and `TargetPath` stay null, so saving asks for a name; `SaveProject` refuses `.bin`. The image does not appear under `Zuletzt geöffnet`.
- **Messages**: errors leave the current project untouched. Warnings are part of the notice that always follows and names what an image does not contain. They are not put into the check panel, because they concern the file and not the schematic.

## Exporting the Image (`MainWindow.ExportImage`, `Compiler/EepromFile.cs`)
- `Datei > Exportieren (EEPROM-Abbild)...`: `SchematicEditor.CompileImage()` compiles the current state like the check and shows the messages in the same panel, which only opens by itself if there are any. Errors end the export there; otherwise one prompt (`Confirm`) names the number of warnings and the required firmware.
- The file is exactly the 65536 bytes of the EEPROM, including the format page. Older firmware does not check it, hence the notice on every export. The project is not embedded and the free area stays `0xFF` (roadmap §4).
- `EepromFile.Save` writes next to the target first and then replaces it, so a failure keeps the existing file. Targets with the extension of a project or backup are refused.

## Checking the Schematic (`SchematicCheckViewModel`, `Views/Controls/CheckResultPanel`)
- `SchematicEditor.CheckSchematic()` (menu `Werkzeuge > Schaltplan prüfen`, `F7`) compiles the current state and fills `SchematicEditor.Check`, shown by the collapsible panel above the status bar. Works without a controller; the image is dropped. The export of the image shares this path and result.
- **No side effects**: uses `EditorPage.Describe` instead of `ExportProject`, so running drags, click drawing and renaming a page continue. No undo step, no change of `IsModified`.
- Changes to texts and frames also mark the result as outdated, although they cannot affect it (like renaming a page).
- **Locations** are translated once, right after compiling, into `CheckLocation` (page ID + gate view model), because gate keys are renumbered on every export. `Describe(out gates)` returns the gates matching the keys. Gate labels keep the checked state; page numbers and names follow later changes (`UpdatePageLabels`).
- **Jump**: `JumpToLocation` shares `TryShow` with the signal flags. It does nothing except show a warning if the page is gone or no longer contains exactly this gate object (deleted, or page rebuilt by undo). Double-click or Enter on a message (`JumpToNextLocation`) cycles through its locations; each location is also a link of its own.
- **Outdated**: `MarkOutdated` is called for every recorded change (`RecordState`) and every restored state (`TryRestoreState`, also for a cancelled drag, which replaces the gate objects). The list stays, dimmed and with a notice, until the next check; undoing the change does not make it valid again. `LoadProject` clears it.
