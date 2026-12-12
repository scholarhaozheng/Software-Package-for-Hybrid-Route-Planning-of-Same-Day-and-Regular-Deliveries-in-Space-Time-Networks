# Validation results

## C# verification — 2026-12-13

| Check | Result |
| --- | --- |
| Research build | 29 repository source files plus four external auxiliary files; .NET Framework 4.7.2 x64; 0 errors, 31 warnings |
| Managed C# regressions | 31 passed, 0 failed |
| Gurobi optimization probe | `UNAVAILABLE`: matching native library not found; `-RequireNative` returned exit code 2 |
| Synthetic examples | Both .NET 10 projects built with 0 errors and 0 warnings; 40 process checks passed |
| Pseudocode model checks | All 19 checks passed |
| Source inventory | 29 research files: 9 with implementation changes, 3 with comment-only changes, 17 identical to baseline `866b7446` |

The research checks cover integer tolerances, solver availability guards, column identity, per-fragment cost accounting, order arrival filtering, TS/RS preferences, constructor initialization, committed actions, unused vehicle connectors, pricing coefficients, branch indexes and complete path extraction. The unused-vehicle fixture uses the source's distinct `veh1` and `vehOut1` identifiers. Example cases cover accumulated cost overflow, a finite alternative route and the combined committed-prefix/suffix cost.

The build links four auxiliary files from an external source directory. The [research verification project](research/README.md) records managed checks separately from the native optimization probe. Results are in [research-results.json](research-results.json), the [example test records](../examples/validation/RESULTS.md) and [repository-checks.json](repository-checks.json).

Full research optimization, dynamic-plan transitions and paper experiments were not executed. Model assumptions and implementation scope are described in the [technical notes](../docs/TECHNICAL_NOTES.md).

## Source and example checks — 2026-11-28

| Test | Result |
| --- | --- |
| C# source comparison with baseline `866b7446` | All 29 files match |
| Equation references and module links | Equations 1–40 have module entries |
| README and documentation links | Local file, image and heading links resolve |
| Space-time route example | Passed; truck cost 9, robot cost 3 |
| Dynamic order example | Passed; `r2` accepted, `r3` rejected, return at time 10 |
| Non-advancing arc input | Rejected with exit code 1 |
| Duplicate order input | Rejected with exit code 1 |
| Custom inputs and commitment boundaries | Passed; empty batches, renamed orders, single-site service, idle vehicles, and updates during travel or service |
| Example process checks | 36 passed; exit codes and expected output checked |

Both valid cases exit with code 0. Console output and process results are available in the [example test records](../examples/validation/RESULTS.md).

The checks cover the synthetic examples, source integrity and documentation consistency.

## Pseudocode model checks — 2026-12-12

[check_pseudocode_models.py](check_pseudocode_models.py) passed **19 checks** using Python's standard library. The fixtures evaluate small carrier-flow models by exhaustive binary enumeration and use exact arithmetic for fractional assignments and dual coefficients.

| Check group | Cases covered |
| --- | --- |
| Carrier support and transfers | Unsupported service, legal truck–robot segments, both handling actions, mismatched terminal/time, carrier continuity and unserved choices |
| Capacity and integrality | Shared capacity across orders, carrier-specific no-sharing loads, repeated occupancy and fractional carrier flow with integral route choices |
| Pricing | Capacity-dual sign, 100 vehicle/package coefficient comparisons against `c - A^T Pi`, and the redundant-upper-bound counterexample |
| Dynamic boundaries | Residual/full source and cost distinction, in-progress delivery, repeated pickup, unauthorized carrier changes, superseded rejection penalties and non-finite accumulated cost |

In the unsupported-service fixture, the product-only model admits cost **1** without an operating vehicle. The carrier-flow model returns the physically feasible minimum **11**, matching the independent enumeration. The legal segmented-transfer fixture remains feasible.

These checks evaluate small mathematical models and event transitions; they do not execute `.pseudo` files. The repository check passed for 29 baseline C# files, 17 pseudocode modules, all 40 equation mappings and local documentation links.

## Run the checks

With Python 3, .NET 10 and PowerShell 7 installed, run from the repository root:

```powershell
python validation/check_repository.py
python validation/check_pseudocode_models.py
pwsh -File examples/verify.ps1
```

The repository check verifies source integrity, project and module references, pseudocode headers, equation mappings and documentation links. Recorded results are in [repository-checks.json](repository-checks.json); pass `--write` to update this file. See [BUILD.md](../docs/BUILD.md) for the example entry points.
