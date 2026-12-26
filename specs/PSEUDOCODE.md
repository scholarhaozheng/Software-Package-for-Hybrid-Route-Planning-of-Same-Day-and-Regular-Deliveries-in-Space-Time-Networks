# Pseudocode notation

The [17 modules](../pseudocode/README.md) describe the C# research program. Each `SOURCE src/File.cs Type.Method` line refers to a method in that file. Nested builders are identified by their enclosing file. A constructor repeats its class name, as in `Route.Route`. A heading can describe an overload, a branch of a method or a phase of a longer loop. Local helpers remain in that procedure.

- `PURPOSE`, `INPUT` and `OUTPUT` define each module's scope. `EQUATIONS` uses the article's equation numbers. Arc family numbers in the procedures follow the corrected proof. The [catalog](NETWORK_RULES.md) also lists the submission numbering.
- Indentation groups statements. `:=` denotes assignment, `=` in a condition denotes equality and `OUT` returns an additional value. `#` marks explanatory text. A required condition rejects an invalid path when filtering paths or raises an error when checking a model or dispatch.
- Iteration over a collection uses the source order unless sorting is specified. A set of route keys compares identities across snapshots. A set of route objects within one pricing round retains the existing objects for solver lookups.
- `S` and `T` denote layer source and sink. The family 3 connector means unused on a vehicle layer and unserved on a package layer. A zero-cost active path still has its own identity.
- `l` is a vehicle route, `q` a complete package route, `u` a service unit and `a` a physical resource. In operational products a unit is one uninterrupted leg. The whole-order diagnostic groups legs by package. The [model](../docs/MODEL.md) defines the product rows and signs.
- `Written` applies the paper's scoring expressions to the chosen row set. `Matrix` uses the actual LP coefficients and duals. A search weight may omit rows that do not yet exist. A path, a pricing proposal and a selected route are three different stages.
- `Search.Binary` tests distance to zero or one with tolerance `1e-6`. `Search.Close` compares finite objectives using absolute and relative tolerances. `Search.Tol` also governs negative proposals and fractional branching.
- Network time uses integer minutes. `seconds()` is a live wall-clock budget. A timeout can leave a validated incumbent or require retention of the previous schedule.

See [interfaces](INTERFACES.md) for call boundaries and the [equation map](../docs/PAPER_MAP.md) for the corresponding procedures.
