# Routing, Nets & Graph Model

> **Context**: This is the exact area where development paused. Read this before modifying `EditorPage`, `MultiPolylineConnector`, `GateConnectionViewModel`, or `PreConnectedEndpoint`.

## 1. Current Implementation & Limitations

### Data & Rendering Flow
1. User drags in `EditMode.Connect` on `EditorPage._Canvas`.
2. `EditorPage.GetNearestAnchor(Point)` scans `_GateViewModels` within `cAnchorHitRadius = 8.0` and returns `PreConnectedEndpoint { ViewModel, Index, IsOutput, IsConnectionLine = false }`.
3. `EditorPage.AddConnectionToPage(fromEp, toEp)` creates a **brand-new** `MultiPolylineConnector` and calls `AddConnectionToNet(fromEp, toEp)`.
4. `MultiPolylineConnector.AddConnectionToNet` validates rules locally against its own `_GateConnections`, then creates:
   - `GateConnectionModel` (`FromGateId`, `FromIndex`, `ToGateId`, `ToIndex`)
   - `GateConnectionViewModel` (computes `Start`, `End`, and 2 orthogonal mid-points at `Start.X + (End.X - Start.X) / 2`)
   - `Polyline` (`StrokeThickness = 2`, `Points` bound via `PointsConverter`) added to `_Canvas.Children`.

### Specific Gaps & Bugs
1. **No page-wide net awareness**: `AddConnectionToPage` creates a new `MultiPolylineConnector` every time instead of resolving/merging nets across `_GateConnections`. As a result:
   - The `cMaxOutputUsage = 15` check and multi-driver/multi-sink checks in `MultiPolylineConnector` only see 1 connection, never other connections on the same pin.
   - An input pin can currently be driven by multiple outputs across separate `MultiPolylineConnector` instances.
2. **Line-to-pin / branching stubbed out**: `EditorPage.GetNearestAnchor` has an empty `foreach (var conn in _GateConnections) { }` loop (intended to hit-test segments of existing `Polyline`s and set `IsConnectionLine = true`, `ConnectionLine = conn`, plus add a visual junction dot). See `Letzter Stand.txt` for a point-to-segment distance helper sketch.
3. **Direction sensitivity**: `AddConnectionToNet` and `GateConnectionViewModel.Identical` assume `fromEp` is always the output and `toEp` is always the input. Dragging from an Input anchor to an Output anchor reverses `FromGateId`/`ToGateId` and breaks checks & semantics.
4. **No intermediate Input-to-Input state**: Comment in `MultiPolylineConnector.cs` & git commit `6b378d1` note the desire to let users wire two inputs together first (undriven net, e.g. highlighted red) and later connect an output to drive the whole net.
5. **No single-wire deletion**: `EditMode.Remove` only triggers on `LogicGateBaseControl.OnMouseDown`, not on `Polyline` / canvas wire clicks.
6. **No cycle / feedback detection**: Self-loops (`fromEp.ViewModel == toEp.ViewModel`) are blocked, but multi-gate feedback loops (`A -> B -> A`) are not checked.
7. **Orthogonal midpoint drift**: `GateConnectionViewModel` sets midpoint X once in the constructor and only updates Y on `FromGateChanged`/`ToGateChanged`. Moving gates horizontally past each other keeps the old vertical segment X.

---

## 2. Target Graph / Net Design

Note in staged `MultiPolylineConnector.cs`:
> *"Realisierung über Graph, Adjazenzliste, mit den Knoten, Linien sind die Kanten. Funktionen implementieren wie `IsReachable`. Algorithmen: BFS oder DFS."*

### Recommended Separation of Concerns
Keep **Logical Net / Graph** separate from **Visual Wire Geometry**:

1. **Logical Net (`SignalNet` or adjacency graph on `EditorPage` / `SchematicModel`)**:
   - **Nodes (Pins)**: Unique key `(GateId, AnchorIndex)` (or `(ViewModel, Index)` + pin direction `IsOutput`).
   - **Invariant per Net**:
     - At most **1 Output pin** (driver) per net. Connecting a second output to a net (directly or by merging two driven nets) must be rejected ("short circuit").
     - `0..N` **Input pins** (sinks), capped at `cMaxOutputUsage = 15` (verify if limit is per-output or MCU-wide fanout).
     - **0 drivers allowed temporarily** while editing (highlight undriven net visually, e.g. dashed/red; flag as validation error before MCU export).
   - **Adjacency / Directed Gate Graph (for cycle detection & evaluation order)**:
     - Directed edge `FromGate -> ToGate` for every `(OutputPin -> InputPin)` pair.
     - **Feedback / Cycles policy**: The MCU evaluates gates sequentially in ticks (e.g., a `NOT` gate feeding back into itself oscillates at a workload-dependent tick frequency — it does not crash the MCU, though intermediate states can be non-deterministic). Aim for Siemens LOGO!-like semantics: use DFS/BFS (`IsReachable(toGate, fromGate)`) to **detect and warn** about feedback loops (or highlight them in the UI/documentation) rather than unconditionally hard-blocking valid sequential feedback (e.g., FlipFlops, Timers, intentional oscillators).
     - Topological sort (breaking cycles at explicit feedback/memory edges when needed) gives a deterministic evaluation order for compilation and auto-layout.
2. **Visual Wire Geometry (`MultiPolylineConnector` / Routing)**:
   - Either keep a **Junction / Steiner tree** of wire segments per net (junction nodes on canvas + segments between pins/junctions) so branching lines move cleanly with gates and show solder dots, OR render point-to-point orthogonal polylines from driver (or virtual trunk) to each sink.
   - Normalize `GateConnectionModel` on creation so `FromGateId/FromIndex` is *always* the Output pin (once a driver exists).
   - Hit-testing wires in `EditorPage`: use point-to-segment distance across every consecutive `(P[i], P[i+1])` pair of each `Polyline.Points` (not just `(X1, Y1)`-`(X2, Y2)`).
