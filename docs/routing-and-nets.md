# Routing, Nets & Graph Model

> **Context**: Graph-backed net routing is implemented in `ViewModels/Routing/NetNode.cs`, `ViewModels/Routing/NetSegment.cs`, `ViewModels/Routing/OrthogonalRouter.cs`, `ViewModels/Routing/WireCrossings.cs`, `Views/Controls/Routing/` (`MultiPolylineConnector.cs`, `WireLine.cs`, `CrossingMarkers.cs`, `SplitMarks.cs`), `Application/NetGraphManager.cs`, and `Application/SegmentDragSession.cs`.

## 1. Implemented Graph & Net Architecture

### Topology & Visuals
1. **Nodes (`NetNode` in `ViewModels/Routing/NetNode.cs`)**:
   - `PinNetNode`: Bound to `(LogicGateBaseViewModel Gate, int AnchorIndex, bool IsOutput)`. Automatically tracks `Gate.CurrentPosition`.
   - `JunctionNetNode`: Free `(X, Y)` branch point on the canvas; renders a solder dot (`Ellipse`, visible when degree >= 3) and can be dragged in `EditMode.Select`.
2. **Segments (`NetSegment` in `ViewModels/Routing/NetSegment.cs`)**:
   - Undirected edge between two `NetNode`s (`NodeA <-> NodeB`), rendered as an orthogonal line (`WireLine`) including its crossing arcs.
   - Supports dragging individual horizontal/vertical sub-lines in `EditMode.Select` (`BeginSubSegmentDrag` / `SetSubSegmentCoordinate` / `EndSubSegmentDrag` with collinear simplification) while preserving orthogonal attachment when endpoints move, and provides exact point-to-segment `HitTest(Point)` for branching, hovering, and deletion.
   - Stores `StartOrientation` / `EndOrientation` (`LegOrientation.Horizontal|Vertical`) of the legs at `NodeA` / `NodeB`. Auto re-routing on endpoint moves keeps these (`H-H` = default `H-V-H` Z-route, `V-V` = `V-H-V`, `H-V` / `V-H` = L-shapes), so a T-branch stays perpendicular to its wire.
   - Ctor `NetSegment(a, b, points, grid, drawOrder, splits)` takes an explicit route (router result, split halves, merged halves) and the split points on it (see "Split Points"); `SplitPointsAt(Point)` and `GetPointsFrom(node)` keep the visible geometry when splitting (`MultiPolylineConnector.SplitSegment`) or merging degree-2 junctions (`PruneJunctions`).
3. **Router (`OrthogonalRouter` in `ViewModels/Routing/OrthogonalRouter.cs`)**:
   - Scores the 4 orthogonal variants and picks the cheapest: *hard* collinear overlap with any wire on the page (looks like a false connection) >> pin left vertically (`200`) > *soft* overlap = shared stub with a wire starting at the same node (`100`, later turned into a real junction) > vertical leg close to a foreign pin (`50`-`150`) > wrong pin side (`50`) > bends (`5`) > length.
   - **Foreign pins**: pins that are neither an end of the new wire nor already in one of its nets. If the middle leg of the H-V-H route comes closer than `PinClearance = 10` to one, `Route` also tries positions beside the pins in between, always on the side facing away from the gate and up to three steps further out in case another wire is already there. The clean position closest to the middle wins. Without room (10 units to both ends) the middle stays; the penalty is below that for leaving the own pin vertically. The router still ignores gate bodies.
   - Only new connections avoid foreign pins. Existing and loaded wires keep their route (`RestoreRoute` passes no pins).
   - `RouteElbow` (max. one corner, preferred first-leg orientation) is used for click drawing.
   - `NetGraphManager.TryConnect` always takes a finished route, the one last shown as preview, and never routes again; so the preview is exactly what is created. `AddRoutedSegment` fits its endpoints (`FitRouteToNodes`), then `ReattachAtDivergence` moves the branch to the point where the new wire actually leaves an existing one (splits that wire there -> visible solder dot), then prunes pass-through junctions. `EditorPage.BuildPendingRoute` supplies preview and result (`_temporaryLine` is a `Polyline`).
4. **Wiring interaction (`EditorPage`, `EditMode.Connect`)**:
   - *Drag*: press on pin/junction/wire, drag, release on target -> auto-routed (`PreviewRoute`).
   - *Click drawing (KiCad/Eagle style)*: press + release without moving (< 4 px) starts click mode; `HandleRoutingClick` then decides per click: a valid pin/junction/wire connects at once (`TryConnect(..., route)`), empty space adds an orthogonal corner (`_wirePoints`), an invalid target only reports the reason. A double click or a second click on the same spot (`_lastWireClickPos`, < 4 px) that yields no connection cancels, as do `Esc` / right click. `Backspace` removes the last corner.
   - *Without own corners*, a pin-to-pin connection by click is routed like a dragged one and breaks in the middle (H-V-H). Connections to or from wires and junctions keep the elbow, unless it runs close to a foreign pin; then `PreviewRoute` is used too. As soon as the user has set a corner, only the elbow applies. Over empty space the preview shows the elbow, because that is the corner a click would set.
5. **Leg dragging with sliding junctions (`Application/SegmentDragSession.cs`)**:
   - `EditMode.Select` sub-line drags run through `SegmentDragSession`. If the dragged leg is the first/last leg of its segment and ends at a `JunctionNetNode`, a `JunctionSlider` moves the junction along with it (e.g. stem of a T slides along the bar, or a bar moves and the stem stretches).
   - Range = extent of the other incident legs that lie along the movement axis (last grid point at least 2 units before a node); legs across the axis simply move along. Beyond the range the junction stops and the normal connector stub appears. Incident segments are frozen (`FreezeRoute`) during the drag and cleaned up afterwards (`NormalizeRoute`).
   - Snapping (`DrawingGrid.Snap`: grid point or guide within 8 screen px, whichever is closer); guides are parallel neighbour legs, axes of fixed endpoints (`NetSegment.GetSnapCoordinates`) and corners of wires adjoining a sliding junction. Aligned legs become one line on mouse up.
6. **Moving gates (`Application/ElementMoveSession.cs`)**:
   - Wires between the moved gates are shifted unchanged including corners and junctions (`FindInnerWires`), also a wire from a gate back to itself. All other wires adapt through `NetSegment.OnEndpointChanged`. See [editing.md](editing.md), "Selection".
7. **Net (`MultiPolylineConnector` in `Views/Controls/Routing/MultiPolylineConnector.cs`)**:
   - Owns a connected graph `(Nodes, Segments)` for one electrical net on a `Canvas`.
   - **Visual states**:
     - **Undriven** (`OutputPins.Count == 0`): `DarkOrange` dashed line (`[5, 3]`) — indicates inputs wired together before an output driver is attached.
     - **Driven + Feedback** (`IsDriven && HasFeedbackCycle`): `DarkGoldenrod` solid line + warning tooltip.
     - **Driven Normal** (`IsDriven && !HasFeedbackCycle`): `Black` solid line.

### Split Points (`EditMode.SplitWire`)
The split tool divides a straight leg into two parallel legs that can be dragged separately. Not to be confused with `SplitSegment`, which divides a segment at a new junction.
- **Representation**: a split is a point of the route at which the wire simply continues straight, listed in `NetSegment.Splits`. The wire looks the same until one of the legs is dragged. `OrthogonalRouter.Simplify(points, splits)` keeps these collinear points and removes all others, so **every call that handles a route of the user must pass the splits**.
- **Project file**: no field of its own. Exported routes contain no other straight-through points, so on import each one is a split (`FindStraightPoints`). Format version 4, because older versions would drop them silently.
- **Lifetime**: a split ends as soon as the wire no longer runs straight through it. Dragging one leg turns it into a normal offset; aligning the legs again merges them (`SimplifyRoute`). A drag that ends where it started keeps it. Splits that are temporarily covered stay in the list until the operation is finished (`EndSubSegmentDrag`, or `NetGraphManager.CompleteMove` after moving gates and junctions), so moving back within the same drag restores them.
- **Dragging** (`BeginSubSegmentDrag`): ends of the wire and split points stay in place, there an offset appears. Splits on the neighbour legs are pushed along while the dragged leg passes them.
- **Moving nodes** (`FollowEndpointsKeepingSplits`): splits on the leg at the moved end shift with it. A completely straight wire gets its offset at the split nearest to the moved end instead of being auto-routed.
- **Junctions**: the halves keep their splits when a branch is added, and pruning combines them again. A split exactly under a new junction is absorbed by it (`JunctionNetNode.ReplacesSplit` restores it only if the junction vanishes in the same operation).
- **Where** (`NetGraphManager.FindSplit`): the grid point on the leg, else the exact position, if both pieces keep at least `MinSplitLength = 10` units (2.5 mm). Otherwise the result carries the reason for the status bar (leg too short, too close to a pin, junction, corner or existing split).
- **Display**: `SplitMarks` draws short cross lines, on all splits of the page and at the preview position while the tool is active, and on the hovered wire in `EditMode.Select`. Display only.
- Crossing arcs ignore splits (`WireCrossings.MergeStraightLegs`), as does the range of sliding junctions.

### Crossing Arcs (`WireCrossings`, `CrossingMarkers`, `WireLine`)
Where wires of different nets cross without connection, the wire drawn last gets a small semicircle (radius 4). Horizontal legs bulge upwards, vertical ones to the right.
- **Display only**: not in the project file, no effect on `NetSegment.Points`, hit-testing, snapping, selection or routing. `WireLine` draws route and arcs as one shape, so color, thickness, dashes and highlighting apply to both; its `HitTestCore` only knows the straight route.
- **No arc** within a net or where one of the two wires has a corner, an end or a junction at the crossing.
- **Rules for tight spots** (`WireCrossings.FindHops`, WPF-free logic, tested on its own):
  - Crossings less than 10 units apart on the same leg share one flat arc; at 10 units (default grid) each has its own.
  - An arc keeps 2 units distance (line center to line center) to corners, junctions, wires it does not cross, and other arcs. If there is no room, the radius shrinks to 3, then the arc is dropped. A shared arc without room is first split at its widest gap, so only the affected crossings lose theirs.
  - Older wires are placed first.
- **Who was drawn last**: `NetSegment.DrawOrder`, assigned by `NetGraphManager`. Split halves inherit it, merged wires take the higher value, moving or dragging does not change it. Undo/Redo keeps it via `PageSnapshot.WireOrder`. Pasted wires count as newer than all existing ones.
  - The project file does not contain it. After loading, the order of the file applies (nets, then their segments). So the arc may move to the other wire if a branch was added to an older net after the crossing wire was drawn.
- **Performance**: every change of a wire calls `CrossingMarkers.Invalidate`; all changes of one input event lead to a single calculation at `DispatcherPriority.DataBind`, i.e. before the next frame. It is always done for the whole page (legs sorted by position, about 5 ms with 800 wires in a debug build), but only wires whose arcs changed are redrawn. Tests must pump the dispatcher before reading `WireLine.Hops`.

### Page-Wide Coordinator (`NetGraphManager` in `Application/NetGraphManager.cs`)
- **Hit-Testing (`FindConnectTarget`)**: Priority order `Pin` (`10 px`) -> `JunctionNetNode` (`10 px`) -> `NetSegment` (`8 px`). Branch points on wires snap along the leg (`SnapAlongLeg`: grid, or the axis of the wire being drawn). Radii are screen pixels; `EditorPage` converts them to drawing units for the current zoom.
- **Validation (`CanConnect`)**:
  - Blocks connecting the same target or two points already in the same net.
  - Enforces at most **1 Output pin** per net (prevents Output-to-Output short circuits and merging two driven nets).
  - No limit for Input pins. What the controller cannot hold is reported by the check only (`TooManyLists`, `TooManyEvents`), not while drawing or loading.
  - Allows Input-to-Input wiring and dragging in any direction (Output->Input, Input->Output, Pin->Wire, Wire->Wire).
- **Merging & Branching (`TryConnect`)**:
  - Connecting onto a `NetSegment` splits it via `MultiPolylineConnector.SplitSegment` by inserting a `JunctionNetNode`.
  - Connecting two separate nets merges them via `MultiPolylineConnector.Absorb`.
  - Nets can have hundreds of segments (256 outputs on one source). Code that adds many segments at once uses `AddSegmentWithoutRefresh` and calls `RefreshVisuals` once at the end; refreshing after each one made loading and undo several times slower.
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
- **Line collision avoidance / A* routing**: `OrthogonalRouter` only avoids overlapping other wires and vertical legs close to foreign pins; it does not route around gate bodies. Re-routing after gate moves can still produce overlaps (no global re-check).
