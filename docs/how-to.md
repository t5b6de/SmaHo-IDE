# How to Extend

Step-by-step lists of all places that belong to a typical extension. Paths are relative to `SmaHo-C IDE/`, except `Models/` and `Compiler/`, which lie in `SmaHo-C.Core/`.

## New Gate Type
The behaviour, pins and type code come from the firmware (`../SmahoC-Firmware/docs/logikprozessor.md`, `eeprom-speicherlayout.md`), never from the IDE.
1. `Models/GateType.cs`: enum value. Raise `ProjectDocument.CurrentFormatVersion`, because older versions cannot read it.
2. Model: `StandardGateModel` or `DelayGateModel` (`FirmwareTypeCode`, `IsStandardType` / `IsDelayType`) or a class of its own. If it stores a state: `LogicGateBaseModel.IsSequentialType`.
3. `Models/GatePinLayout.cs`: pin names in firmware order. `Models/GatePool.cs`: which ID pool. A port whose number the user chooses belongs into `Models/IoPort.cs` instead (see [gates.md](gates.md), "User LEDs").
4. Only with a pool or EEPROM structure of its own: `Compiler/EepromLayout.cs`, `EepromCompiler.cs`, `ResourceUsage.cs`, and the resource name in `ViewModels/SchematicCheckViewModel.cs`.
5. `Helper/GateFactory.cs`: view model **and** control (two `switch` blocks).
6. Control in `Views/Controls/`: 80x103, pins on multiples of 20 units, anchors in the order of the pin table. Colors: `SchemeColors.Gate*`; texts inside the body need `GateText`, texts below it inherit `GateLabel`.
7. `Views/Symbols/GateSymbols.xaml`: symbol with `LinePen` / `DashedPen`, key = enum value.
8. `Helper/GateTypeInfo.cs` (display name, tooltip) and `Helper/GatePalette.cs` (group).
9. Parameters: see "New Property of a Gate".
10. Tests: `GatePinLayoutTests`, `GateSymbolTests` and `GatePaletteTests` find missing entries; add the EEPROM bytes to `EepromCompilerTests` as plain numbers from the firmware docs.

See [gates.md](gates.md), "Gates".

## New Property of a Gate
1. Model property, `WriteSettings` / `ReadSettings`, field in `GateDocument` (see "New Property in the Project File").
2. Settings view model (`Validate()` + `Apply()`) in `ViewModels/Settings/`, view in `Views/Dialogs/`, `DataTemplate` in `GateSettingsDialog.xaml`.
3. Override `HasSettings` and `CreateSettingsViewModel()` in the gate's view model.
4. If the controller needs it: `EepromCompiler`.

See [gates.md](gates.md), "Gate Settings Dialogs".

## New Property in the Project File
1. Property in `Models/Project/ProjectDocument.cs` with a default that fits older files. Raise `CurrentFormatVersion` and add the version to the comment there and to the list in [project-and-settings.md](project-and-settings.md), "Project Model".
2. Export and import: content of a page in `EditorPage` (`Describe`, `Export`, loading), project-wide data in `SchematicEditor` (`ExportProject`, `LoadProject`). Reject invalid values with `InvalidDataException`.
3. Undo: page content is included automatically if the change raises `ChangeCompleted`; project-wide data needs a place in `ProjectSnapshot`.
4. Copy/paste uses the same `PageDocument`: check `ProjectSerializer.DeserializeFragment` and `Application/PastePlan.cs`.
5. Tests: `ProjectFileTests` (round trip, older version, invalid value), `UndoRedoTests`, `CopyPasteTests`.

## New Tool (`EditMode`)
1. `Services/EditMode.cs`, button in `MainWindow.xaml`, drawn icon in `Views/Controls/Icons/` with the `SchemeColors.Icon*` colors.
2. Status bar text in `SchematicEditor` (search for `EditMode.SplitWire =>`).
3. `Application/EditorPage.cs`: mouse down, hover, right click, and hiding the preview when the tool ends. Search for `EditMode.SplitWire` to find all places.
4. Behaviour of gates under the mouse: `Views/Controls/LogicGateBaseControl.cs`.
5. `Esc` cancels a running action first and ends the tool only then. One undo step per action.
6. Help (`Views/Dialogs/HelpWindow.xaml`) and tooltip.

See [editor.md](editor.md), "Application Layer".

## New Menu Entry or Shortcut
1. `MainWindow.xaml` (`Click`, `InputGestureText`) and `MainWindow.HandleShortcut`. A focused text field must keep its keys.
2. Dialogs and prompts through the replaceable calls of `MainWindow` (`Ask`, `Confirm`, `ShowError`...), otherwise tests block.
3. Help: a test compares `HelpWindow.xaml` with the shortcuts in the menu.

## New Application or Project Setting
See [project-and-settings.md](project-and-settings.md), "Application and Project Settings", last item.

## New Color
1. Look in `Views/Coloring/SchemeColors.cs` for a key with the same **meaning** and use it. Same color value but another meaning: new key, because the dark scheme may need two different colors.
2. New key in `SchemeColors.cs`, named after the meaning ("wire without a source"), never after the color, with a comment on where it appears.
3. Values in `LightScheme.xaml` **and** `DarkScheme.xaml`, or only in `PrintScheme.xaml` if only paper and title block use it. Nowhere else. Text and lines: add key and background to `DarkSchemeTests`.
4. Use it so that it follows a change of the scheme:
   - XAML: `{DynamicResource {x:Static coloring:SchemeColors.X}}`, never `StaticResource`.
   - Shapes and controls created in code: `SetResourceReference(Shape.StrokeProperty, SchemeColors.X)`.
   - Own `OnRender`: `this.GetBrush(...)` / `this.GetPen(...)` while drawing, and `this.RedrawOnSchemeChange()` once in the constructor. Never keep the brush in a field.
5. Tests: `ColorSchemeTests` finds missing or duplicate definitions, fixed colors anywhere else, and elements on the drawing area that ignore a change. For bars and panels add the key to `Leisten_folgen_einem_Wechsel_des_Farbschemas`.

See [editor.md](editor.md), "Colors".

## New Window or Standard Control
1. Every window: `Style="{DynamicResource {x:Static coloring:ControlKeys.WindowStyle}}"`, and an entry in `ThemeSwitcherTests.Alle_Fenster_werden_dunkel_und_wieder_hell`.
2. Texts without a color of their own follow the design. Never set a fixed color, not even black or white.
3. A kind of standard control not used so far (e.g. `Slider`, `PasswordBox`, editable `ComboBox`): look at it in the dark design in all states (normal, hover, pressed, focused, disabled). If parts stay light, add a style to `DarkControls.xaml`.
4. A `ListView` or `ListBox` with its own `ItemContainerStyle` needs the trigger for the row template, see `IoOverviewDialog.xaml`.

See [editor.md](editor.md), "Light and Dark Design".

## New Element for Documentation (like Texts and Frames)
1. Document class and rules in `Models/Project/` (`AnnotationDocuments.cs`, `AnnotationRules.cs`), list in `PageDocument`, see "New Property in the Project File".
2. Control derived from `Views/Controls/AnnotationControl.cs`; it then takes part in selecting and moving through `IPageElement`.
3. `Application/EditorPage.cs` / `EditorPage.Annotations.cs`: describe page and selection, load, delete, placing. `SchematicEditor` calculates the position when pasting and shifts every kind of element there.
4. Name and count in messages: `Application/PageElementText.cs`. Palette: `Helper/GatePalette.cs`, `Helper/AnnotationTypeInfo.cs`.
5. Colors: see "New Color". Draw texts with `AnnotationControl.DrawText`.
6. Test that the EEPROM image stays the same.

See [editing.md](editing.md), "Texts and Frames".

## New Compiler Message
See [compiler.md](compiler.md), "Netlist and Validation", last item.
