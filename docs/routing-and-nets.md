# Routing, Nets & Graph Model

> **Context**: Graph-backed net routing is implemented in `ViewModels/Routing/NetNode.cs`, `ViewModels/Routing/NetSegment.cs`, `Views/Controls/Routing/MultiPolylineConnector.cs`, and `Application/NetGraphManager.cs`.

## 1. Implemented Graph & Net Architecture

### Topology & Visuals
1. **Nodes (`NetNode` in `ViewModels/Routing/NetNode.cs`)**:
   - `PinNetNode`: Bound to `(LogicGateBaseViewModel Gate, int AnchorIndex, bool IsOutput)`. Automatically tracks `Gate.CurrentPosition`.
   - `JunctionNetNode`: Free `(X, Y)` branch point on the canvas; renders a solder dot (`Ellipse`, visible when degree >= 3) and can be dragged in `EditMode.Select`.
2. **Segments (`NetSegment` in `ViewModels/Routing/NetSegment.cs`)**:
   - Undirected edge between two `NetNode`s (`NodeA <-> NodeB`), rendered as an orthogonal `Polyline`.
   - Supports dragging individual horizontal/vertical sub-lines in `EditMode.Select` (`BeginSubSegmentDrag` / `MoveSubSegment` / `EndSubSegmentDrag` with axis snapping and collinear simplification) while preserving orthogonal attachment when endpoints move, and provides exact point-to-segment `HitTest(Point)` for branching, hovering, and deletion.
3. **Net (`MultiPolylineConnector` in `Views/Controls/Routing/MultiPolylineConnector.cs`)**:
   - Owns a connected graph `(Nodes, Segments)` for one electrical net on a `Canvas`.
   - **Visual states**:
     - **Undriven** (`OutputPins.Count == 0`): `DarkOrange` dashed line (`[5, 3]`) — indicates inputs wired together before an output driver is attached.
     - **Driven + Feedback** (`IsDriven && HasFeedbackCycle`): `DarkGoldenrod` solid line + warning tooltip.
     - **Driven Normal** (`IsDriven && !HasFeedbackCycle`): `Black` solid line.

### Page-Wide Coordinator (`NetGraphManager` in `Application/NetGraphManager.cs`)
- **Hit-Testing (`FindConnectTarget`)**: Priority order `Pin` (`10 px`) -> `JunctionNetNode` (`10 px`) -> `NetSegment` (`8 px`).
- **Validation (`CanConnect`)**:
  - Blocks connecting the same target or two points already in the same net.
  - Enforces at most **1 Output pin** per net (prevents Output-to-Output short circuits and merging two driven nets).
  - Enforces at most **`MaxOutputUsage = 15` Input pins** per net.
  - Allows Input-to-Input wiring and dragging in any direction (Output->Input, Input->Output, Pin->Wire, Wire->Wire).
- **Merging & Branching (`TryConnect`)**:
  - Connecting onto a `NetSegment` splits it via `MultiPolylineConnector.SplitSegment` by inserting a `JunctionNetNode`.
  - Connecting two separate nets merges them via `MultiPolylineConnector.Absorb`.
- **Disconnecting & Splitting (`RemoveSegment` & `RemoveGate`)**:
  - Removing a wire segment or deleting a gate runs `MultiPolylineConnector.PruneJunctions()` (removes degree-0/1 stubs and merges degree-2 pass-through junctions back into a single segment) and `ExtractConnectedComponents()` (BFS).
  - If disconnected into 2+ components, splits cleanly into separate `MultiPolylineConnector` nets (updating driven/undriven styles automatically).
- **Cycle Detection & Logical Edges (`RebuildOwnershipAndGraphState`)**:
  - Derives `GateConnectionModel` entries (`DriverPin -> InputPin`) for all driven nets.
  - Builds the page's directed gate adjacency graph and runs BFS (`IsReachable`) to detect feedback loops (e.g., `NOT` self-oscillation or multi-gate cycles). Feedback is **allowed with warning** (amber wire style + status bar warning), matching sequential MCU tick execution.

---

## 2. Open Future Extensions (Not Yet Implemented)
- **Cross-page signal nets**: Connecting signals across `EditorPage` tabs via named virtual gates / property dialogs (currently each `EditorPage` owns its own `NetGraphManager`).
- **Undo / Redo (`Ctrl+Z` / `Ctrl+Y`)**: Command pattern wrapping `NetGraphManager` and `EditorPage` gate operations.
- **Line collision avoidance / A* routing**: Segments currently use simple midpoint orthogonal Z-routing rather than obstacle-avoiding routing around gate bodies.
