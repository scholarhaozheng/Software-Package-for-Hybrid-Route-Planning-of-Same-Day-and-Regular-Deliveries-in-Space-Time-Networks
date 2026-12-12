# Build and run

Install the .NET 10 SDK and PowerShell 7. From the repository root:

```powershell
pwsh -File examples/run.ps1
pwsh -File examples/verify.ps1
```

The first command runs the space-time route and dynamic-update examples; the second checks their fixtures and invalid-input cases. Both use the standard library, include synthetic JSON input and carry their own `.csproj` files. Individual `dotnet run` commands are in the [example guide](../examples/README.md).

The research C# source targets Windows/.NET Framework 4.7.2 and Gurobi 11. The [verification project](../validation/research/ResearchChecks.csproj) compiles it with four external source dependencies under `LocalSourceRoot/zhenghao/`: `String_beads0427.cs`, `vrp_time_space_ini.cs`, `vrp_time_space_vis_pas.cs` and `RoadNetwork_no_vis.cs`.

With the .NET Framework 4.7.2 targeting pack, .NET SDK, PowerShell 7 and matching Gurobi .NET assembly available, run:

```powershell
pwsh -File validation/research/verify.ps1 `
  -LocalSourceRoot 'C:\path\to\ZH_0501' `
  -GurobiAssembly 'C:\path\to\Gurobi110.NET.dll'
```

The managed tests call the research C# methods directly. A separate probe runs a small Gurobi model and reports `UNAVAILABLE` if the native library or license is unavailable. Generated assemblies and logs are written to `artifacts/`. Source dependencies and Gurobi binaries are loaded from the supplied paths.

The [technical notes](TECHNICAL_NOTES.md) describe model assumptions and implementation scope. The [implementation map](COVERAGE.md) compares C# routines with the [algorithm specifications](../pseudocode/README.md). The two example projects provide standalone runnable cases.

Test results are recorded in [validation results](../validation/RESULTS.md).
