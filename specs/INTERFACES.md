# Algorithm interfaces

One [LT–ADR project](../src/LtAdr.csproj) contains the application. The [module index](../pseudocode/README.md) maps the 17 procedure files to that project. Records use the C# type names. Method bodies are grouped by their role in the algorithm.

## Command and input

[App.Run](../pseudocode/BatchDrivers.pseudo) reads one mode and one input path. [Cargo.Parse](../pseudocode/OrderManager.pseudo) separates cargo declarations, calls [Input.Parse](../pseudocode/Input.pseudo) and applies declared eligibility and split decisions. The resulting `Case` holds the eligible boxes, their original order IDs and ordered legs, fleet, sites, directed travel times, timing policy, costs and limits. See the [input guide](../src/INPUT.md) for all fields.

| Mode | Work after parsing an eligible case | Can replace the rolling plan |
| --- | --- | --- |
| `--estimate` | Report workload and size estimates without building the graph | No |
| `--inspect` | Build all eligible layers, check acyclicity and inspect size | No |
| `--compare` | Static P1 and restricted P2, continuous P3 and integer P3 with physical service checks | No |
| `--diagnose-products` | Static comparison with whole-order factors and no additional service equalities | No |
| `--run` | Rebuild visible layers and invoke the bounded route search at each epoch | Yes |

Static comparisons include all eligible boxes and enforce their release times. They share a route pool across the route formulations. The direct arc model can use other paths. [App.Compare](../pseudocode/GeneratingMasterProblemQ.pseudo) reports coverage and truncation and checks objectives within that scope.

## Records passed between stages

| Producer and consumer | Contract |
| --- | --- |
| [Network.Build](../pseudocode/RoadNetwork.pseudo) → [History.CheckGraph](../pseudocode/DynConstrGenerater.pseudo) | A `Graph` has a `Layer` per vehicle and visible package. Rebuilt layers must contain the same committed action IDs at the same costs. A physical approach has no future order ID. The operation selector identifies the original order. A shared loading or unloading interval and its individual box selections commit at the same time. Both timed halves and all midpoint actions of a handover share one commitment time. |
| [Route.Route](../pseudocode/DataStructures.pseudo) → [Paths.Domain](../pseudocode/A_B_generator.pseudo) | A `Route` binds ordered edges to one current layer. Its key is the ordered sequence of action IDs. Across epochs, resolve those IDs again. Within a pricing expansion, preserve existing route objects. |
| [Search.Run](../pseudocode/Program.pseudo) → [RouteMaster.Solve](../pseudocode/GeneratingMasterProblem.pseudo) | Provide graph, pool, form, diagnostic flag, optional zero-bound set and remaining wall time. The rolling controller uses operational P3 and its binary restriction. A probe fixes missing route variables by upper bound. |
| [Builder.ReadSolution](../src/RouteMaster.cs) → [Paths.Expand](../pseudocode/GeneratingSubProblem.pseudo) | `Solution` records status, feasibility, objective, route values and fractional products. Only an optimal operational P3 exports a `Pricing` snapshot of numerical duals. Solver objects stay within their model. |
| [Pricing.EdgeCost](../src/Pricing.cs) → [Paths.Enumerate](../pseudocode/SubProblemGeneratorVeh.pseudo) | Pass a weight function for one owner, along with history, branch decisions, search limits and any mandatory support. For a [package](../pseudocode/SubProblemGeneratorPas.pseudo), search with the printed and operational weights separately. An optional carrier restricts resources and handovers on its marked legs. |
| [Paths.AddSupport](../pseudocode/SubProblemGeneratorPas.pseudo) → [Search.CompleteBundle](../pseudocode/GeneratingSubProblem.pseudo) | Seek vehicles and matching packages in both directions. Use only probed routes in a release. Log attempts, additions and clipping for pair and reverse searches. Unpaired secondary carriers may be reconsidered in later rounds. |
| [Search.Fractional](../pseudocode/Branching.pseudo) → child domain | Each `Decision` carries a physical owner or package ID, action ID and required use flag. A branch can select an individual box for handling, sending or receipt. Auxiliary links between selections are excluded. Each child inherits the earlier decisions. |
| [Search.Solve](../src/Search.cs) → [Epochs.Run](../pseudocode/DynamicUpdate.pseudo) | The planner receives graph, history, a copy of the seed, a remaining-time function and a logger. Its `EpochResult` contains an optional validated plan, cost, stored routes, notes and limit flag. |
| [Execution.Validate](../pseudocode/Results.pseudo) → dispatch | Validate one path per owner, physical assignments, resources, inventory, handovers, operations and commitments. Recompute weighted cost before applying the plan. A failed replacement retains the previous plan and seed together. |

## Results and scope

In `--run`, `unweightedRouteCost` gives the cost of each selected route before applying the vehicle or package weight. For a refusal path it equals the penalty for that box. When an integer solve is logged without an incumbent, the objective is displayed as `N/A`. A timeout can end the search before this log entry. The day-end report applies the weights and separates operating costs from penalties.

`Dispatch` records applied, limited and failed epochs. A limited epoch can still apply a validated integer incumbent. It distinguishes boxes awaiting a decision, boxes released after the final epoch and boxes assigned to a refusal path. The day report uses the last applied full schedule and counts each eligible box separately. See [rolling operation](../src/README.md#rolling-operation) for the timing rules and the definitions of service rates and average cost.

Exit status 64 indicates invalid command usage and 1 an uncaught processing error handled at the application boundary. Status 2 flags a rolling run with a failed or limited epoch or missing decisions. Status 0 can include selected refusals or an empty eligible set. A successful exit carries no global optimality or experiment replication claim.
