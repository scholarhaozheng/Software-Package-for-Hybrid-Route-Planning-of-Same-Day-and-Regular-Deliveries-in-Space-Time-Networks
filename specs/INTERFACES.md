# Algorithm interfaces

The paper uses separate vehicle routes and complete package paths. A package path may be stored as linked pickup and delivery fragments, but one route-selection decision selects the complete, transfer-consistent path. Vehicle ownership and service incidence are separate coefficients.

## Input and route records

| Record | Required information |
| --- | --- |
| Order | Stable ID, origin/destination, windows, submission time, service category, effective transfer/sharing permissions, unit-package load policy and rejection policy |
| Vehicle | Stable physical ID, type, source/return states, availability, capacity, duty limit and allowed network |
| Arc | Original record identity, layer/owner, full tail and head states/times, family, duration, cost and service role |
| Network | Arc catalog, incoming/outgoing adjacency, source/sink connectors, transfer matching, supported-carriage family and cost convention |
| Split route | Kind, complete path, physical owner or parent order, original cost, service/ownership/arc coefficients, linked fragments and artificial status |
| Carrier graph | Fixed epoch states and edges, package-arc projection, required physical-vehicle actions, occupied capacity resources and boundary carrier states |
| Branch decision | Entity identity, immutable original-arc key and required use/non-use |
| Full plan | Selected vehicle/package routes, integral carrier assignment, committed history, transfers, timetable, validated full cost and epoch state |
| Residual candidate | Remaining paths and carrier flow, boundary states and residual objective; requires validation and assembly before becoming a full plan |
| Dynamic state | Executed prefix, in-progress commitments, positions, onboard and accepted orders, pending arrivals and previous feasible plan |

Exact field definitions and result containers are in [DataStructures.pseudo](../pseudocode/DataStructures.pseudo). Preserve full point IDs, service decorations and time in endpoint keys. Each point role has a distinct identity even at shared coordinates. Freeze keys after insertion and keep route costs consistent with the declared paper catalog.

## Module contracts

| Call | Inputs → outputs | Required consistency |
| --- | --- | --- |
| `LoadCase` | File bundle/configuration → identified orders, fleet and arrivals | Unique IDs, aligned windows and chronological event access |
| `BuildNetwork` | Input and configuration → paper arc catalog | Declared family rules, complete states and consistent costs |
| `CreateSeedPool` | Network and input → initial route pool and seed result | Physical route validity; tagged artificial objects |
| `ExtractSplitColumns` | Selected arcs → complete routes and coefficients | All forward/transposed A/B views describe the same paths |
| `BuildCarrierGraph` | Complete epoch catalogs, input and configuration → fixed carrier graph | No unsupported carried movement or carrier change; boundary and row identities remain fixed during column generation |
| `CarrierRows` | Graph and vehicle/package use expressions → carrier variables and rows | Unit carrier flow, exact package-arc projection, vehicle-action activation and capacity |
| `ColumnCoefficients` | Route and carrier graph → sparse row coefficients | Same row keys, signs and physical arc identities as the master |
| `BuildSplitMaster` | Pool, capacity, node and domain → model/maps | Parent-order coverage, physical-vehicle ownership and shared carrier-flow constraints |
| `SolveSplitMaster` | Same pool/model context → master result | Read weights/duals only when available; retain pool and row signatures |
| `SolveSeparateVehicleModel` | Vehicle network, dual context and inherited branches → pricing result | Master-matrix reduced cost, duty limit and branch-compatible path |
| `SolveSeparatePackageModel` | Package network, duals and branches → candidate and optional support routes | Pricing and support objectives/statuses remain separate |
| `PriceSplitFamilies` | Network, duals, pool and node → pricing batch | Every required pricing context has a recorded outcome |
| `InsertPricingResults` | Batch and current pool → admission result | Validate complete paths, rebuild coefficients and detect duplicate identities |
| `GenerateChildren` | Parent and branch decision → `BranchResult` | Each child has an explicit status; inherited filtering agrees with future pricing |
| `SolveIntegerPool` | Current pool/node/input → candidate physical plan | Validate original arc, capacity, transfer and service conditions |
| `CheckPath` | Path, owner, input, configuration and path context → local validity | Checks one path without calling global plan validation |
| `FinalizeCandidate` | Raw full/residual candidate, input and configuration → validated full plan or failure | Validate residual boundaries before joining history; then validate the assembled full plan |
| `ReconstructPlan` | Pool, weights, input, configuration and carrier values → full plan or failure | Extract the model's integral carrier assignment; do not substitute a different assignment after solving |
| `RunDynamicEpochs` | Validated plan, arrivals and epochs → updated plan/history | Preserve executed/in-progress work; commit only a validated replacement |

`MasterResult` separates solver status, primal availability, restricted objective, route weights, carrier values, raw row duals and residuals. Both route weights and carrier values must be integral to extract a plan. `PricingBatch` retains each original pricing outcome and its context. `AdmissionResult` distinguishes newly inserted routes, duplicates and validation failures. The controller retains a validated incumbent separately from restricted-model objectives and unresolved nodes.

Reduced cost is always computed as `weightedRouteCost - Dot(ColumnCoefficients(route), rawRowDuals)`. The minimization LP uses nonpositive raw duals for `<=` rows. The carrier graph and row domain are fixed for an epoch, even when the restricted pool contains no route using an available action. These constraints complete the operational coupling; their relationship to the paper's product formulation is stated in [MODEL.md](../docs/MODEL.md).

Every nested solver call shares its case or epoch `RuntimeBudget` and takes the smaller of its call limit and `remaining()`. A dynamic epoch starts a fresh epoch budget. Operational configuration signatures include input selection and service/cost settings, but exclude mutable budget state. Historical order metadata remains available to validate committed paths after completed orders leave residual demand. `modelObjective` retains its solver scope; `FullPlan.cost` includes committed physical cost exactly once.

## Source dictionaries

The C# code uses `ADic`/`ADic2` for service-to-route and route-to-service views, `BDic`/`BDic2` for endpoint incidence, `CostDic` for costs, `VarYDic` for arc variables, `VarZDic` for assignments and `VarThetaDic` for route weights. Physical-vehicle ownership and service incidence use distinct coefficients.

An absent objective or bound is unknown. A solver bound belongs to the model and route universe that produced it. Operated-route exports exclude artificial initialization objects. Unserved-package routes carry the paper's rejection penalty. The [implementation map](../docs/COVERAGE.md) relates the code to these interfaces, and [technical notes](../docs/TECHNICAL_NOTES.md) explain source differences and stopping scope.
