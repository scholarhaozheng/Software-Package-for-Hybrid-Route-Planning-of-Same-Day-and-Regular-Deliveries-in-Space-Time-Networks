# Technical notes

## C# implementation

The C# implementation uses separate vehicle and package route pools with route-indexed product coupling. The carrier-flow formulation is specified in the pseudocode and is not implemented in full in the research solver. Module and equation references are in the [coverage map](COVERAGE.md), [source index](SOURCE_MAP.md) and [paper map](PAPER_MAP.md).

| Component | C# behavior | Technical consequence |
| --- | --- | --- |
| Search controller | Records unresolved nodes and stops at configured node and pricing-round limits | Restricted objectives are diagnostic values, not global bounds |
| Column loop | Compares column identities and retains the original pricing outcome | A stalled or incomplete pass leaves its node open |
| `GeneratingMasterProblem` | Checks primal availability, Theta/W integrality tolerances and valid fractional branch keys | Fractional coupling without a route-arc branch remains unresolved |
| Master coverage and paired sides | Vehicle-route coverage is service-based; pasDown aliases the corresponding pasUp Theta | The paper's vehicle-assignment row instead uses physical ownership |
| Linearized capacity row | Uses `capacity * B[pair,l]` on the RHS | Equation 28 also multiplies this term by the vehicle-route selection variable |
| Product inequalities | Two vehicle-service product rows are added only when the service-to-route A entry exists | The specification uses explicit carrier flow, package-arc projection and activated vehicle capacity |
| `GeneratingMasterProblemQ` | Continuous Theta and coverage inequalities `>= 1` in a quadratic companion | A feasible operational plan requires integral route selection and physical validation |
| Vehicle-pricing dual context | Constructs and solves a pricing model for each current vehicle-route ID | Sharing a model across route IDs and aggregating their coupling duals changes the pricing objective |
| Vehicle branches | Resolve the stored space-time-pair key and constrain its matching variables in pricing and support models | Each restriction applies to all arcs matching the stored pair |
| Pricing variable indexes | Each model owns separate arc-to-variable dictionaries | A package constraint cannot reuse a variable from an earlier vehicle model |
| Package pricing | Uses owner-specific arc coefficients, selects one paired package route and preserves the pricing objective separately from support | Reduced-cost decisions use the pricing solve, with support checked separately |
| Candidate paths | Require one source-to-sink chain per owner, consuming every selected arc | Branches, isolated cycles and reverse-time arcs leave pricing incomplete |
| Dynamic handoff | Keeps the initial arc model and its own Y/Z maps together; activates a candidate only after an eligible solve | The starting point remains the arc-model plan, not a reconstruction of the split-master mixture |
| Dynamic commitments | Preserve started actions and accepted service; distinguish virtual connectors from executed actions | Idle vehicles can depart later; failed candidate construction or solves retain the active model |
| Dynamic ordering | Selects all eligible arrivals by submission time | Arrival processing is independent of file order |
| Coordinate cost helper | Truncated Euclidean distance supplies both duration and cost | Road-based travel times require a different input cost/duration function |
| Fixed-route input | Static/dynamic arc builder reads `file220501_12/FixedRouteTransit_*.txt` | Resolve these files alongside the selected case |
| Reporting and wrappers | Check incumbent availability and remove the current fragment's raw linear penalty contribution | Service counts and penalty adjustments use the current fragment |

The C# master uses service-based vehicle coverage, incomplete product rows and a fixed class capacity of four; its capacity RHS is not route-selection activated. The direct arc model uses service-product coupling. Dynamic carrier continuity and onboard-package state depend on that model's fragment and assignment rows. Vehicle pricing has no per-vehicle duty-limit input. The [pseudocode](../pseudocode/README.md) specifies physical ownership, activated capacity and dynamic carrier state.

Research-code compilation and regression checks are described in [BUILD.md](BUILD.md) and [validation results](../validation/RESULTS.md).

The batch input loader reads TS/RS preferences for the initial orders. Dynamic pickup IDs require entries in both preference maps; the controller rejects a candidate with missing or invalid preferences and keeps the active model. The dynamic coordinate file does not supply these preferences.

The specification includes physical-vehicle ownership, duty limits and inherited branches. It defines segment-level carrier assignment with the fixed carrier-flow model in [MODEL.md](MODEL.md). Whole-order service products alone can admit unsupported package movement and cannot distinguish successive carriers of a transferred order. The shared arc/master constraints therefore require exact package-arc projection, legal carrier continuity, vehicle-action activation and capacity. The carrier-flow formulation differs from both the paper's product rows and the C# model.

The [network catalog](../specs/NETWORK_RULES.md) lists all 13 vehicle and 15 package arc families. The C# builder groups records into seven categories; its `tsopdown` and `tsopup` construction branches are empty. Transfers use matching pickup-end/delivery-start states and flow coupling. The paper's package-ending arc starts at the delivery-arrival state, whereas the C# delivery fragment ends after handling. The paper also assigns zero cost to carried-through package handling, while the C# catalog uses duration-based costs for these records. Endpoint and cost conventions must match the chosen model when constructing or validating routes.

`paper_unit` counts one unit per order. `source_RS_unit` follows the C# `RS` coefficient: a no-sharing order occupies the full capacity of its current vehicle, while a shared order occupies one unit. This coefficient depends on the physical carrier when capacities differ. Input validation rejects unsupported load policies.

## Solve scope and stopping

The C# route-indexed formulation changes coupling rows when a vehicle route is added. In the specification, carrier rows instead come from the complete epoch catalogs and remain fixed during column generation. Both pricing families compute reduced cost from the same raw duals and sparse row coefficients. For a minimization LP, a `<=` row has a nonpositive raw dual; a vehicle capacity coefficient of `-Cp * B` contributes `+Cp * B * Pi` to reduced cost.

A pass without improving candidates terminates that decomposition pass. Objectives and solver bounds apply to the model being solved. Both route weights and carrier flows must be integral, and the resulting physical plan must pass validation. If carrier flow is fractional but no route-arc branch is available, a restricted integer solve may improve the incumbent while the search node remains unresolved. `GeneratingMasterProblemQ.pseudo` specifies this integer solve with the same carrier constraints; the C# class of the same name implements a continuous quadratic model.

The branching specification filters inherited columns and constrains future pricing. A failed pricing, pool-repair or branch step leaves an explicit unresolved node; an empty restricted pool is not proof of full-node infeasibility. Time and iteration limits return the best validated plan with the termination reason. A shared budget caps every nested solve. Batch variants are applied before input loading and passed unchanged into dynamic execution.

## Dynamic state and experiments

The periodic-update specification carries executed and in-progress commitments, accepted orders, vehicle positions and onboard packages into the next epoch. A residual solution is validated against those boundary conditions before its committed prefix is assembled; the resulting full plan is then validated. The selected model carrier assignment is preserved through extraction. Local path checks do not call global plan validation. Full-plan costs include committed cost once, and completed orders remain in the historical registry after leaving residual demand. An unsuccessful update keeps the previous feasible plan in operation.

Experiment records must identify the source version, solver configuration, input files, TS/RS flags and figure data. A case name alone is insufficient: different TS/RS flags define different service conditions. The two example applications use synthetic inputs to test route feasibility and dynamic updates; their results are separate from the paper's experiments.

See [validation results](../validation/RESULTS.md) for build commands, executed checks and example outputs.
