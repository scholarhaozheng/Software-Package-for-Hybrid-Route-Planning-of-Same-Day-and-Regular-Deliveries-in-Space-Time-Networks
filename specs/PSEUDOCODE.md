# Pseudocode notation

The `.pseudo` files specify the separate vehicle/package route algorithm. Each module defines its purpose, inputs, outputs, references and procedures. `ASSUMPTIONS` records modeling or algorithm choices; `IMPLEMENTATION` notes describe the relationship to C# routines. Differences are summarized in [technical notes](../docs/TECHNICAL_NOTES.md).

The specification retains the paper's route decomposition and adds explicit carrier continuity, arc support and boundary-state contracts. The carrier-flow rows and their derived pricing coefficients are specified in [MODEL.md](../docs/MODEL.md); they are not a transcription of the paper's product rows or a description of unchanged C# behavior.

Records and signatures follow [INTERFACES.md](INTERFACES.md). Maps have declared defaults, route records are ordered, and keys are immutable. `REQUIRE` checks a precondition. Solver results contain both termination status and solution availability. Absent objectives and bounds remain unknown.

Network construction, master, pricing and export use the same cost convention. Physical routes, artificial initialization objects and unserved-package penalty routes have distinct roles. An arc's identity includes the full endpoint states and times.

`FullPlan` includes committed history; `ResidualCandidate` does not. Local path checks do not call global plan checks. A solver objective or an integral route vector alone is insufficient to construct a plan: the selected carrier flow must also be integral and validated. Resource limits apply to all nested solver calls through a shared budget.
