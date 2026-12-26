# Routing, Nets & Graph Model

> **Context**: Graph-backed net routing is implemented in `ViewModels/Routing/NetNode.cs`, `ViewModels/Routing/NetSegment.cs`, `ViewModels/Routing/OrthogonalRouter.cs`, `Views/Controls/Routing/MultiPolylineConnector.cs`, `Application/NetGraphManager.cs`, and `Application/SegmentDragSession.cs`.

## 1. Implemented Graph & Net Architecture

### Topology & Visuals
1. **Nodes (`NetNode` in `ViewModels/Routing/NetNode.cs`)**:
   - `PinNetNode`: Bound to `(LogicGateBaseViewModel Gate, int AnchorIndex, bool IsOutput)`. Automatically tracks `Gate.CurrentPosition`.
   - `JunctionNetNode`: Free `(X, Y)` branch point on the canvas; renders a solder dot (`Ellipse`, visible when degree >= 3) and can be dragged in `EditMode.Select`.
2. **Segments (`NetSegment` in `ViewModels/Routing/NetSegment.cs`)**:
   - Undirected edge between two `NetNode`s (`NodeA <-> NodeB`), rendered as an orthogonal `Polyline`.
   - Supports dragging individual horizontal/vertical sub-lines in `EditMode.Select` (`BeginSubSegmentDrag` / `SetSubSegmentCoordinate` / `EndSubSegmentDrag` with collinear simplification) while preserving orthogonal attachment when endpoints move, and provides exact point-to-segment `HitTest(Point)` for branching, hovering, and deletion.
   - Stores `StartOrientation` / `EndOrientation` (`LegOrientation.Horizontal|Vertical`) of the legs at `NodeA` / `NodeB`. Auto re-routing on endpoint moves keeps these (`H-H` = default `H-V-H` Z-route, `V-V` = `V-H-V`, `H-V` / `V-H` = L-shapes), so a T-branch stays perpendicular to its wire.
   - Ctor `NetSegment(a, b, points)` takes an explicit route (router result, split halves, merged halves); `SplitPointsAt(Point)` and `GetPointsFrom(node)` keep the visible geometry when splitting (`MultiPolylineConnector.SplitSegment`) or merging degree-2 junctions (`PruneJunctions`).
3. **Router (`OrthogonalRouter` in `ViewModels/Routing/OrthogonalRouter.cs`)**:
   - Scores the 4 orthogonal variants and picks the cheapest: *hard* collinear overlap with any wire on the page (looks like a false connection) >> pin left vertically (`200`) > *soft* overlap = shared stub with a wire starting at the same node (`100`, later turned into a real junction) > wrong pin side (`50`) > bends (`5`) > length.
   - `RouteElbow` (max. one corner, preferred first-leg orientation) is used for click drawing.
   - `NetGraphManager.AddRoutedSegment` routes every new connection (or takes the user's `manualRoute` from click drawing, endpoints fitted via `FitRouteToNodes`), then `ReattachAtDivergence` moves the branch to the point where the new wire actually leaves an existing one (splits that wire there -> visible solder dot), then prunes pass-through junctions. `PreviewRoute` feeds the live drag preview (`EditorPage._temporaryLine` is a `Polyline`).
4. **Wiring interaction (`EditorPage`, `EditMode.Connect`)**:
   - *Drag*: press on pin/junction/wire, drag, release on target -> auto-routed (unchanged).
   - *Click drawing (KiCad/Eagle style)*: press + release without moving (< 4 px) starts click mode; `HandleRoutingClick` then decides per click: a valid pin/junction/wire connects at once (`TryConnect(..., manualRoute)`), empty space adds an orthogonal corner (`_wirePoints`), an invalid target only reports the reason. A double click or a second click on the same spot (`_lastWireClickPos`, < 4 px) that yields no connection cancels, as do `Esc` / right click. `Backspace` removes the last corner.
5. **Leg dragging with sliding junctions (`Application/SegmentDragSession.cs`)**:
   - `EditMode.Select` sub-line drags run through `SegmentDragSession`. If the dragged leg is the first/last leg of its segment and ends at a `JunctionNetNode`, a `JunctionSlider` moves the junction along with it (e.g. stem of a T slides along the bar, or a bar moves and the stem stretches).
   - Range = extent of the other incident legs that lie along the movement axis (last grid point at least 2 units before a node); legs across the axis simply move along. Beyond the range the junction stops and the normal connector stub appears. Incident segments are frozen (`FreezeRoute`) during the drag and cleaned up afterwards (`NormalizeRoute`).
   - Snapping (`DrawingGrid.Snap`: grid point or guide within 8 screen px, whichever is closer); guides are parallel neighbour legs, axes of fixed endpoints (`NetSegment.GetSnapCoordinates`) and corners of wires adjoining a sliding junction. Aligned legs become one line on mouse up.
6. **Moving gates (`Application/GateMoveSession.cs`)**:
   - Wires between the moved gates are shifted unchanged including corners and junctions (`FindInnerWires`), also a wire from a gate back to itself. All other wires adapt through `NetSegment.OnEndpointChanged`. See "Selection" in `architecture.md`.
7. **Net (`MultiPolylineConnector` in `Views/Controls/Routing/MultiPolylineConnector.cs`)**:
   - Owns a connected graph `(Nodes, Segments)` for one electrical net on a `Canvas`.
   - **Visual states**:
     - **Undriven** (`OutputPins.Count == 0`): `DarkOrange` dashed line (`[5, 3]`) — indicates inputs wired together before an output driver is attached.
     - **Driven + Feedback** (`IsDriven && HasFeedbackCycle`): `DarkGoldenrod` solid line + warning tooltip.
     - **Driven Normal** (`IsDriven && !HasFeedbackCycle`): `Black` solid line.

### Page-Wide Coordinator (`NetGraphManager` in `Application/NetGraphManager.cs`)
- **Hit-Testing (`FindConnectTarget`)**: Priority order `Pin` (`10 px`) -> `JunctionNetNode` (`10 px`) -> `NetSegment` (`8 px`). Branch points on wires snap along the leg (`SnapAlongLeg`: grid, or the axis of the wire being drawn). Radii are screen pixels; `EditorPage` converts them to drawing units for the current zoom.
- **Validation (`CanConnect`)**:
  - Blocks connecting the same target or two points already in the same net.
  - Enforces at most **1 Output pin** per net (prevents Output-to-Output short circuits and merging two driven nets).
  - Enforces at most **`MaxOutputUsage = 15` Input pins** per net (IDE limit; the firmware's list gates hold 16 targets and can be chained).
  - Allows Input-to-Input wiring and dragging in any direction (Output->Input, Input->Output, Pin->Wire, Wire->Wire).
- **Merging & Branching (`TryConnect`)**:
  - Connecting onto a `NetSegment` splits it via `MultiPolylineConnector.SplitSegment` by inserting a `JunctionNetNode`.
  - Connecting two separate nets merges them via `MultiPolylineConnector.Absorb`.
- **Disconnecting & Splitting (`RemoveSegment` & `RemoveGates`)**:
  - Removing a wire segment or deleting gates runs `MultiPolylineConnector.PruneJunctions()` (removes degree-0/1 stubs and merges degree-2 pass-through junctions back into a single segment) and `ExtractConnectedComponents()` (BFS).
  - If disconnected into 2+ components, splits cleanly into separate `MultiPolylineConnector` nets (updating driven/undriven styles automatically).
- **Cycle Detection & Logical Edges (`RebuildOwnership`, `LogicalConnections`, `UpdateFeedback`)**:
  - Derives `GateConnectionModel` entries (`DriverPin -> InputPin`) for all driven nets.
  - `Application/GateGraph.cs` holds the directed gate graph of the **whole project** (all nets plus source -> target of each cross-page signal) and detects feedback loops (`ClosesCycle`, a BFS, for a planned connection; `IsInCycle`, one pass for the whole graph, for existing nets) (e.g., `NOT` self-oscillation or multi-gate cycles). Feedback is **allowed with warning** (amber wire style + status bar warning).
  - `SchematicEditor` calls `UpdateFeedback` for all pages after every change, because a loop can run through several pages. Naming a flag can close a loop without a new wire; the settings handler then shows the warning.
  - Gates with `Model.IsSequential` (RS-/T-FF, `Delay*`, MDS) break the cycle: nets driven by them are never flagged and the BFS does not continue through them. Only purely combinational loops are reported.
  - The warning is a drawing aid, not an approval: the firmware is event-driven, and a loop that toggles on every pass blocks its logic permanently. The compiler must reject flagged nets (`../SmahoC-Firmware/docs/eeprom-speicherlayout.md` §6).

---

## 2. Open Future Extensions (Not Yet Implemented)
- **Line collision avoidance / A* routing**: `OrthogonalRouter` only avoids overlapping other wires; it does not route around gate bodies. Re-routing after gate moves can still produce overlaps (no global re-check).
- **Crossing markers (planned)**: Draw a small semicircle ("hop") where wires of different nets cross, so crossings are not mistaken for connections. Hook point: after any `NetSegment.Points` change, compute perpendicular leg intersections against other nets' legs (excluding endpoints/junctions) and render the hop on one of the two wires (e.g. the horizontal one).
