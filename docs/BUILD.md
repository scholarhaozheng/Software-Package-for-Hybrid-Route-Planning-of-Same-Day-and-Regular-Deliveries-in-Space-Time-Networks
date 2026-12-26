# Build and run

The [research program](../src/LtAdr.csproj) targets Windows x64 and .NET Framework 4.7.2. Install a .NET SDK, the .NET Framework 4.7.2 targeting pack and PowerShell 7. The compiler needs a local copy of `Gurobi110.NET.dll`. The project lists its C# sources explicitly in `src/`. All commands below start in the repository root.

## Research entry point

Set `$dll` to the absolute path of your Gurobi 11 managed assembly. The project includes an [offline NuGet configuration](../src/NuGet.Config).

```powershell
$dll = 'C:\path\to\Gurobi110.NET.dll'
dotnet build .\src\LtAdr.csproj --configfile .\src\NuGet.Config "-p:GurobiAssembly=$dll"
$exe = '.\src\bin\Debug\net472\LtAdr.exe'
$inputFile = Read-Host "Path to your input file"
& $exe --estimate $inputFile
& $exe --inspect $inputFile
```

Estimation reads the [case and cargo records](../src/INPUT.md) and compares a lower bound on required depot operations with an upper bound based on truck time without allocating a network. Inspection also builds the all-visible graph, checks acyclicity and reports the decision times. Both modes run without starting a native optimizer.

## Optimization and offline comparisons

The following modes require the matching native library, a usable license and the managed assembly on the application load path. If needed, set `$env:LTADR_GUROBI_ASSEMBLY = $dll` in the same shell.

| Invocation with your input | Purpose |
| --- | --- |
| `& $exe --run $inputFile` | Replan at each decision epoch. Validate the selected physical paths before applying them. |
| `& $exe --compare $inputFile` | Compare the operational arc model, quadratic master, LP relaxation and integer restriction on a static snapshot. |
| `& $exe --diagnose-products $inputFile` | Examine the paper's whole-order factors in isolation. These solutions are ineligible for dispatch. |

Both diagnostic modes include all eligible boxes and enforce their release times at pickup. Rolling operation includes only boxes released by the current decision epoch. See [comparison modes](../src/README.md#entry-and-build) for the routes available to each model.

## Validation scope

The C# project was compiled for .NET Framework 4.7.2 on Windows x64. Managed tests covered route continuity, vehicle assignment, capacity, shared loading and unloading, terminal handovers, pricing and dynamic replanning. The tests used path enumeration, algebraic checks and simulated solver responses. The test suite and its inputs are separate from this distribution.

The original executable, experimental inputs and complete run configuration were unavailable for validation. Native Gurobi optimization and reproduction of the paper’s numerical results remain unverified.
