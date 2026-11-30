# Dynamic orders and a frozen route prefix

```powershell
dotnet run --project examples/02-dynamic-update/DynamicUpdate.csproj
```

The input has one vehicle, four locations and a complete directed travel table.
Order `r1` is already accepted. At time 3 its pickup at A is complete, so the vehicle
is at A carrying `r1`. The update receives feasible `r2` and infeasible `r3`.

The procedure is:

1. Freeze every step that started before the update time. An in-progress step is
   committed through its end; the new suffix starts after that end.
2. Derive the current location, time, picked orders and delivered orders from this
   prefix.
3. Consider newly released orders in input order. Enumerate precedence-feasible
   suffixes for the accepted set plus the candidate. Enforce capacity, service
   duration, release times, delivery deadlines and the return horizon.
4. Accept a candidate with a feasible suffix; otherwise retain the current accepted
   set and suffix. Minimize remaining travel cost, breaking ties by return time.
5. Combine the unchanged prefix and the new suffix; check the entire route again.

`Planner.Solve(location, time, orders, picked, delivered)` returns a suffix `Plan`
or `null`. `Planner.CheckPlan` independently checks the final sequence.

Expected: two frozen steps, onboard `r1`, acceptance of `r2`, rejection of `r3`,
remaining travel cost 4 and return time 10. Existing accepted orders remain mandatory.

<picture>
  <source media="(max-width: 600px)" srcset="../../assets/figures/dynamic-update-mobile.svg">
  <img src="../../assets/figures/dynamic-update.svg" alt="Before and after the update: preserve D to A and pickup r1 through time 3; add a pickup at C, serve r1 and r2 at B, and return to D at time 10.">
</picture>

| Event | Before the update | After the update |
| --- | --- | --- |
| Pick up `r1` at A | 2–3 | 2–3, unchanged |
| Pick up `r2` at C | — | 4–5 |
| Deliver `r1` at B | 5–6 | 6–7 |
| Deliver `r2` at B | — | 7–8 |
| Return to D | 8 | 10 |

The original route has travel cost 6; the updated route also has travel cost 6.
At time 3 the D → A leg has already used cost 2, leaving suffix travel cost 4.
Additional service takes two time units. The [console output](../validation/dynamic-output.txt)
lists every movement and service interval.

## Use another input

Pass a JSON path after `--`, following the [example guide](../README.md). `accepted`
and `incoming` are arrays and may be empty. Every incoming order must be visible by
`now`; candidates are considered in their supplied order, which defines admission
priority. The scheduler minimizes suffix travel cost among feasible service
sequences, then chooses the earliest return among equal-cost plans.

`links` supplies a direct duration and cost for every pair of different locations.
Locations are collected from the depot, orders and links. When every service is at
the depot, `links` may be empty: pickup and delivery still consume service time,
while travel time and cost are zero. An empty table cannot connect distinct sites.
`serviceTime` is the duration of each pickup and delivery. `latestDelivery` is a
service-completion deadline, and `horizon` includes the final return to the depot.
An idle vehicle waits until `now`. A step already underway completes before the
replacement suffix starts.

The [verification script](../verify.ps1) checks updates during travel and service,
at time zero, after return, with no new orders and with an initially empty vehicle.
