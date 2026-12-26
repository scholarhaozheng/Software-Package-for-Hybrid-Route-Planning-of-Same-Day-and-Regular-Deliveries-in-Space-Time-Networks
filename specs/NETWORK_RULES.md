# Space-time network rules

[Network.cs](../src/Network.cs) uses the SAGE proof numbering. Its [input guide](../src/INPUT.md) gives the implemented rules for layer eligibility, handover duration, pickup and service windows, unloading, cost rates and operation states.

**Table numbering.** The catalog below retains the final submission's numbering. In the corrected SAGE proof, the unused or unserved arc moves from 13 to 3 in each part of Table 3. Submission families 3–12 become proof families 4–13. Families 1, 2, 14 and 15 retain their numbers where present. Equation 17 covers the ten package families numbered 4–11 and 14–15 in the proof. Match by action and endpoints across versions.

## State and time conventions

Vertex identity includes the layer owner, location, minute and phase, with the original order ID for loading, unloading and pass states. A package layer also distinguishes the individual box and its leg. A common resource key lets a package action match the physical movement of a compatible vehicle. Capacity is specific to the selected vehicle and resource.

| State | Meaning | Example state in the program, before adding the layer and minute |
| --- | --- | --- |
| $o^{p,a}$, $o^{p,p}$, $o^{p,d}$ | Arrival, passing and departure at pickup | `a/load/…`, `p/load/…`, then `d/site/…` or `stop/…` at the LT depot. Loading uses `loaded/load/…` and `ts/load/…` for a single box or `handled/load/…` and individual boarding states for a split order |
| $d^{p,a}$, $d^{p,p}$, $d^{p,d}$ | Arrival, passing and departure at delivery | `a/unload/…`, `p/unload/…`, then `d/site/…` or `return/…` for a vehicle. The delivered package leaves via `d/unload/…` |
| $o_k^v,d_k^v$ | Vehicle origin and return | Home stop and physical return state |
| $vo,vd$ | Layer source and sink | `S` and `T` |
| $ts_r$ | Package transfer state | `ts/load/…` or `ts/box/load/…` at boarding, or a box key with sending leg, terminal and midpoint at transfer. Vehicle states can group several keys in one interval. |
| $l^{dc},l^{et}_{st}$ | Distribution center and express terminals | `stop/…` |

The paper uses a one-minute grid. $I_k,J_k$ are vehicle departure and return windows. $I_r,J_r$ are package pickup and delivery windows. $t^o$ is handling duration and $t^{to}$ transfer duration. In the tables, $r_0$ denotes the order whose pickup or delivery window applies at the visited location.

Each allowed arc has both endpoints on the chosen grid, within the epoch horizon and in its layer's vertex catalog. Travel uses the configured travel-time function. Handling and transfer connectors advance time as shown. Zero-duration connectors preserve a declared service-state order. The executable requires a positive even transfer duration so each half lies on the integer grid.

## Vehicle arc families

The IDs match the 13 vehicle families in the submission's space-time arc table. Families 11 and 12 each have two endpoint forms. The paper assigns infinite cost outside the listed window. The builder applies its chosen window rule. Differences from these tables are listed below.

| ID / family | Endpoints $((i,t),(j,t'))$ | Feasible departure time | Cost | Role |
| --- | --- | --- | --- | --- |
| 1 / starting | $(vo,t)\to(o_k^v,t)$ | $t\in I_k$ | $0$ | Enter the vehicle's own operating layer |
| 2 / ending | $(d_k^v,t)\to(vd,t)$ | $t\in J_k$ | $0$ | Complete the vehicle route at its recorded return location |
| 3 / travel | $(i,t)\to(j,t')$ | $t\in[I_k^l,J_k^u]$; arrival on grid/in horizon | $c_k^{tr}(t'-t)$ | Move between permitted spatial states |
| 4 / loading | $(o^{p,a}_{e,k,r_0},t)\to(o^{p,d}_{e,k,r_0},t+t^o)$ | $t\in I_{r_0}\cap[I_k^l,J_k^u]$ | $c_k^o t^o$ | Perform pickup handling |
| 5 / unloading | $(d^{p,a}_{e,k,r_0},t)\to(d^{p,d}_{e,k,r_0},t+t^o)$ | $t\in J_{r_0}\cap[I_k^l,J_k^u]$ | $c_k^o t^o$ | Perform delivery handling |
| 6 / dwelling | $(i,t)\to(i,t')$ at a valid location | $t\in[I_k^l,J_k^u]$, $t'>t$ | $c_k^{dw}(t'-t)$ | Wait at a retained state |
| 7 / wait load I | $(o^{p,a}_{e,k,r_0},t)\to(o^{p,p}_{e,k,r_0},t+t^o)$ | $t\in I_{r_0}\cap[I_k^l,J_k^u]$ | $c_k^w t^o$ | Traverse a pickup location without loading |
| 8 / wait load II | $(o^{p,p}_{e,k,r_0},t)\to(o^{p,d}_{e,k,r_0},t)$ | $t\in I_{r_0}\cap[I_k^l,J_k^u]$ | $0$ | Finish the pickup passing transition |
| 9 / wait unload I | $(d^{p,a}_{e,k,r_0},t)\to(d^{p,p}_{e,k,r_0},t+t^o)$ | $t\in J_{r_0}\cap[I_k^l,J_k^u]$ | $c_k^w t^o$ | Traverse a delivery location without unloading |
| 10 / wait unload II | $(d^{p,p}_{e,k,r_0},t)\to(d^{p,d}_{e,k,r_0},t)$ | $t\in J_{r_0}\cap[I_k^l,J_k^u]$ | $0$ | Finish the delivery passing transition |
| 11(1) / transfer I | $(o^{p,d}_{e,k,r},t)\to(ts_r,t)$ | $t\in I_r\cap[I_k^l,J_k^u]$ | $0$ | Enter a transfer state from a pickup-departure state |
| 11(2) / transfer I | $(i,t)\to(ts_r,t+t^{to}/2)$, $i\in\{l^{dc},l^{et}_{st}\}$ | $t\in I_r\cap[I_k^l,J_k^u]$ | $\tfrac12 c_r^{tr}t^{to}$ | First half of terminal handover |
| 12(1) / transfer II | $(ts_r,t)\to(o^{p,d}_{e,k,r},t)$ | $t\in I_r\cap[I_k^l,J_k^u]$ | $0$ | Leave a transfer state for a pickup-departure state |
| 12(2) / transfer II | $(ts_r,t)\to(i,t+t^{to}/2)$, $i\in\{l^{dc},l^{et}_{st}\}$ | $t\in I_r\cap[I_k^l,J_k^u]$ | $\tfrac12 c_r^{tr}t^{to}$ | Second half of terminal handover |
| 13 / unused | $(vo,t)\to(vd,t)$ | $t\in[I_k^l,J_k^u]$ | $0$ | Select an unused-vehicle route |

For ADR travel, departure states are the pickup/delivery departure states and $o_k^v$; arrival states are the pickup/delivery arrival states and $d_k^v$. LT travel additionally permits express terminals. Vehicle type, operating zone, location reachability and input arcs determine which pairs exist. The paper uses $c_r^{tr}$ for transfer costs in both the vehicle and package tables.

## Package arc families

These are the 15 package families in the same arc table. Their costs contribute to the package part of the objective, including the penalty on family 13.

| ID / family | Endpoints | Feasible departure time | Cost | Role |
| --- | --- | --- | --- | --- |
| 1 / starting | $(vo,t)\to(o^{p,a}_{e,r,r_0},t)$ | $t\in I_r$ | $0$ | Enter a package layer at a permitted pickup state |
| 2 / ending | $(d^{p,a}_{e,r,r_0},t)\to(vd,t)$ | $t\in J_r$ | $0$ | Exit the package layer at the table's stated delivery-arrival state |
| 3 / travel | $(i,t)\to(j,t')$ at permitted service/terminal states | $t\in[I_r^l,J_r^u]$; arrival on grid/in horizon | $c_r^{tr}(t'-t)$ | Package movement supported by vehicle carriage |
| 4 / loaded | $(o^{p,a}_{e,r,r},t)\to(o^{p,d}_{e,r,r},t+t^o)$ | $t\in I_r$ | $c_r^o t^o$ | Handle the package at its own pickup |
| 5 / unloaded | $(d^{p,a}_{e,r,r},t)\to(d^{p,d}_{e,r,r},t+t^o)$ | $t\in J_r$ | $c_r^o t^o$ | Handle the package at its own delivery |
| 6 / dwelling | $(i,t)\to(i,t')$ at permitted service/terminal states | $t\in[I_r^l,J_r^u]$, $t'>t$ | $c_r^{tr}(t'-t)$ | Retain package flow while waiting |
| 7 / wait pickup I | $(o^{p,a}_{e,r,r_0},t)\to(o^{p,p}_{e,r,r_0},t+t^o)$ | $t\in[I_r^l,J_r^u]$ | $c_r^o t^o$ | Pass through a pickup operation |
| 8 / wait pickup II | $(o^{p,p}_{e,r,r_0},t)\to(o^{p,d}_{e,r,r_0},t)$ | $t\in[I_r^l,J_r^u]$ | $0$ | Complete pickup passing |
| 9 / wait dropoff I | $(d^{p,a}_{e,r,r_0},t)\to(d^{p,p}_{e,r,r_0},t+t^o)$ | $t\in[I_r^l,J_r^u]$ | $c_r^o t^o$ | Pass through a delivery operation |
| 10 / wait dropoff II | $(d^{p,p}_{e,r,r_0},t)\to(d^{p,d}_{e,r,r_0},t)$ | $t\in[I_r^l,J_r^u]$ | $0$ | Complete delivery passing |
| 11(1) / transfer I | $(o^{p,d}_{e,r,r},t)\to(ts_r,t)$ | $t\in[I_r^l,J_r^u]$ | $0$ | Enter a pickup-side transfer state |
| 11(2) / transfer I | $(i,t)\to(ts_r,t+t^{to}/2)$, $i\in\{l^{dc},l^{et}_{st}\}$ | $t\in[I_r^l,J_r^u]$ | $\tfrac12 c_r^{tr}t^{to}$ | First half of terminal transfer |
| 12(1) / transfer II | $(ts_r,t)\to(o^{p,d}_{e,r,r},t)$ | $t\in[I_r^l,J_r^u]$ | $0$ | Leave a pickup-side transfer state |
| 12(2) / transfer II | $(ts_r,t)\to(i,t+t^{to}/2)$, $i\in\{l^{dc},l^{et}_{st}\}$ | $t\in[I_r^l,J_r^u]$ | $\tfrac12 c_r^{tr}t^{to}$ | Second half of terminal transfer |
| 13 / unserved | $(vo,t)\to(vd,t)$ | $t\in[I_r^l,J_r^u]$ | $\pi_r$ | Record an unserved package in the paper objective |
| 14 / carried through pickup | $(o^{p,a}_{e,r,r_0},t)\to(o^{p,d}_{e,r,r_0},t+t^o)$ | $t\in[I_r^l,J_r^u]$ | $0$ | Remain carried while another pickup is handled |
| 15 / carried through dropoff | $(d^{p,a}_{e,r,r_0},t)\to(d^{p,d}_{e,r,r_0},t+t^o)$ | $t\in[I_r^l,J_r^u]$ | $0$ | Remain carried while another delivery is handled |

Package travel and dwelling use origin/destination arrival and departure states plus express terminals. Own-order handling and carried-through handling are distinct family records even when endpoint coordinates coincide. The paper places the package ending endpoint at arrival state $d^{p,a}$. In the [C# implementation](../src/INPUT.md#interpretation-of-the-paper), the package reaches the sink after unloading.

The supported carriage set $A_r^\Phi$ comprises families 3--10, 14 and 15. Virtual start/end, transfer and unserved connectors lie outside this supported subset.

## Mapping to the C# builder

| Submission ID | Proof and code ID | Interpretation in [Network.cs](../src/Network.cs) |
| --- | --- | --- |
| 1–2 | 1–2 | Source and sink connectors. Each layer has one source and one sink across all admissible times. |
| 13 | 3 | One idle vehicle or unserved package option, with the appropriate cost. |
| 3 | 4 | Directed travel at the mode's speed. Exact decimal distance and speed determine the ceiling by integer quotient and remainder. Co-located transitions can change phase at the same time. |
| 4–5 | 5–6 | One vehicle can load or unload several boxes from the same original order in one handling interval. Co-located orders have separate operations. The delivery window constrains the start of unloading. |
| 6 | 7 | Dwell, including occupied waiting while another order transfers. |
| 7–10 | 8–11 | Two phases of passing a pickup or dropoff without performing that service. |
| 11–12 | 12–13 | Two zero-duration boarding markers after loading, or two timed halves of a terminal transfer. A vehicle can record several package exchanges at their common midpoint. |
| 14–15 | 14–15 | A box remaining aboard while other boxes are handled occupies capacity with zero additional package cost. |

The allowed directed links determine which LT terminal sequences can be traversed. ADR service is local to the assigned terminal. Regular delivery begins at the DC. A regular pickup specifies the return destination. Instant orders use an ADR within a zone or an ADR–LT–ADR chain across zones. Each transfer matches the sending and receiving vehicles to the same package, station and midpoint. A package cannot wait in unmodeled storage between handovers.

A road action ends at a customer approach (`a/site/…`), a terminal or a separate LT return state. Approach waiting does not choose an order. At a customer, a zero-time family 4 action selects the next specific operation and cannot lead directly to another road. An actual service or pass must complete first. The same selection resource appears for packages on board. A package begins at its private loading entrance. If later carried past its own pickup or delivery, it can use the pass phases without loading twice or exiting before unloading.

For a split order, `BoxHandling` creates one timed family 5 or 6 action on the vehicle for a single original order, operation type, site and interval. The vehicle incurs its handling cost once. Zero-duration actions in the same family identify the nonempty set of boxes involved. Each selected box has a matching action on its own layer. Loading also gives each selected box a family 12–13 boarding pair. Starting the timed operation commits all these choices.

Each handled box uses the common timed resource and a resource identifying that box on its carrier. Two vehicles can handle different boxes of the same order at the same time. Capacity applies separately to each vehicle, with one place for every box handled or remaining aboard. A box can stay aboard during a separate operation on other boxes from its own order through family 14 or 15.

After a customer operation, the vehicle and its remaining cargo wait at `d/site/…`. They may leave for another site or select a new operation directly at its start time. Only a drive from another site enters `a/site/…`. A terminal still allows return from a completed operation to its stop state.

In the paper's tables, each request has its own transfer state. The implementation lets packages share a vehicle's two timed halves at the same terminal with identical start, midpoint and end times. Both directions can use the same interval. Every package must independently satisfy its time windows and carrier assignments.

The package layer retains both timed halves and their costs. On a vehicle layer, families 12 and 13 reserve the two halves once. Between them, a sequence of zero-duration family 12 actions selects at least one package, recording sends before receipts. Each selected action charges the full transfer cost for that package on that vehicle. The timed vehicle halves and auxiliary links carry zero cost. For equation (13) at a terminal, the whole-order diagnostic counts both sends and receipts as transfer entries. The operational model marks the new leg on receipt.

Vehicle standby uses one-minute actions. When a transfer half lasts longer than one minute, the network offers a matching family 7 action for other packages aboard only where a vehicle layer has the corresponding handover resource. Dispatch requires that exact resource on the assigned vehicle's selected path.

A continuous visit permits one pass per original order, site and operation type. Only a positive-time movement to a different site starts a new visit. The [arc model](../pseudocode/ArcModel.pseudo) carries this restriction across time with a flag. Labels and integer checks track the same point identities. This operational assumption is additional to the arc table.

When passing a service point the implementation intersects the traveling package’s interval with the visited operation’s release and service window. The second passing phase must also fit. This restricts the broader package interval listed in the table.

The first vehicle half starts no earlier than release and pickup opening. The second starts at the midpoint. The latest allowed midpoint is `PickMax` under `pickup` and `DropMax` under `service`. Changing that bound can move it in either direction. Only `pickup` requires the vehicle's zero-duration boarding pair to remain inside the pickup window after loading. Both modes require the package to complete a terminal handover by `DropMax`. See the [case guide](../src/INPUT.md) for all timing conventions.

The [network procedure](../pseudocode/RoadNetwork.pseudo) and [data structures](../pseudocode/DataStructures.pseudo) use the proof family IDs. They follow the [input format](../src/INPUT.md) through layer construction, identification of shared resources and reachability filtering.
