using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace LtAdr
{
    internal sealed class Dispatch
    {
        internal List<Route> Plan = new List<Route>();
        internal int Failed, Applied, Limited, Unseen, Pending;
        internal double Objective, Penalties, TotalGeneralizedCost;
        internal int Regular, Instant;
        internal double? Average => Regular + Instant == 0 ? (double?)null :
            TotalGeneralizedCost / (Regular + Instant);
    }

    internal static class Epochs
    {
        internal delegate EpochResult Planner(Graph graph, History history, List<Route> seed,
            Func<double> seconds, Action<string> log);

        internal static string PickupStatus(Order o, int cut) =>
            cut > o.PickMax ? "expired" : cut < Math.Max(o.PickMin, o.Release) ? "future" : "open";

        internal static IEnumerable<int> Times(Case c)
        {
            yield return -c.Pre;
            for (int t = 0; t < c.Horizon; t += c.Period) yield return t;
        }

        // Every input route belongs to the previous snapshot. Only stable action
        // identities cross the epoch boundary. Validation precedes publication.
        internal static Dispatch Run(Case c, Planner solve, Action<string> log)
        {
            var state = new Dispatch();
            var seed = new List<Route>();
            int last = -c.Pre;
            foreach (int time in Times(c))
            {
                last = time;
                var clock = Stopwatch.StartNew();
                double Seconds() => c.Seconds - Math.Min(1, c.Seconds * 0.1) - clock.Elapsed.TotalSeconds;
                int cut = time < 0 ? 0 : Math.Min(time + c.Delay, c.Horizon);
                var visible = c.Orders.Values.Where(o => o.Release <= time).Select(o => o.Id).ToArray();
                var history = new History(state.Plan, cut);
                log("epoch=" + time + " implementation=" + cut + " visible=" + visible.Length);
                string applied;
                try
                {
                    var graph = Network.Build(c, visible, () => {
                        if (Seconds() <= 0) throw new TimeoutException("network budget");
                    });
                    history.CheckGraph(graph);
                    var answer = solve(graph, history, new List<Route>(seed), Seconds, log);
                    foreach (string note in answer.Notes) log("epoch=" + time + " " + note);
                    if (answer.Plan == null) throw new InvalidOperationException("No usable integer plan.");
                    Execution.Validate(graph, history, answer.Plan);
                    double objective = Execution.Cost(c, answer.Plan);
                    if (!Search.Close(objective, answer.Objective)) throw new InvalidOperationException("Plan cost mismatch.");
                    var next = answer.Pool.Concat(answer.Plan).GroupBy(r => r.Key).Select(g => g.Last()).ToList();
                    if (clock.Elapsed.TotalSeconds >= c.Seconds)
                        throw new TimeoutException("epoch budget before application");
                    var unserved = answer.Plan.Where(r => !r.Layer.IsVehicle && r.Idle).ToList();
                    var windows = unserved.ToLookup(r => PickupStatus(c.Orders[r.Owner], cut));
                    applied = "applied=" + time + " weightedCost=" + objective + " storedColumns=" + next.Count +
                        " limited=" + answer.Limited + " expiredPickup=" + windows["expired"].Count() +
                        " unservedBeforePickupWindow=" + windows["future"].Count() +
                        " unservedWithinPickupWindow=" + windows["open"].Count();
                    state.Plan = answer.Plan.ToList();
                    seed = next;
                    state.Applied++;
                    if (answer.Limited) state.Limited++;
                }
                catch (Exception ex) when (!(ex is OutOfMemoryException))
                {
                    // Keep the entire old schedule and its column pool together.
                    // Before the first success all vehicles remain idle.
                    state.Failed++;
                    log("unresolved=" + time + " keepPrevious=" + (state.Applied > 0) +
                        " reason=" + ex.GetType().Name + " " + ex.Message);
                    continue;
                }
                log(applied);
            }

            var served = new HashSet<string>(state.Plan.Where(r => !r.Layer.IsVehicle && !r.Idle).Select(r => r.Owner));
            var missing = c.Orders.Values.Where(o => state.Plan.All(r => r.Owner != o.Id)).ToList();
            state.Unseen = c.Orders.Values.Count(o => o.Release > last);
            state.Pending = missing.Count - state.Unseen;
            state.Regular = served.Count(id => c.Orders[id].Regular);
            state.Instant = served.Count - state.Regular;
            // Sum separately to avoid losing the served cost when penalties are large.
            state.TotalGeneralizedCost = Execution.Cost(c, state.Plan.Where(r => r.Layer.IsVehicle || !r.Idle));
            state.Penalties = c.Orders.Values.Where(o => !served.Contains(o.Id)).Sum(o => c.EtaR * o.Penalty);
            state.Objective = state.TotalGeneralizedCost + state.Penalties;
            if (double.IsInfinity(state.Objective) || double.IsNaN(state.Objective))
                throw new ArithmeticException("Invalid day cost.");
            foreach (var o in missing) log("noDecision=" + o.Id + " released=" + o.Release +
                " reason=" + (o.Release > last ? "afterLastEpoch" : "pending") +
                " pickupAtHorizon=" + PickupStatus(o, c.Horizon));
            foreach (var r in state.Plan.Where(r => !r.Layer.IsVehicle && r.Idle))
                log("selectedUnserved=" + r.Owner + " pickupAtHorizon=" + PickupStatus(c.Orders[r.Owner], c.Horizon));
            string Rate(int n, int total) => total == 0 ? "N/A" : (100.0 * n / total).ToString("G8") + "%";
            log("appliedEpochs=" + state.Applied + " failedEpochs=" + state.Failed + " limitedEpochs=" + state.Limited +
                " submittedAfterLastEpoch=" + state.Unseen + " pending=" + state.Pending +
                " AR=" + Rate(state.Regular, c.Orders.Values.Count(o => o.Regular)) +
                " AS=" + Rate(state.Instant, c.Orders.Values.Count(o => !o.Regular)) +
                " SS/SR=" + Rate(state.Instant, state.Regular) +
                " Ps=" + served.Count + " weightedCost=" + state.Objective +
                " totalGeneralizedCost=" + state.TotalGeneralizedCost +
                " weightedPenalties=" + state.Penalties + " AC_excludingPenalties=" +
                (state.Average?.ToString("G12") ?? "N/A"));
            return state;
        }
    }
}
