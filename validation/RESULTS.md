# Validation results

Test date: **2026-11-28**.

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

These are mathematical counterexamples and event-level checks for the specification. They do not execute `.pseudo` files or constitute a solver implementation of the complete method. The C# research code and previously recorded example outputs were not changed. The repository check also passed: 29 baseline C# files, 17 pseudocode modules, all 40 equation mappings and local documentation links.

## Run the checks

With Python 3, .NET 10 and PowerShell 7 installed, run from the repository root:

```powershell
python validation/check_repository.py
python validation/check_pseudocode_models.py
pwsh -File examples/verify.ps1
```

The repository check verifies source integrity, project and module references, pseudocode headers, equation mappings and documentation links. Recorded results are in [repository-checks.json](repository-checks.json); pass `--write` to update this file. See [BUILD.md](../docs/BUILD.md) for the example entry points.
