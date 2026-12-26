<h1 align="center">Integrated Routing of Trucks and Robots<br>for Multimodal Urban Express Logistics</h1>

<p align="center">
  <strong>Hao Zheng · Han Zheng · George Giannopoulos</strong><br>
  <a href="#citation">Publication</a> ·
  <a href="READING_GUIDE.md">Reading guide</a> ·
  <a href="pseudocode/README.md">Pseudocode</a> ·
  <a href="docs/BUILD.md">Build instructions</a>
</p>

LT–ADR coordinates large-volume trucks (LTs) and autonomous delivery robots (ADRs) for urban parcel service. Trucks carry packages between the distribution center and terminals or between terminals. Robots handle pickup and delivery within their service zones.

**Start with the [LT–ADR project](src/README.md).** Follow the [build instructions](docs/BUILD.md) and run `--estimate` on your [input file](src/INPUT.md) to estimate depot workload and network size. Use `--inspect` to count network layers, legs and actions and list decision times without starting an optimizer. The program starts in [`src/App.cs`](src/App.cs).

Each vehicle record defines one truck or robot, its capacity, duty limit, operating windows and costs.

[System](#the-ltadr-system) · [Method](#routing-method) · [Validation](#implementation-and-validation-scope) · [Paper results](#results-in-the-paper) · [Code](#code-and-algorithm-documentation) · [Citation](#citation)

## The LT–ADR system

[![Three instant-delivery routes: local ADR service and two cross-regional ADR–LT–ADR chains, with terminals and package origins and destinations.](assets/figures/lt-adr-system.png)](assets/figures/lt-adr-system.svg)

*Figure 1. Schematic illustration of three possible routing patterns for instant-delivery orders. Route A stays within one ADR service zone. Routes B and C combine ADR and LT transport across zones. [View vector figure](assets/figures/lt-adr-system.svg).*

Regular deliveries start at the distribution center. For a regular pickup, a robot collects the boxes at the customer’s location and takes them to its home terminal. If the destination is the distribution center, a truck carries them on from the terminal. Instant orders use direct ADR service within a zone or an ADR–LT–ADR chain between zones. Joint planning allows the two services to share vehicle capacity and terminal operations.

The model determines vehicle movements and package paths subject to time windows, capacity, transfer synchronization and duty limits. Periodic replanning incorporates new orders while preserving accepted service obligations.

## Routing method

The method uses branch-and-price to generate vehicle and package routes separately. A restricted master problem couples the two sets of routes.

1. **Space-time network.** Travel, waiting, handling and transfer arcs describe LT, ADR and package movements. The objective includes vehicle and package routing costs and a penalty for each unserved box.
2. **Initial columns.** The controller retains compatible routes from the previous epoch and includes idle and unserved choices where allowed.
3. **Master and pricing.** Dual values guide the search for new paths. The program checks candidate columns against the restricted master and searches for matching vehicle and package paths. Each route has its own decision variable. The master problem enforces consistency between vehicle and package assignments.
4. **Integer route selection.** The search branches on physical actions. During offline replay, the program checks each integer schedule before adopting it.
5. **Periodic updates.** Replanning preserves service for each accepted box. Once loading, unloading or a handover starts, the participating boxes and vehicles are fixed through completion.

The search has explicit path, state, pricing, branching and time limits. It can produce a feasible plan without proving global optimality.

<p align="center">
  <a href="assets/figures/decomposition.svg">
    <img src="assets/figures/decomposition.png" width="680" alt="The algorithm initializes vehicle and package routes, alternates between the restricted master and pricing, and adds compatible columns. The search processes active nodes, updates the incumbent or branches, and stops when no active nodes remain.">
  </a>
</p>

*Figure 4. Node-level branch-and-price procedure for the integrated LT–ADR routing model. The four stages are initialization (a), restricted master and pricing iterations (b), construction of compatible route columns (c) and branch-and-bound search (d). [Full-resolution PNG](assets/figures/decomposition.png) · [Bounds and stopping rules](docs/PAPER_MAP.md#paper-algorithm-and-dynamic-sections).*

The [initial pool and route coefficients](pseudocode/A_B_generator.pseudo) feed the [master](pseudocode/GeneratingMasterProblem.pseudo), [pricing](pseudocode/GeneratingSubProblem.pseudo), [supporting vehicle search](pseudocode/SubProblemGeneratorPas.pseudo) and [branching](pseudocode/Branching.pseudo). The [search controller](pseudocode/Program.pseudo) runs at each [decision epoch](pseudocode/DynamicUpdate.pseudo). The [P1 arc model](pseudocode/ArcModel.pseudo) is used for static comparisons.

## Implementation and validation scope

This repository provides a reconstruction of the LT–ADR method from the final manuscript and corrected SAGE proof. The [formulation](docs/MODEL.md), [equation map](docs/PAPER_MAP.md) and [network rules](specs/NETWORK_RULES.md) explain the implementation choices and their effects.

**[Handling and capacity](src/README.md#coupling-and-physical-feasibility).** A truck or robot can load several boxes from one order together in a single operation. The same rule applies to unloading. When two robots share an order, each needs its own interval for each loading or unloading operation. The robots can work in parallel. Each box occupies one unit of capacity. Boxes from different orders require separate loading and unloading operations but may share a terminal handover.

**Service and cost.** The paper reports service by order. The program counts each box separately, so a split can change the service rates and the denominator of average cost (AC). AC excludes penalties. Travel charges use rounded-up minutes and the rates supplied in the input.

[Validation](docs/BUILD.md#validation-scope) covered compilation and managed tests. The original executable, experimental inputs and complete run configuration were unavailable for validation. Native Gurobi optimization and reproduction of the paper’s results remain unverified.

## Results in the paper

The paper reports six scenarios on a **5,000-node road network** with one distribution center and ten terminals. Each scenario uses two LTs for one hour. The demand mix and the number of ADRs per terminal vary.

| Scenario | ADRs per terminal | Orders: instant / regular | Fulfilled: instant / regular | Orders served | Average cost, AC |
| --- | ---: | ---: | ---: | ---: | ---: |
| 1 | 3 | 150 / 200 | 100% / 100% | 350 | 4,115 |
| 2 | 2 | 150 / 100 | 100% / 100% | 250 | 4,992 |
| 3 | 1 | 150 / 50 | 62% / 100% | 143 | 6,448 |
| 4 | 2 | 150 / 0 | 84% / — | 126 | 6,858 |
| 5 | 5 | 150 / 300 | 100% / 100% | 450 | 5,076 |
| 6 | 2 | 0 / 200 | — / 100% | 200 | 3,400 |

*Scenario settings and results from the paper. AC is the total generalized cost of the selected vehicle and package routes, excluding unserved-order penalties, divided by the number of served orders. “—” indicates that the scenario has no orders of that type.*

Scenario 1 served all 350 orders and had the lowest AC among the mixed-demand scenarios. Average cost per served order was about 40% lower in Scenario 1 than in Scenario 4. Both the demand mix and the ADR fleet size differed.

## Code and algorithm documentation

| Component | Contents | Entry point |
| --- | --- | --- |
| **C# source** | Network, master, pricing, branching and dynamic-update routines | [Source map](docs/SOURCE_MAP.md) |
| **Algorithm pseudocode** | Network, initialization, pricing, branching and update procedures | [Module index](pseudocode/README.md) |
| **Build and input** | Project requirements, command-line modes and input records | [Build instructions](docs/BUILD.md) · [Input guide](src/INPUT.md) |

The [implementation map](docs/COVERAGE.md) links C# routines to the pseudocode. The [interface notes](specs/INTERFACES.md) describe their records and assumptions.

The [reading guide](READING_GUIDE.md) follows an order from input to route selection and replanning.

## Citation

Hao Zheng, Han Zheng and George Giannopoulos. *Integrated Routing of Trucks and Robots for Multimodal Urban Express Logistics*. **Transportation Research Record**, accepted.

```bibtex
@article{zheng_integrated_routing,
  author = {Zheng, Hao and Zheng, Han and Giannopoulos, George},
  title = {Integrated Routing of Trucks and Robots for Multimodal Urban Express Logistics},
  journal = {Transportation Research Record},
  note = {Accepted}
}
```
