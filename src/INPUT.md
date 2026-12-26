# LT and ADR case files

Supply a text file containing your own network, fleet and orders. Use `--inspect` to check the network without starting an optimizer.

[Cargo.cs](Cargo.cs) reads optional cargo decisions and uses [Input.cs](Input.cs) to validate the original case. [Network.cs](Network.cs) builds a fresh layer for every physical vehicle and every visible package. A leg is a continuous portion of a package journey assigned to one physical vehicle.

## Record format

Use one whitespace-separated record per line. Blank lines and everything following `#` are ignored. Keywords and identifiers are case-sensitive. Identifiers may contain ASCII letters, digits, hyphens and underscores. Each record must have exactly the fields shown. Use a decimal point for rates, speeds, distances and weights. Time values, capacities, ranks and search limits are integers.

```text
case depot horizon handling transfer pre period delay etaK etaR transferWindow
limits maxPaths maxStates maxRounds maxNodes seconds
stop id rank open close
site id zone
speed mode distancePerMinute
link mode from to distance
vehicle id mode home capacity duty startMin startMax endMin endMax travel handling wait pass
order id class from to release pickMin pickMax dropMin dropMax travel handling penalty
cargo orderId decision units
```

Declare one `case`, one `limits`, at least one terminal, one vehicle and one order. Use distinct physical location IDs. Vehicle and order IDs must be unique across both kinds of layer. The depot is created by the `case` record and each terminal by its `stop` record. Only add `site` rows for additional customer locations.

Enter one `vehicle` record for each physical truck (`LT`) and robot (`ADR`). The records determine fleet size and the number of robots assigned to each terminal.

### Optional cargo inspection

Each original `order` is one standard package by default. An operator can add one `cargo` line for that order anywhere in the same file. The operator checks eligibility, decides whether the goods can be split and supplies the count of valid modular packages. The program does not infer a packing plan from dimensions or weight.

| Decision | Required units | Effect before routing |
| --- | --- | --- |
| `standard` | 1 | Preserve the order and its original ID. Omitting the line has the same effect. |
| `split` | Integer of at least 2 | Replace a divisible oversized request with the indicated number of standard packages. |
| `unsplittable` | 0 | Reject an oversized request that cannot be divided into valid packages. |
| `perishable` | 0 | Reject perishable goods. |
| `special` | 0 | Reject goods that require specialized handling. |

A split creates a distinct ID for each box and stores the original order ID separately. Generated suffixes skip existing order, vehicle and location IDs, including the IDs of rejected requests. Each box inherits the class, origin, destination, release, windows, rates and **full per-package penalty**. Each has its own layer and carrier legs. Boxes from the same order may travel on different vehicles and can be served or refused separately. The parent contributes no additional demand or penalty.

A vehicle can load several boxes from one order together at the same site, or unload them together. Each operation takes one `handling` interval. Separate visits, different orders and different vehicles each require their own operations. When two robots share an order, each spends one interval on its own group of boxes, and these intervals can overlap. **Capacity counts boxes** throughout the route.

The local event log records `CARGO_SPLIT` with the original ID, count and generated IDs. A rejection emits one `CARGO_REJECT_NOTIFY` with the original ID and reason. This event is available to the calling application for customer notification. The parser sends no external message. Rejected requests never enter the order pool and incur no routing penalty. A valid input can therefore yield an empty pool if all requests fail inspection.

Unknown order references, duplicate decisions, unsupported decisions and inconsistent counts are input errors. The preprocessor validates the original case and all inspection records before emitting events.

### Grid, planning and search

| Field | Meaning and constraints |
| --- | --- |
| `horizon` | Last minute on the inclusive grid from 0 through the horizon. Use a positive integer below 536870911. |
| `handling`, `transfer` | Positive durations no longer than the horizon. Each vehicle handles one original order at a time, with no preloading. Packages may share a terminal handover. The transfer duration must be even so each half falls on the integer grid. |
| `pre` | Positive advance planning time. The preplanning epoch is at minute `-pre`. Negative release times are allowed. |
| `period`, `delay` | Positive replanning interval no longer than the horizon. Implementation delay is at least zero and strictly less than the interval. |
| `etaK`, `etaR` | Nonnegative weights on total vehicle cost and total package cost. At least one must be positive. The package weight also scales the unserved penalty. |
| `transferWindow` | Choose `pickup` or `service`. The difference is described under terminal handovers below. |
| `limits` | Five positive bounds in order for candidate paths, search states, pricing rounds, search nodes and time in seconds. These govern search effort. They do not change capacities, time windows or travel times. |

### Places, links and vehicles

* Each `stop` has a positive ordering hint (ties allowed) and an inclusive operating window. It is the home terminal of its own zone. Each customer `site` names an existing stop as its zone.
* Use mode `LT` or `ADR` and declare a positive speed for each mode in use. Give each allowed directed link once per mode. Distances must be finite and positive, in the same units used for speed. The parser reads speeds and distances as positive decimal text, allowing a signed base-ten exponent. The exponent and adjusted power must fit signed 32-bit integers. It rounds the exact distance-to-speed ratio up by integer division. Travel time must be below 536870911 minutes. Cost rates still use floating point. A missing link supplies no direct movement. Include a separate reverse link when needed. The input supplies road distances between actions. The parser does not run a shortest-path algorithm or infer coordinates.
* An LT leaves the depot and returns to it. Directed links and terminal windows allow visits in either rank order, including revisits. A returning LT may unload several collections at the depot. It cannot start a second tour. A service operation must be at the vehicle’s actual location.
* An ADR starts and ends at its assigned terminal. It may return there between jobs and serve customers only within its home zone. A link alone cannot authorize an out-of-zone visit.
* Each vehicle has positive capacity in package units and a nonnegative maximum duty in minutes. The two windows bound the start and end connectors on the grid. A vehicle can dwell after entering its route or before ending it. A completed tour cannot be extended by adding past standby at a later decision epoch. The earliest departure cannot exceed the latest return. Duty includes travel, service, waiting and handovers. It is checked on the complete path by the model and execution checks.
* The last four vehicle fields are nonnegative per-minute travel, handling, dwelling and passing rates. Terminal transfer rates are specified by the package.

### Orders and carrier legs

`regular` orders must originate at the depot. `regular_pickup` orders start at a customer site and end at its own terminal or the depot. Both regular classes must be released by `-pre`. `instant` orders have non-depot endpoints and release times strictly between `-pre` and `horizon`. Each pickup and delivery window is inclusive and within the grid. The pickup lower bound cannot exceed the delivery upper bound. Loading cannot start before release. A late submission still has a nonphysical refusal choice even if the pickup window has closed.

| Class and geography | Ordered legs |
| --- | --- |
| Regular delivery | LT from the depot to the destination terminal, then the destination ADR |
| Regular pickup returning to the depot | Origin ADR to its terminal, then LT to the depot, ending after depot unloading |
| Regular pickup ending at the home terminal | Origin ADR from customer to terminal, ending after unloading. Use only if this is the specified completion point. |
| Same-zone instant | One ADR from origin to destination |
| Cross-zone instant | Origin ADR to its terminal, LT between terminals, then destination ADR |

Leg keys use the form `orderId/legIndex` with zero-based indices. For a split order, `orderId` here identifies the individual box. A package keeps a single layer throughout. Changing carriers requires a matched handover at the intervening terminal. Each box occupies one unit of capacity on its carrier's supported actions. The last three order fields are nonnegative travel and handling rates and a strictly positive penalty. Each refused box uses one unserved path and incurs its penalty once. An accepted box must remain served during replanning.

A terminal endpoint implies no later warehouse trip in this planning horizon.

## Actions and costs

The following IDs refer to **Table 3 of the SAGE proof**. The submitted manuscript placed the unused and unserved choices at ID 13. Its IDs 3 through 12 correspond to proof IDs 4 through 13. Use the family symbols when comparing versions.

| Proof ID | Vehicle action | Package action | Cost before objective weights |
| --- | --- | --- | --- |
| 1, 2 | Start, return | Start pickup, finish delivery | Zero |
| 3 | Unused vehicle | Unserved package | Zero for a vehicle, one penalty for the box |
| 4 | Travel | Travel | Respective travel rate times duration |
| 5, 6 | Load, unload | Own pickup, own delivery | Vehicle handling rate times duration once per operation, plus the corresponding package handling charge for each box handled |
| 7 | Dwell | Remain aboard | Vehicle wait rate or package travel rate times duration |
| 8, 10 | First phase of passing a pickup or dropoff | Same passing movement | Vehicle pass rate or package handling rate times handling duration |
| 9, 11 | Complete the passing movement | Complete the passing movement | Zero time and cost |
| 12, 13 | Transfer I and II | Transfer I and II | Zero for the initial pickup transition. Terminal transfers cost each package's travel rate times the full transfer duration on each of its two vehicles and its package layer. |
| 14, 15 | Corresponding vehicle action is 5 or 6 | Remain aboard while other boxes are loaded or unloaded | Zero package cost, with capacity still occupied |

Each layer has one source `S` and one sink `T` across all possible times. The unused and unserved alternatives each have one representative connector. Other states distinguish physical place, minute, service identity and phase. A positive handling duration separates arrival and departure. Same-site movement may take zero minutes only between distinct phases. Pickup marking uses two zero-time transitions immediately after loading. The first is a real transfer-I entry into the initial leg. Neither changes the carrier. Completed operations at the same customer share a departure state. Road travel and approach waiting identify the physical location. A zero-minute family 4 action selects the operation when it begins. At a customer, a vehicle must handle or pass an operation before driving onward. A package already on board can pass its own pickup or delivery point. Only the private first entrance permits its loading and only actual unloading permits completion. During a continuous visit, each original order's pickup and delivery can each be passed at most once. Only travel to another site resets this restriction. This is an operational convention for distinguishing a pass from repeated waiting. Dispatch and return at the DC use separate states.

The supported package actions in equation (17) are proof families 4–11, 14 and 15. Their resource keys identify the corresponding physical action, mode, start and end. An aboard package uses its carrier's resource while other boxes are handled or the vehicle waits at a terminal. Replanning preserves the full set of boxes in a loading or unloading operation that has started. There is no implicit terminal storage. The graph records weights and compatible actions separately. Selecting actual carriers and enforcing aggregate load requires the coupled model.

### Terminal handovers

Several packages may transfer together in either direction when the terminal, start, midpoint and end coincide. Each participating vehicle stays for both halves. Each package keeps its own transfer key comprising the box ID, sending leg index, terminal and midpoint minute. Every key must match one sender, one receiver and the package path. Sharing the interval requires no common parent order.

The vehicle records outgoing packages before incoming packages at the midpoint. The receiver marks each new leg there. These selections take zero time, so one transfer duration counts toward vehicle duty. Each package still incurs its own transfer cost on all three layers. Other packages aboard either vehicle use the corresponding waiting resources. Inventory must remain within capacity before and after the exchange. A vehicle cannot use an outgoing transfer at a later midpoint to offset an earlier overload. Once the first half starts, replanning preserves the entire exchange.

* In `pickup` mode, both vehicle half-actions must **start** within the order's pickup window, as in the proof table. This also applies to the zero-duration pair immediately after loading. A short pickup window can exclude every later transfer or even the initial boarding marker.
* In `service` mode, the latest vehicle handover midpoint is `DropMax` instead of `PickMax`. Either deadline can be earlier. The extra pickup-window check on the vehicle's boarding pair is omitted. In both modes loading must start within the pickup window and the package must finish a terminal handover by `DropMax`.

The terminal must be open for the full operation. Vehicle availability and package release also apply. The model maintains separate leg assignments because a single whole-order indicator cannot specify the carrier on both sides of a transfer.

### Interpretation of the paper

The graph makes the service and transfer phases explicit, including terminal and co-located operation states implicit in equations (2)–(4). The delivery window constrains **when unloading starts**. The package reaches the sink after unloading finishes, and the vehicle must still be able to return. The proof's package ending row names the arrival state. Here the explicit unload action records its cost and capacity exactly once before the end connector. The full handling action must fit within the horizon.

Vehicle standby advances in one-minute steps. After completing a customer operation, a vehicle waits in the departure state until it drives away or starts the next operation there. Longer package waits at terminals match the selected carrier's transfer halves while the package stays aboard.

Supply travel links, fleet, windows, search limits and penalties explicitly. The program does not infer them from the reported study.
