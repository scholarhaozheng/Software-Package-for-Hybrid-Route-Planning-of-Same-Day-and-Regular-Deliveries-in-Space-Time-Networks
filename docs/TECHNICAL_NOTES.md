# Technical notes

## C# implementation

The C# implementation uses separate vehicle and package route pools with route-indexed coupling variables and constraints. The table identifies differences from the paper and pseudocode. Module and equation references are in the [coverage map](COVERAGE.md), [source index](SOURCE_MAP.md) and [paper map](PAPER_MAP.md).

| Component | C# behavior | Technical consequence |
| --- | --- | --- |
| `Program` root stopping branch | Assigns `soluLB = 104` after a companion-master solve | This value acts as a fixed cutoff; it has no lower-bound derivation |
| Column loop | Can stop when consecutive `CostDic` value sequences match | Equal costs do not establish identical columns or complete pricing |
| `GeneratingMasterProblem` | Continuous Theta/W; exact 0/1 comparisons; route-indexed coupling; class capacity fixed at 4 | The specification uses explicit integrality tolerances and vehicle-specific capacities |
| Master coverage and paired sides | Vehicle-route coverage is service-based; pasDown aliases the corresponding pasUp Theta | The paper's vehicle-assignment row instead uses physical ownership |
| Linearized capacity row | Uses `capacity * B[pair,l]` on the RHS | Equation 28 also multiplies this term by the vehicle-route selection variable |
| Product inequalities | Two vehicle-service product rows are added only when the service-to-route A entry exists | The specification uses explicit carrier flow, package-arc projection and activated vehicle capacity |
| `GeneratingMasterProblemQ` | Continuous Theta and coverage inequalities `>= 1` in a quadratic companion | A feasible operational plan requires integral route selection and physical validation |
| Vehicle-pricing dual context | Constructs and solves a pricing model for each current vehicle-route ID | Sharing a model across route IDs and aggregating their coupling duals changes the pricing objective |
| Vehicle branch list | `veh_BB_info_subpro` is stored but not translated into vehicle pricing constraints | Child pool filtering does not also constrain future generated vehicle routes |
| Package pricing | A pricing solve is followed by a support-route solve with changed objective; returned objective is used by dispatch | The stop flag compares different objectives; the specification stores the pricing and support results separately |
| Dynamic handoff | Starts from `myModel_sta` and its Y/Z maps | The final split-master Theta mixture is not reconstructed as the dynamic starting plan |
| Dynamic commitments | Arc choices with arrival time at or before implementation time are fixed | In-progress movement needs an explicit commitment interface, illustrated in the dynamic example |
| Dynamic ordering | Processing stops at the first future submission | Arrival files must be chronological |
| Coordinate cost helper | Truncated Euclidean distance supplies both duration and cost | Road-based travel times require a different input cost/duration function |
| Fixed-route input | Static/dynamic arc builder reads `file220501_12/FixedRouteTransit_*.txt` | Resolve these files alongside the selected case |
| Reporting and wrappers | Some paths assume an incumbent, exact selected values and nonempty route endpoints | Check status and path structure before using exported metrics |

The specification retains physical-vehicle ownership, duty limits and inherited branches. It completes segment-level carrier assignment with the fixed carrier-flow model in [MODEL.md](MODEL.md). Whole-order service products alone can admit unsupported package movement and cannot distinguish successive carriers of a transferred order. The shared arc/master constraints therefore require exact package-arc projection, legal carrier continuity, vehicle-action activation and capacity. These constraints and the derived pricing expressions are specification choices, not claims about the existing C# or algebraic equivalence to the paper's product rows.

The [network catalog](../specs/NETWORK_RULES.md) lists all 13 vehicle and 15 package arc families. The C# builder groups records into seven categories; its `tsopdown` and `tsopup` construction branches are empty. Transfers use matching pickup-end/delivery-start states and flow coupling. The paper's package-ending arc starts at the delivery-arrival state, whereas the C# delivery fragment ends after handling. The paper also assigns zero cost to carried-through package handling, while the C# catalog uses duration-based costs for these records. Endpoint and cost conventions must match the chosen model when constructing or validating routes.

Capacity conventions are explicit. `paper_unit` counts one unit per order. `source_RS_unit` follows the retained C# `RS` coefficient: a no-sharing order occupies the full capacity of its current vehicle, while a shared order occupies one unit. This coefficient depends on the physical carrier when capacities differ. The paper's unit-count equation and the C# sharing switch are therefore documented separately. Input validation rejects unsupported load policies instead of ignoring a sharing flag.

## Solve scope and stopping

The C# route-indexed formulation changes coupling rows when a vehicle route is added. In the specification, carrier rows instead come from the complete epoch catalogs and remain fixed during column generation. Both pricing families compute reduced cost from the same raw duals and sparse row coefficients. For a minimization LP, a `<=` row has a nonpositive raw dual; a vehicle capacity coefficient of `-Cp * B` contributes `+Cp * B * Pi` to reduced cost.

A pass without improving candidates terminates that decomposition pass. Restricted objectives and solver bounds retain their model scope. The controller does not report an unverified global bound. Both route weights and carrier flows must be integral, and the resulting physical plan must pass validation. If carrier flow is fractional but no route-arc branch is available, a restricted integer solve may improve the incumbent while the search node remains unresolved. `GeneratingMasterProblemQ.pseudo` retains its source-aligned filename but specifies this integer solve with the same carrier constraints; it does not certify the C# quadratic companion.

The branching specification filters inherited columns and constrains future pricing. A failed pricing, pool-repair or branch step leaves an explicit unresolved node; an empty restricted pool is not proof of full-node infeasibility. Time and iteration limits return the best validated plan with the termination reason. A shared budget caps every nested solve. Batch variants are applied before input loading and passed unchanged into dynamic execution.

## Dynamic state and experiments

The periodic-update specification carries executed and in-progress commitments, accepted orders, vehicle positions and onboard packages into the next epoch. A residual solution is validated against those boundary conditions before its committed prefix is assembled; the resulting full plan is then validated. The selected model carrier assignment is preserved through extraction. Local path checks do not call global plan validation. Full-plan costs include committed cost once, and completed orders remain in the historical registry after leaving residual demand. An unsuccessful update keeps the previous feasible plan in operation.

Experiment records must identify the source version, solver configuration, input files, TS/RS flags and figure data. A case name alone is insufficient: different TS/RS flags define different service conditions. The two example applications use synthetic inputs to test route feasibility and dynamic updates; their results are separate from the paper's experiments.

See [validation results](../validation/RESULTS.md) for build commands, executed checks and example outputs.
