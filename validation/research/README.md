# Research C# checks

This project compiles the 29 research source files and tests selected methods. The tests run without invoking `Program.Main` or loading research datasets.

Requirements: Windows x64, a .NET SDK, the .NET Framework 4.7.2 Developer Pack, the Gurobi 11 .NET assembly, and the original source directory containing these four auxiliary files under `zhenghao/`: `String_beads0427.cs`, `vrp_time_space_ini.cs`, `vrp_time_space_vis_pas.cs`, and `RoadNetwork_no_vis.cs`. The project links these external files without copying them into the repository. NuGet sources are disabled.

From the repository root, specify your own paths:

```powershell
.\validation\research\verify.ps1 `
  -LocalSourceRoot 'D:\research\original-project' `
  -GurobiAssembly 'D:\gurobi\win64\bin\Gurobi110.NET.dll'
```

Build output, the build log, and `results.json` are written under ignored `artifacts/research-validation/`. Managed checks cover coefficient calculation, branch-domain mapping, integer tolerances, arrival filtering and preferences, commitment intervals, arc identity, path completeness, constructor initialization, and fragment cost accounting.

A separate two-variable optimization probe requires the matching Gurobi native library on the DLL search path and a usable license. It reports `PASS`, `FAIL`, or `UNAVAILABLE` independently of the managed checks. Add `-RequireNative` to make an unavailable native runtime return a nonzero exit code. The managed assembly is loaded from the supplied path; neither it nor the native library is copied into build output.
