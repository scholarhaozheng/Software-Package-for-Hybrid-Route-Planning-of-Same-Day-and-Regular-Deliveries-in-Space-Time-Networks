# C# examples

Two C# examples cover time-space route feasibility and periodic order updates.
Both use synthetic inputs and the .NET standard library.

| Example | What it computes | Dependencies | Entry point |
| --- | --- | --- | --- |
| [Time-space routes](01-space-time/README.md) | Vehicle layers, time windows, service order and capacity | .NET 10 SDK | `01-space-time/SpaceTime.csproj` |
| [Dynamic update](02-dynamic-update/README.md) | Committed operations, onboard state and new-order acceptance | .NET 10 SDK | `02-dynamic-update/DynamicUpdate.csproj` |

From the repository root:

```powershell
pwsh -File examples/run.ps1
```

All projects target `net10.0`; no NuGet packages are required. The common project compiles
[`ArcTime`](../ClassName/ArcTime.cs) and [`ArcType`](../ClassName/ArcType.cs) value objects.
Records define locations and service events.

Each project copies `input.json` to the build output. To use another file, pass its
path after `--` when invoking `dotnet run`:

```powershell
dotnet run --project examples/01-space-time/SpaceTime.csproj -- path/to/network.json
dotnet run --project examples/02-dynamic-update/DynamicUpdate.csproj -- path/to/orders.json
```

The programs report route feasibility and admission decisions for the supplied instance.
All constructor fields are required; unknown JSON fields, invalid inputs and failed
route checks produce exit code 1. Successful runs produce exit code 0.

Accumulated costs must remain finite. The dynamic search skips an overflowing
candidate when a finite alternative exists and reports a numerical-range error
when it cannot return a finite result. The combined committed prefix and suffix
is checked before an incoming order is accepted.

The dynamic scheduler enumerates feasible suffixes for the small input case.
The [paper map](../docs/PAPER_MAP.md) links these concepts to the paper's methods.

See [validation results](validation/RESULTS.md) for the environment and measured
outputs, and [verify.ps1](verify.ps1) for the fixture, boundary and invalid-input
checks. The verification script leaves recorded results unchanged unless invoked
with `-WriteResults`; its temporary JSON files go to the ignored `artifacts/` directory.
