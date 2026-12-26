# Paper model and method interfaces

The [LT–ADR project](../src/README.md) represents vehicle and package movements on separate space-time layers. Dispatch couples each uninterrupted package leg to a physical carrier. The static comparisons examine how the product constraints behave with one service indicator per leg or one indicator across all legs of a box. The [equation map](PAPER_MAP.md) lists the interpretation of all 40 equations and the [coverage map](COVERAGE.md) links the algorithms to code.

## Orders, states and arcs

At decision epoch $e$, $R_e$ contains the available package service units and $K$ the physical vehicles. A standard order supplies one unit. After a declared split, each box has its own index $r$ and retains the original order ID. The whole-order diagnostic follows one such unit across all its legs. The catalogs $A_{e,k}$ and $A_{e,r}$ contain legal vehicle and package arcs. An arc retains its full index $((i,t),(j,t'))$, including point type, complete point identifier, service state and time. Road arrivals and approach waits identify a physical site. A zero-time action selects a specific operation when it begins. Pickup, unloading and pass phases carry the order identity. A customer arrival has no outgoing drive until one such phase finishes. The [network rules](../specs/NETWORK_RULES.md) describe co-located operations and returns.

Source/end connectors, travel, handling, waiting and transfer arcs express their respective time windows and costs. The [network rule catalog](../specs/NETWORK_RULES.md) lists all 13 vehicle and 15 package arc families with endpoints, windows and costs, and maps them to [Network.cs](../src/Network.cs). Family numbers follow the corrected proof in the program and pseudocode. The catalog also gives the submission numbering.

Table 3 gives a handling duration for a package. The implementation lets one vehicle load or unload several boxes from the same original order in one interval at a site. Each vehicle counts its own interval, and different original orders require separate operations. Each box occupies one capacity unit. At a terminal, packages from different orders may share the same handover interval. A vehicle uses two timed halves and records the individual sends and receipts at their common midpoint. Each package retains its own transfer state and two halves. Sharing the vehicle interval can change which schedules fit within the duty limit.

## Arc-flow model and equations 5–17

The objective is

$$
\min Z=\eta^K\sum_{k\in K}\sum_{((i,t),(j,t'))\in A_{e,k}}
c^k_{i,t,j,t'}y^k_{i,t,j,t'}
+\eta^R\sum_{r\in R_e}\sum_{((i,t),(j,t'))\in A_{e,r}}
c^r_{i,t,j,t'}y^r_{i,t,j,t'}.
$$

The zero-cost unused-vehicle arc and the package refusal arc with penalty $\pi_r$ are complete alternatives. The weighted objective trades off service and cost. Once a package is accepted, the controller disables its refusal option.

For a set $H$ of boxes loaded or unloaded together on vehicle $k$, the duration is $t^o$. The weighted handling cost is $\eta^K c_k^o t^o + \eta^R t^o \sum_{r\in H} c_r^o$. Boxes that remain aboard throughout the operation occupy capacity and incur zero additional handling cost.

For a set $B$ of packages exchanged in one interval, a participating vehicle $k$ incurs transfer cost $t^{\mathrm{to}}\sum_{r\in B_k}c_r^{\mathrm{tr}}$, where $B_k$ contains the packages it sends or receives. Its duty increases by $t^{\mathrm{to}}$ once. Each package incurs its own cost on its package layer. With one sender and one receiver per package, the weighted transfer cost across all layers is $(2\eta^K+\eta^R)t^{\mathrm{to}}\sum_{r\in B} c_r^{\mathrm{tr}}$. Packages remaining aboard use the matching waiting resources.

| Equations | Role in [DirectModel](../src/DirectModel.cs) |
| --- | --- |
| 6–8 | Vehicle unit flow from a single source to a single sink, with balance at every intermediate state |
| 9–12 | Package unit flow across all legs, with conservation at both phases of a transfer |
| 13 | Each physical resource aggregates the load of all package actions assigned to a vehicle. An unused action supplies zero capacity. |
| 14 | A vehicle's elapsed duty includes travel, service, waiting and handovers. |
| 15–16 | Both vehicle and package arc decisions are binary. |
| 17 | Carriage requires a physical action for travel, waiting, passes, service and carried-through handling. |

P1 runs only in the [static comparisons](../pseudocode/GeneratingMasterProblemQ.pseudo). Its operational version matches each leg, transfer party and handling event. It bounds vehicle inventory at every change time, combining all sends and receipts at a common midpoint. The [network rules](../specs/NETWORK_RULES.md) describe the supported subset. The whole-order diagnostic omits these additional P1 rows to isolate the consequences of the printed product. The route diagnostic uses the same operational path generator, so its vehicle pool still consists of admissible individual routes.

For (8), (12), (35) and (40), the program includes all incident arcs at each internal state, including the first incoming and last outgoing connectors. A literal restriction to the movement subset would disconnect the boundary terms from the internal balances. Both static comparisons and route searches use this interpretation.

During one visit the vehicle and each package can pass a given original order's pickup or delivery point at most once per operation type. Movement to another site resets the restriction. It applies even to whole-order diagnostics. This operational rule can change feasible paths and waiting costs. The printed arc table supplies durations and windows but gives no explicit visit counter.

## Split-route master and equations 18–31

A vehicle column $l\in L_k$ belongs to physical vehicle $k$. A package column $q\in Q$ carries package coverage $d_{q,r}$ and arc-incidence coefficients $b_{q,i,t,j,t'}$. The master minimizes

$$\eta^K\sum_{l\in L}c_lx_l+\eta^R\sum_{q\in Q}c_qx_q,$$

with package coverage and physical-vehicle ownership rows

$$
\sum_{q\in Q}d_{q,r}x_q=1\quad(r\in R_e),\qquad
\sum_{l\in L}g_{l,k}x_l=1\quad(k\in K).
$$

Here $g_{l,k}=1$ exactly when $l\in L_k$, including a vehicle's unused route. The program gives the unserved alternative $d_{q,r}=1$ for its owner's choice row in (19) and (23). It has no leg, physical service event or load. This makes coverage a decision for each eligible unit. Cargo rejected before routing has no row and incurs no routing penalty. In the paper's product formulation, the nonlinear master couples the vehicle's service indicator to the selected package incidence. Equations 25--27 linearize

$$
w^r_{l,i,t,j,t'}=d_{l,r}x_l
\left(\sum_qb_{q,i,t,j,t'}d_{q,r}x_q\right)
$$

and equation 28 limits its sum by the selected vehicle route's capacity. These products alone do not require a served package arc to have a carrier when all vehicle-service indicators are zero. A whole-order service indicator also does not identify which vehicle carries each segment of a transferred order.

In [RouteMaster](../src/RouteMaster.cs), each package column covers one complete path. Operational coupling replaces the whole-order indicator with one service indicator per uninterrupted leg. Equality rows match each served leg, both parties to a transfer and each box selected for loading or unloading. Capacity rows combine every load on the same physical action.

P2 multiplies the load and available capacity by the same binary vehicle choice. P3 uses three product inequalities with continuous choices and W. Integer recovery restricts both to binary. On a common pool, P2 and the integer restriction of P3 target the same integer points. The dispatch controller separately [checks](../src/Execution.cs) the selected routes and objective. See the [comparison modes](../src/README.md#entry-and-build) for the differences between the static models.

## Product rows and pricing

For [P1](../pseudocode/ArcModel.pseudo), the whole-order reading of (13) multiplies the package action by the sum of that vehicle's entries into transfer states for the order. The sum may include both a boarding and a later handover. The operational reading uses the entry marking the start of the corresponding leg. Matching service, synchronized events and bounded onboard inventory are additional physical restrictions. They can change the feasible set. The product alone can vanish when there is no carrier.

In [P2 and P3](../pseudocode/GeneratingMasterProblem.pseudo), let $u$ be a leg in operational mode or a complete package service unit in the whole-order diagnostic. Let $a$ be a resource from the carried-action catalog of $u$. Define $U_{ua}=\sum_q B_{q,ua}x_q$ using the package path's incidence on that resource for that unit. The vehicle path's **service** incidence $d_{lu}$ records whether it marks the unit, and its **action** incidence $b_{la}$ records whether it uses the resource. These need not agree. P2 uses binary service incidence even for the whole-order diagnostic, where P1 may count multiple entries.

P2 enforces (21) as $\sum_u d_{lu}x_l U_{ua}\le Cp_l b_{la}x_l$. Equation (28) uses the same right-hand side. The linear model stores each row with the following orientation and raw dual name.

| Equation | Row | Dual |
| --- | --- | --- |
| 25 | $U_{ua}-W_{lua}\ge 0$ | $\gamma_{lua}$ |
| 26 | $d_{lu}x_l-W_{lua}\ge 0$ | $\beta_{lua}$ |
| 27 | $W_{lua}-d_{lu}x_l-U_{ua}\ge -1$ | $\alpha_{lua}$ |
| 28 | $Cp_l b_{la} x_l-\sum_u W_{lua}\ge 0$ | $\lambda_{la}$ |

For $d_{lu}=0$ the product must be zero. The builder omits this block and extends its prices by zero. For $d_{lu}=1$ it retains all three inequalities even at $b_{la}=0$, including resources absent from the current package pool. The capacity row counts each physical resource once per vehicle route. Binary choices force the exact product, while fractional choices satisfy its linear relaxation. Fractional leg and event equalities do not guarantee an executable assignment. Only a validated integer plan can be applied.

For operational service event $h$, the equality is selected vehicle incidence minus selected package incidence equal to zero, with dual $\rho_h$. Its events are leg assignments, sends, receipts and handling actions. Write $H(j)$ for events of column $j$, $D(l)$ for retained product indices $(u,a)$ of vehicle route $l$, and $P(q)$ for the carried unit-resource pairs of package route $q$. With choice duals $\epsilon_k$ and $\tau_r$, the two actual matrix prices in a given LP are

$$
\begin{aligned}
\bar c_l &= \eta^K c_l-\epsilon_{k(l)}-\sum_{h\in H(l)}\rho_h
 +\sum_{(u,a)\in D(l)}(\alpha_{lua}-\beta_{lua})
 -\sum_a Cp_l b_{la}\lambda_{la},\\
\bar c_q &= \eta^R c_q-\tau_{r(q)}+\sum_{h\in H(q)}\rho_h
 +\sum_{(u,a)\in P(q)}\sum_l(\alpha_{lua}-\gamma_{lua}).
\end{aligned}
$$

The [vehicle score](../pseudocode/SubProblemGeneratorVeh.pseudo) written in (32) weights the alpha and beta terms by action use, whereas the column coefficients in (26) and (27) depend on service. The [package score](../pseudocode/SubProblemGeneratorPas.pseudo) in (37) gates the coverage and product terms by the target pickup indicator. Neither printed score contains the extra service equalities. Idle and refusal connectors have choice coefficients in the matrix even though the printed dispatch or pickup indicator is zero. The program records both scores.

## Pricing, branching and stopping

Each vehicle search starts with shared row prices. The current matrix has no route-specific product or capacity rows for a new vehicle path. Each package search uses two weight functions. The [pricing coordinator](../pseudocode/GeneratingSubProblem.pseudo) puts candidate routes and their rows into a probe LP with candidate upper bounds zero. Its objective must agree with the base LP. [RouteMaster](../src/RouteMaster.cs) compares the reconstructed reduced costs with $c-A^\top\Pi$ and the solver's reduced costs from the same solve.

Each pricing round groups candidate routes outside the current pool by owner. Within each group, either score can propose its minimizer if the score falls below the negative tolerance threshold. Compatible support paths may join the trial regardless of score. In the absence of proposals a complementary release tests the larger domain. Reoptimization measures actual improvement. Probe duals can be nonunique and bounded enumeration can miss paths. Neither a score nor a restricted objective certifies global optimality.

[Branching](../pseudocode/Branching.pseudo) uses action marginals and filters both inherited and new paths. It considers the timed handover halves and the individual sends and receipts, skipping the auxiliary links between midpoint choices. Failed solves, unfinished work and fractional products without an available branch can leave the search unresolved even when a feasible incumbent exists.

## Initialization and dynamic epochs

[Paths.Domain](../pseudocode/A_B_generator.pseudo) constructs a finite candidate domain. It seeks carriers for package paths and complete packages for a vehicle's marked legs. Each new match can trigger a final search for carriers on other legs. Subsequent rounds can retry unpaired vehicles. The candidates remain separate columns. No search guarantees that all compatible paths are present. The [node controller](../pseudocode/Program.pseudo) starts with permitted idle and refusal choices and surviving seed paths. It can expand to the available domain to repair an infeasible initial LP. Integer recovery operates separately from pricing.

At each [decision epoch](../pseudocode/DynamicUpdate.pseudo), [order visibility](../pseudocode/OrderManager.pseudo) depends on release time. [History](../pseudocode/DynConstrGenerater.pseudo) preserves completed and started actions. A started handling operation fixes the boxes involved. A started handover fixes both halves and every send and receipt at the midpoint. Each replanned path retains any committed prefix and its cost. A path may finish before the horizon ends. A validated plan and its pool replace the previous pair together. On a failed update the pair stays in force. [Day totals](../pseudocode/Results.pseudo) use the final schedule and include a penalty for each unserved or missing eligible unit.
