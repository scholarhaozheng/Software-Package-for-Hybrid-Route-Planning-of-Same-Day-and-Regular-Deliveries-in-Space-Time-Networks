# Paper model and method interfaces

The model represents vehicle and package movements on separate space-time layers, selects their routes through a coupled master problem, and updates routing at decision epochs. The [paper map](PAPER_MAP.md) links equations 1--40 to the C# modules and [algorithm specification](../pseudocode/Program.pseudo).

The [coverage map](COVERAGE.md) distinguishes the C# implementation from the [pseudocode specification](../pseudocode/README.md), including initialization, solver interfaces and plan validation.

## Orders, states and arcs

At decision epoch $e$, $R_e$ contains the available orders and $K$ the physical vehicles. The catalogs $A_{e,k}$ and $A_{e,r}$ contain legal vehicle and package arcs. An arc retains its full index $((i,t),(j,t'))$, including point type, complete point identifier, service state and time. Arrival, departure and passing states remain distinct even at the same geographic coordinate.

Source/end connectors, travel, handling, waiting and transfer arcs express their respective time windows and costs. The [network rule catalog](../specs/NETWORK_RULES.md) lists all 13 vehicle and 15 package arc families with endpoints, windows and costs, and maps them to `RoadNetwork.cs`. It specifies the cost conventions of both the paper and the C# builder.

## Arc-flow model: equations 5--17

The objective is

$$
\min Z=\eta^K\sum_{k\in K}\sum_{((i,t),(j,t'))\in A_{e,k}}
c^k_{i,t,j,t'}y^k_{i,t,j,t'}
+\eta^R\sum_{r\in R_e}\sum_{((i,t),(j,t'))\in A_{e,r}}
c^r_{i,t,j,t'}y^r_{i,t,j,t'}.
$$

The vehicle catalog includes a zero-cost unused-vehicle arc. The package catalog includes an unserved arc with penalty $\pi_r$, so route costs also account for unserved demand.

| Constraint family | Mathematical role | Implementation entry |
| --- | --- | --- |
| Vehicle source/sink, 6--7 | One unit enters and leaves each vehicle layer through the source/sink connector families | `vrp_time_space.cs`; initial seed models |
| Vehicle internal flow, 8 | Incoming flow equals outgoing flow at internal vehicle states | Same arc models |
| Package source/sink, 9--10 | One unit enters and leaves each package layer | Same arc models |
| Transfer balance, 11 | Package inflow and outflow agree at the transfer state and time | `Constr5_Flow` and pickup/delivery-side endpoints |
| Package internal flow, 12 | Incoming flow equals outgoing flow at other package states | Same arc models |
| Coupling and capacity, 13 | Product coupling expresses vehicle support and capacity; the operational carrier-flow completion is given below | Arc support and service-assignment constraints |
| Duty time, 14 | Total selected vehicle arc duration is at most its allowed duty time | Vehicle arc constraints |
| Binary domains, 15--16 | Vehicle and package arc decisions are binary | Y variables |
| Supported arc subset, 17 | Travel, handling, waiting and carried-through package movements require carriage support | Network family membership and coupling filters |

[ArcModel.pseudo](../pseudocode/ArcModel.pseudo) specifies the flow constraints, initialization calls and dynamic-model inputs. [NETWORK_RULES.md](../specs/NETWORK_RULES.md) defines the supported arc subset and state transitions.

## Split-route master: equations 18--31

A vehicle column $l\in L_k$ belongs to physical vehicle $k$; a package column $q\in Q$ carries package coverage $d_{q,r}$ and arc-incidence coefficients $b_{q,i,t,j,t'}$. The master minimizes

$$\eta^K\sum_{l\in L}c_lx_l+\eta^R\sum_{q\in Q}c_qx_q,$$

with package coverage and physical-vehicle ownership rows

$$
\sum_{q\in Q}d_{q,r}x_q=1\quad(r\in R_e),\qquad
\sum_{l\in L}g_{l,k}x_l=1\quad(k\in K).
$$

Here $g_{l,k}=1$ exactly when $l\in L_k$, including a vehicle's unused route. In the paper's product formulation, the nonlinear master couples the vehicle's service indicator to the selected package incidence. Equations 25--27 linearize

$$
w^r_{l,i,t,j,t'}=d_{l,r}x_l
\left(\sum_qb_{q,i,t,j,t'}d_{q,r}x_q\right)
$$

and equation 28 limits its sum by the selected vehicle route's capacity. These products alone do not require a served package arc to have a carrier when all vehicle-service indicators are zero. A whole-order service indicator also does not identify which vehicle carries each segment of a transferred order.

## Carrier-flow coupling in the specification

The pseudocode keeps separate vehicle and package route pools and supplies the segment-level assignment explicitly. This is a completion of the operational model, not an algebraically equivalent rewrite of equations 13, 21 or 25--28. The original C# files are unchanged.

For each order $r$, a fixed carrier-state graph records its package state, time, handling phase and physical carrier, or a permitted terminal state. An edge $e$ projects onto one original package arc $a(e)$, requires physical vehicle actions $M_e$, and occupies capacity resources indicated by $o_{e,m}$. Carried movement preserves the carrier. A change of carrier requires matching unloading and loading actions at a permitted transfer point and time. Terminal storage is not implicit; supported waiting arcs still require a carrier. The graph includes the unserved choice only when the order may be rejected.

Let $f_{r,e}$ be carrier flow, $Y_m=\sum_l B_{l,m}x_l$ the use of original physical-vehicle action $m$, and $P_{r,a}=\sum_{q\in Q_r}b_{q,a}x_q$ the use of original package arc $a$. The shared arc and route models impose

$$
\begin{aligned}
\sum_{e\in\delta^+(v)}f_{r,e}-\sum_{e\in\delta^-(v)}f_{r,e}
  &= \begin{cases}1&v=s_r\\-1&v=t_r\\0&\text{otherwise},\end{cases}\\
\sum_{e:a(e)=a}f_{r,e}-P_{r,a}&=0,\\
f_{r,e}-Y_m&\le0 &&(m\in M_e),\\
\sum_{r,e}L_{r,k(m)}\,o_{e,m}f_{r,e}-Cp_{k(m)}Y_m&\le0.
\end{aligned}
$$

Each order occupies a vehicle-action resource at most once along a carrier path. Arc identity includes the physical vehicle, states and times; equal endpoint coordinates alone do not identify the same action. Source, sink and transfer edges follow the catalog's handling convention. Residual graphs start from the committed carrier and service state.

The paper counts each order as one package service unit, so `paper_unit` uses $L_{r,k}=1$. The retained C# sharing switch uses $L_{r,k}=(1-RS_r)(Cp_k-1)+1$: a request that disallows sharing reserves its carrier's full capacity. `source_RS_unit` selects that convention explicitly. The same load function is used in the arc model, master and validation; an unsupported size or permission combination is rejected at input validation.

Route and carrier variables are nonnegative in the LP. Unit route choice and carrier flow on the acyclic graph imply their upper bounds; the route LP does not add redundant upper bounds. The integer-pool model makes both route and carrier decisions binary. Integral route choices alone do not establish an integral carrier assignment.

The graph and its row domain come from the complete epoch catalog and remain fixed while columns are added. [ArcModel.pseudo](../pseudocode/ArcModel.pseudo) defines graph construction and the shared rows; [A_B_generator.pseudo](../pseudocode/A_B_generator.pseudo) extracts original-arc incidence. [GeneratingMasterProblem.pseudo](../pseudocode/GeneratingMasterProblem.pseudo) builds the restricted master. The historical `GeneratingMasterProblemQ` filename now denotes the specification's restricted integer-pool solve, rather than a second nonlinear formulation.

## Pricing, branching and stopping: equations 32--40

Separate vehicle and package pricing retain source/sink flow, internal balance, duty limits and inherited arc restrictions. Their coefficients are derived from the carrier-flow master above. For a route $j$, the single definition is $\bar c_j=c_j-A_j^\top\Pi$, using the actual row coefficients and raw solver duals.

With projection rows oriented as $\sum f-P=0$, activation and capacity rows oriented as above, let their duals be $\pi_{r,a}$, $\mu_{r,e,m}\le0$ and $\nu_m\le0$. Let $\epsilon_k$ and $\tau_r$ be the vehicle and package choice duals. Then

$$
\bar c_l=\eta^K c_l-\epsilon_{k(l)}
+\sum_m B_{l,m}\left(\sum_{r,e:m\in M_e}\mu_{r,e,m}+Cp_{k(m)}\nu_m\right),
\qquad
\bar c_q=\eta^R c_q-\tau_{r(q)}+\sum_a b_{q,a}\pi_{r(q),a}.
$$

In particular, a capacity row has vehicle-column coefficient $-Cp_kB_{l,m}$, so its contribution to reduced cost is **plus** $Cp_kB_{l,m}\nu_m$. The direct sparse-column calculation is checked against the pricing objective before admission. These are the pricing expressions for the specified carrier-flow rows, not a verbatim copy of equations 32 and 37.

The paper adds a route when its reduced cost is negative and repeats the restricted-master solve until no negative route is found. The following specifications define objective construction, solve order, candidate extraction and termination:

1. [GeneratingSubProblem.pseudo](../pseudocode/GeneratingSubProblem.pseudo) coordinates vehicle and package pricing and candidate admission.
2. [SubProblemGeneratorVeh.pseudo](../pseudocode/SubProblemGeneratorVeh.pseudo) defines vehicle pricing and its route/dual inputs.
3. [SubProblemGeneratorPas.pseudo](../pseudocode/SubProblemGeneratorPas.pseudo) defines package pricing and the subsequent supporting-vehicle solve.
4. [Branching.pseudo](../pseudocode/Branching.pseudo) defines branch selection, inherited restrictions and child-node handling; [Program.pseudo](../pseudocode/Program.pseudo) specifies the controller and stopping conditions.

Pricing results carry the fixed row/catalog context, solver status and candidate objective. Package pricing and the optional supporting-vehicle solve have separate objectives. A restricted integer solve may supply a feasible plan; it does not close unresolved search nodes. Fractional carrier flow with no available route-arc branch remains explicitly unresolved. The [technical notes](TECHNICAL_NOTES.md) describe the C# behavior and stopping scope.

## Initialization and dynamic epochs

Initialization constructs a feasible route pool before `A_B_generator` extracts its coefficients. [ArcModel.pseudo](../pseudocode/ArcModel.pseudo) specifies the initial and companion package-path models. Physical routes pass feasibility checks before export; artificial seeding objects remain internal to initialization. The [source index](SOURCE_MAP.md#initialization-and-execution) lists the C# initialization dependencies.

At each decision epoch, the periodic framework updates available orders, vehicle state and committed decisions. A residual candidate is first checked against its remaining duty, carried orders and boundary states, then joined to committed history and validated as a full plan. The solver objective and full-plan cost remain separate: a residual objective receives its committed cost offset once, while a full-horizon objective already contains it. Historical order metadata remains available after completed orders leave residual demand.

[DynamicUpdate.pseudo](../pseudocode/DynamicUpdate.pseudo) defines the sequence; [OrderManager.pseudo](../pseudocode/OrderManager.pseudo) specifies assignment eligibility; [DynConstrGenerater.pseudo](../pseudocode/DynConstrGenerater.pseudo) specifies commitments. An unsuccessful update retains the previous feasible plan. Case and epoch budgets apply to every nested solve.
