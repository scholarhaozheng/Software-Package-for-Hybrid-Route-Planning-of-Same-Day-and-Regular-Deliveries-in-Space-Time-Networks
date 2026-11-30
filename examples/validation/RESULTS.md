# Example validation

Run date: 2026-11-28. Environment: Windows 10 x64, .NET SDK 10.0.300,
.NET runtime 10.0.8. Inputs: synthetic cases supplied with the examples.

| Check | Result |
| --- | --- |
| Time-space project | Passed; truck cost 9, robot cost 3; ten arcs and two feasible routes |
| Dynamic project | Passed; two steps frozen at time 3; `r2` accepted, `r3` rejected; suffix travel cost 4; return at time 10 |
| Alternative valid inputs | Renamed orders, a single robot route, no arrivals, empty initial demand, an idle vehicle, and single-site service/idle instances passed |
| Commitment boundaries | Updates at time zero, during travel, during pickup/delivery service and after return passed |
| Service and capacity | Early pickup, late delivery, invalid layers, insufficient capacity and oversized exclusive orders rejected |
| Input and time limits | Missing fields/arcs/links, duplicate or future orders, negative cost/time, nonpositive durations and return-horizon violations rejected |

Outputs:

- [Time-space stdout](space-time-output.txt)
- [Dynamic stdout](dynamic-output.txt)
- [Process-check results](check-results.json)
- [Machine-readable summary](summary.json)

Run the 36 process-level checks with:

```powershell
pwsh -File examples/verify.ps1
```

Each check verifies its exit code and expected output. Add `-WriteResults` to
refresh the fixture output files and `check-results.json` after a successful run.
Generated input variants are written under the ignored `artifacts/verification/` directory.
