# Algorithm modules

## Dispatch in the research program

The [LT–ADR project](../src/README.md) implements the operational interpretation of the paper's separate vehicle and package route method. See the [equation map](../docs/PAPER_MAP.md) for the corresponding products and additional physical constraints.

```text
Read the case and cargo decisions. Keep each box's original order ID. Estimate how many loading and unloading operations the trucks can perform at the depot.
For preplanning and each decision epoch before the horizon
    Collect visible orders, preserve accepted service and freeze started actions.
    Build physical and package layers, discard unreachable actions, rebind old paths.
    For each queued branch within the budget
        Seed eligible idle, refusal and previous routes. Search for new paths.
        Solve the restricted P3 LP with leg, event, W and capacity rows.
        If necessary try the branch-compatible domain for feasibility.
        While the LP is optimal and pricing has time and rounds remaining
            Search each vehicle layer with shared prices and each package layer
            with both (37) and operational prices. Seek carriers for package legs.
            Match marked vehicles to complete package paths. Check the other legs.
            Probe new routes at upper bound zero with their own rows.
            Compare the printed scores, actual matrix prices and solver RC.
            Release proposals and support, or test a complementary expansion.
            Check actual LP change. Stop on exhaustion or a complementary trial without gain.
        Try integer recovery on the pool and, where useful, the wider domain.
        Validate paths, ownership, custody, inventory and cost independently.
        Branch on fractional original action use. Record unresolved work.
    Apply an eligible plan and pool together or retain the previous pair.
Report service by class, operating subtotal, penalties and remaining decisions.
```

The [implementation](../src/Search.cs) uses a finite search. Static P1 and P2 comparisons run separately. The [rolling controller](../src/Epochs.cs) uses the linearized master and integer recovery.

Vehicle and package paths remain separate. The [support searches](SubProblemGeneratorPas.pseudo) report attempts, additions and clipping for shared vehicles and reverse matches. A single target search stops at its first compatible path. A later pricing round can retry missing package matches. These limits can leave feasible combinations unexplored.

At a customer the physical approach precedes the choice of order. Passing a given order's pickup or delivery twice during one visit is excluded in [P1](ArcModel.pseudo), [path generation](SubProblemGeneratorVeh.pseudo) and [validation](Results.pseudo). See the [network rules](../specs/NETWORK_RULES.md) for the reset condition.

## Reading the procedures

Each `SOURCE` line names a method in the [research program](../docs/SOURCE_MAP.md). A procedure can focus on one part of a method shared across several modules. The [notation](../specs/PSEUDOCODE.md) and [interfaces](../specs/INTERFACES.md) explain the cross-references. The [paper map](../docs/PAPER_MAP.md) links each numbered equation to a source method and its pseudocode.

For rolling dispatch, follow **App.Run → App.Optimize → Epochs.Run → Search.Solve → Search.Run**. For the two static comparisons, follow **App.Run → App.Optimize → App.Compare**. The [model](../docs/MODEL.md) identifies the additional physical checks. The [program guide](../src/README.md#entry-and-build) describes the route sets and constraints used in each comparison.

## Module index

| Module | Entry or key procedure | Responsibility |
| --- | --- | --- |
| [BatchDrivers](BatchDrivers.pseudo) | `App.Run` | Select one of five modes for a single input file |
| [DataStructures](DataStructures.pseudo) | `Layer.Add`, `Route.Route` | Stable action identities, complete paths and shared records |
| [Input](Input.pseudo) | `Input.Parse`, `Planning.Estimate` | Read constraints, construct legs and estimate graph and master sizes |
| [OrderManager](OrderManager.pseudo) | `Cargo.Parse`, `Epochs.PickupStatus` | Eligibility, declared splits, visibility and pickup windows |
| [RoadNetwork](RoadNetwork.pseudo) | `Network.Build` | LT, ADR and package layers, time windows and transfer phases |
| [ArcModel](ArcModel.pseudo) | `DirectModel.Solve` | P1 for static comparison, physical support and extraction |
| [A_B_generator](A_B_generator.pseudo) | `Paths.Domain`, `Builder.Services` | Rebind paths, construct the initial domain and identify incidences |
| [GeneratingMasterProblem](GeneratingMasterProblem.pseudo) | `Builder.Build`, `Builder.AuditPricing` | Choice, service, W and capacity rows, solution status and dual checks |
| [GeneratingMasterProblemQ](GeneratingMasterProblemQ.pseudo) | `RouteMaster.QuadraticCapacity`, `App.Compare` | P2, common-pool diagnostics and integer recovery |
| [SubProblemGeneratorVeh](SubProblemGeneratorVeh.pseudo) | `Paths.Enumerate`, `RouteMaster.Written32` | Shared label search, vehicle duty, inventory and pricing |
| [SubProblemGeneratorPas](SubProblemGeneratorPas.pseudo) | `RouteMaster.Written37`, `Paths.AddSupport` | Per-package pricing and matching vehicles to packages in both directions |
| [GeneratingSubProblem](GeneratingSubProblem.pseudo) | `Paths.Expand`, `Search.Proposals` | Fixed probes, release, complementary trials and LP checks |
| [Branching](Branching.pseudo) | `Search.Fractional`, `Decision.Accepts` | Action marginals, two child decisions and path filters |
| [Program](Program.pseudo) | `Search.Solve`, `Search.Run` | Node queue, pricing budgets, incumbent recovery and unresolved work |
| [DynConstrGenerater](DynConstrGenerater.pseudo) | `History.CheckGraph`, `History.Accepts` | Accepted service and committed actions across snapshots |
| [DynamicUpdate](DynamicUpdate.pseudo) | `Epochs.Times`, `Epochs.Run` | Rebuild, optimize, apply or retain the previous plan and pool |
| [Results](Results.pseudo) | `Execution.Validate`, `Execution.Cost` | Check physical service independently and account for the final schedule |

The [coverage map](../docs/COVERAGE.md) groups these procedures by task. The [build guide](../docs/BUILD.md#validation-scope) summarizes the scope of validation.
