# LT–ADR source index

The [project file](../src/LtAdr.csproj) explicitly lists the research sources. Start at [App.cs](../src/App.cs) and use the [build instructions](BUILD.md) to select a mode. The [case guide](../src/INPUT.md) covers the input format.

| Source | Responsibility |
| --- | --- |
| [App.cs](../src/App.cs) | Command dispatch, inspection, rolling operation and static comparisons |
| [Input.cs](../src/Input.cs) | Case records, exact decimal travel times, timing rules, fleet and transport legs |
| [Cargo.cs](../src/Cargo.cs) | Cargo eligibility, individual box IDs, original order IDs and local notices |
| [Domain.cs](../src/Domain.cs) | Graph, layer, action, resource and complete route identities |
| [Planning.cs](../src/Planning.cs) | Preflight size estimates and bounds on truck loading and unloading operations |
| [Network.cs](../src/Network.cs) | Vehicle arrivals, shared handling of boxes and synchronized transfers |
| [DirectModel.cs](../src/DirectModel.cs) | P1 arc model, unit flow, visit rules, service, capacity, duty and path extraction |
| [RouteMaster.cs](../src/RouteMaster.cs) | P2, P3 and integer restriction, product rows and reduced-cost audit |
| [Pricing.cs](../src/Pricing.cs) | Numerical dual snapshot and edge costs for vehicle and package searches |
| [Paths.cs](../src/Paths.cs) | Bounded path generation, bidirectional support, deduplication and branch filters |
| [Search.cs](../src/Search.cs) | Restricted solves, pricing probes, candidate release, branching and recovery |
| [Execution.cs](../src/Execution.cs) | Accepted obligations, committed actions, carrier and load checks, plan cost |
| [Epochs.cs](../src/Epochs.cs) | Visibility, replanning, atomic replacement of schedule and route pool, daily metrics |

## Initialization and execution

The [preflight estimator](../src/Planning.cs) can examine a case before allocating the time-expanded graph. Graph inspection constructs the layers and checks for cycles. A rolling run builds each visible snapshot separately, retains allowed routes by their original action identities and initializes missing choices with feasible idle or refusal alternatives. Each accepted box must remain served.

An offline comparison uses the [direct arc model](../src/DirectModel.cs) and a common route pool for the [quadratic and linearized masters](../src/RouteMaster.cs). Only the rolling controller applies plans. The [pricing and branching](../src/README.md#pricing-and-branching) section explains how search limits affect route selection.

## Supporting material

The [implementation map](COVERAGE.md) links each stage to its C# sources and pseudocode. The [module index](../pseudocode/README.md#module-index) lists the procedures by file.
