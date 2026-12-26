# Reading guide

For an overview, see the [system diagram](README.md#the-ltadr-system), [routing method](README.md#routing-method) and [results reported in the paper](README.md#results-in-the-paper).

## Follow the program

1. Use the [record definitions](src/INPUT.md) to prepare your own input. Follow a package from release through each carrier leg.
2. Follow the [build instructions](docs/BUILD.md) and run `--inspect` to count layers, legs and actions and list decision times. This command constructs the graph without starting an optimizer.
3. Trace the [network](src/Network.cs), [route construction](src/Paths.cs), [restricted master](src/RouteMaster.cs) and [search](src/Search.cs). The [source map](docs/SOURCE_MAP.md) lists the other modules in the same project.
4. Read the [execution checks](src/Execution.cs) and [epoch controller](src/Epochs.cs) together. They show which decisions survive replanning and when a candidate can replace an active plan.

## Choose a reference

| Question | Where to look |
| --- | --- |
| How do the paper's 40 equations map to the code? | [Equation map](docs/PAPER_MAP.md) and [mathematical model](docs/MODEL.md) |
| How does the program number arcs, set transfer windows and calculate costs? | [Network rules](specs/NETWORK_RULES.md) and [actions and costs](src/INPUT.md#actions-and-costs) |
| How does the algorithm fit together? | [Pseudocode index](pseudocode/README.md), [interfaces](specs/INTERFACES.md) and [implementation map](docs/COVERAGE.md) |
| How can I inspect the network without starting an optimizer? | [Build and inspection commands](docs/BUILD.md#research-entry-point) |
| What does the validation cover? | [Validation scope](docs/BUILD.md#validation-scope) |
| Where are the system and algorithm figures? | [Figure files and captions](assets/figures/README.md) |
| How can I preview the project website? | Open [docs/index.html](docs/index.html) in a browser from your local copy. |
