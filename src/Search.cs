using System;
using System.Collections.Generic;
using System.Linq;
using Gurobi;

namespace LtAdr
{
    internal sealed class EpochResult
    {
        internal List<Route> Plan;
        internal List<Route> Pool = new List<Route>();
        internal bool Limited;
        internal double Objective = double.PositiveInfinity;
        internal readonly List<string> Notes = new List<string>();
    }

    // Only the final route choice is integral. A pricing probe uses the same
    // continuous RMP with the candidate columns present at upper bound zero.
    internal static class Search
    {
        internal const double Tol = 1e-6;
        internal static bool Binary(double value) => (value >= -Tol && value <= Tol) ||
            (value >= 1 - Tol && value <= 1 + Tol);
        internal static bool Close(double a, double b) =>
            !double.IsInfinity(a) && !double.IsInfinity(b) &&
            Math.Abs(a - b) <= Tol + 1e-9 * Math.Max(Math.Abs(a), Math.Abs(b));

        internal static Decision Fractional(Solution lp, List<Decision> branches)
        {
            var used = new HashSet<string>(branches.Select(b => b.Id));
            var weights = new Dictionary<string, double>();
            var owner = new Dictionary<string, string>();
            foreach (var col in lp.Values)
                foreach (var e in col.Key.Edges)
                {
                    if (e.Connector || e.TransferControl || e.HandlingControl || used.Contains(e.Id)) continue;
                    owner[e.Id] = col.Key.Owner;
                    weights.TryGetValue(e.Id, out double previous);
                    weights[e.Id] = previous + col.Value;
                }
            var key = weights.Where(x => x.Value > Tol && x.Value < 1 - Tol)
                .OrderBy(x => Math.Abs(x.Value - 0.5)).ThenBy(x => x.Key, StringComparer.Ordinal)
                .Select(x => x.Key).FirstOrDefault();
            return key == null ? null : new Decision(owner[key], key, false);
        }

        // The paper score and the matrix reduced cost can have different signs
        // because the master includes service and transfer rows and uses
        // service incidence where the paper score uses arc incidence.
        internal static HashSet<Route> Proposals(IEnumerable<Route> missing, Solution probe, Action<string> log)
        {
            var batch = new HashSet<Route>();
            foreach (var target in missing.GroupBy(r => r.Owner))
            {
                var written = target.OrderBy(r => Pricing.Finite(probe.Written[r]))
                    .ThenBy(r => r.Key, StringComparer.Ordinal).First();
                var actual = target.OrderBy(r => Pricing.Finite(probe.Matrix[r]))
                    .ThenBy(r => r.Key, StringComparer.Ordinal).First();
                log("owner=" + target.Key + " eq=" + (written.Layer.IsVehicle ? "32" : "37") +
                    " printedMin=" + probe.Written[written] + " matrixAtPrinted=" + probe.Matrix[written] +
                    " matrixMin=" + probe.Matrix[actual] + " printedAtMatrix=" + probe.Written[actual]);
                if (probe.Written[written] < -Tol) batch.Add(written);
                if (probe.Matrix[actual] < -Tol) batch.Add(actual);
            }
            return batch;
        }

        internal static void CompleteBundle(Case c, List<Route> domain, HashSet<Route> batch, Action checkTime = null)
        {
            // Release independent columns from this probe only. Vehicles
            // supporting a proposal can bring other orders into the trial.
            void IncludeCarriers(Route p)
            {
                foreach (var leg in c.Legs(p.Owner))
                    foreach (var byOwner in domain.Where(r => r.Layer.IsVehicle && Paths.Supports(r, p, leg))
                        .GroupBy(r => r.Owner))
                    {
                        checkTime?.Invoke();
                        batch.Add(byOwner.OrderBy(r => r.Cost).First());
                        batch.Add(byOwner.OrderBy(r => r.Marks.Count).ThenBy(r => r.Cost).First());
                    }
            }
            foreach (var p in batch.Where(r => !r.Layer.IsVehicle && !r.Idle).ToList()) IncludeCarriers(p);
            var vehicles = batch.Where(v => v.Layer.IsVehicle && v.Marks.Count != 0).ToList();
            if (vehicles.Count == 0) return;
            var schedules = domain.Where(p => !p.Layer.IsVehicle && !p.Idle).ToLookup(p => p.Owner);
            foreach (var vehicle in vehicles)
                foreach (var marks in vehicle.Marks.Select(key => c.Segments[key]).GroupBy(u => u.Order))
                {
                    checkTime?.Invoke();
                    var match = Paths.MatchingPackage(schedules[marks.Key], vehicle, marks);
                    if (match != null && batch.Add(match)) IncludeCarriers(match);
                }
        }

        private sealed class Node
        {
            internal List<Decision> Branches = new List<Decision>();
            internal List<Route> Seed;
        }

        internal static EpochResult Solve(GRBEnv env, Graph graph, History history, List<Route> seed,
            Func<double> seconds, Action<string> log)
            => Run(graph, history, seed, seconds, log, (pool, form, fixedZero, budget) =>
                RouteMaster.Solve(env, graph, pool, form, false, fixedZero, budget, log));

        internal static EpochResult Run(Graph graph, History history, List<Route> seed,
            Func<double> seconds, Action<string> log,
            Func<List<Route>, Form, HashSet<Route>, double, Solution> solvePool)
        {
            var result = new EpochResult();
            var known = new Dictionary<string, Route>();
            var c = graph.Data;
            int visited = 0;
            double reserve = Math.Max(0, seconds() * .25);
            var open = new Queue<Node>();
            open.Enqueue(new Node { Seed = seed });
            void CheckTime()
            {
                if (seconds() <= 0) throw new TimeoutException("epoch budget");
            }
            double PricingBudget() => seconds() - (result.Plan == null ? reserve : 0);
            void CheckPricing()
            {
                if (PricingBudget() <= 0) throw new TimeoutException("pricing reserve");
            }
            Solution Optimize(List<Route> pool, Form form, HashSet<Route> fixedZero = null, bool pricing = false)
            {
                double budget = pricing ? PricingBudget() : seconds();
                if (budget <= 0) throw new TimeoutException(pricing ? "pricing reserve" : "epoch budget");
                var answer = solvePool(pool, form, fixedZero, budget);
                if (answer.Optimal && !answer.Feasible)
                    throw new InvalidOperationException("Optimal status without a solution.");
                if (answer.Feasible) Pricing.Finite(answer.Objective);
                if (pricing && answer.Status == "TIME_LIMIT") return answer;
                if (answer.Status == "TIME_LIMIT" && !(form == Form.Integer && answer.Feasible))
                    throw new TimeoutException("restricted solve budget");
                return answer;
            }

            try
            {
                while (open.Count != 0 && visited < c.MaxNodes)
                {
                    var node = open.Dequeue();
                    string label = "node=" + (++visited) + " ";
                    var domain = Paths.Domain(graph, history, node.Branches, node.Seed, out bool truncated,
                        CheckTime, message => log(label + message));
                    if (truncated) result.Notes.Add(label + "bounded path search");
                    var old = new HashSet<string>(node.Seed.Select(r => r.Key));
                    var pool = domain.Where(r => r.Idle || old.Contains(r.Key)).ToList();
                    var lp = Optimize(pool, Form.P3);
                    if (!lp.Optimal && lp.Status == "INFEASIBLE" && pool.Count < domain.Count)
                    {
                        // An empty child coverage row can be repaired only by
                        // branch-compatible paths. It is not a global bound.
                        log(label + "restricted feasibility repair");
                        pool = domain.ToList();
                        lp = Optimize(pool, Form.P3);
                    }
                    if (!lp.Optimal)
                    {
                        result.Notes.Add(label + "restricted LP " + lp.Status);
                        continue;
                    }
                    Pricing.Finite(lp.Objective);
                    for (int round = 0; ; ++round)
                    {
                        if (round >= c.MaxRounds)
                        {
                            if (truncated || pool.Count < domain.Count) result.Notes.Add(label + "pricing budget");
                            break;
                        }
                        try
                        {
                            CheckPricing();
                            if (lp.Prices == null) throw new InvalidOperationException("Missing optimal P3 prices.");
                            string pass = label + "round=" + round + " ";
                            var candidates = Paths.Expand(graph, history, node.Branches, domain, lp.Prices,
                                out bool clipped, CheckPricing, message => log(pass + message));
                            if (clipped) result.Notes.Add(pass + "bounded pricing search");
                            var missing = new HashSet<Route>(candidates.Except(pool));
                            if (missing.Count == 0) break;

                            // Only the fixed probe includes every new vehicle's
                            // own W and capacity rows. Recompute both scores here.
                            var probe = Optimize(candidates, Form.P3, missing, pricing: true);
                            if (probe.Status == "TIME_LIMIT") throw new TimeoutException("probe budget");
                            if (!probe.Optimal || !Close(probe.Objective, lp.Objective))
                                throw new InvalidOperationException("Fixed probe changed LP feasibility or objective: " + probe.Status);
                            var batch = Proposals(missing, probe, log);
                            int proposed = batch.Count;
                            CompleteBundle(c, candidates, batch, CheckPricing);
                            bool complementary = proposed == 0;
                            var trial = complementary ? candidates.ToList() : pool.Union(batch).ToList();
                            var expanded = Optimize(trial, Form.P3, pricing: true);
                            if (expanded.Status == "TIME_LIMIT") throw new TimeoutException("release budget");
                            if (!expanded.Optimal || (Pricing.Finite(expanded.Objective) > lp.Objective &&
                                !Close(expanded.Objective, lp.Objective)))
                                throw new InvalidOperationException("Released LP failed expansion check: " + expanded.Status);

                            // Lift a trial solution to the probe matrix by
                            // setting omitted routes and their W to zero.
                            // Each package use is at most one by choice, so
                            // their product rows hold. With nonnegative RC on
                            // every release, the old dual bound still holds.
                            // Small negative RC can accumulate across owners.
                            double minimum = trial.Where(missing.Contains).Min(r => probe.Matrix[r]);
                            double gain = Pricing.Finite(lp.Objective - expanded.Objective);
                            bool improved = gain > 0 && !Close(lp.Objective, expanded.Objective);
                            // Only the fixed probe supplies these RCs. A base
                            // objective within tolerance can differ from it.
                            bool probeImproved = expanded.Objective < probe.Objective &&
                                !Close(probe.Objective, expanded.Objective);
                            log(pass + "negativeProposals=" + proposed + " complementary=" + complementary +
                                " newColumns=" + (candidates.Count - domain.Count) + " base=" + lp.Objective +
                                " fixed=" + probe.Objective + " released=" + expanded.Objective +
                                " minReleasedRC=" + minimum + " LPgain=" + gain + " improved=" + improved +
                                " probeImproved=" + probeImproved);
                            if (minimum >= 0 && probeImproved)
                                throw new InvalidOperationException("LP improved with nonnegative released reduced costs.");
                            domain = candidates;
                            if (complementary && !improved) break;
                            pool = trial;
                            lp = expanded;
                        }
                        catch (TimeoutException ex)
                        {
                            result.Notes.Add(label + ex.Message + ", retaining previous LP");
                            break;
                        }
                    }

                    foreach (var r in pool) known[r.Key] = r;
                    var childPool = new HashSet<Route>(pool);
                    void TryInteger(List<Route> choices, string phase)
                    {
                        var integer = Optimize(choices, Form.Integer);
                        log(label + phase + " columns=" + choices.Count + " status=" + integer.Status +
                            " incumbent=" + integer.Feasible + " objective=" +
                            (integer.Feasible ? integer.Objective.ToString() : "N/A"));
                        if (!integer.Optimal) result.Notes.Add(label + phase + " " + integer.Status);
                        if (!integer.Feasible || !(integer.Optimal || integer.Status == "TIME_LIMIT")) return;
                        var plan = integer.Values.Where(x => x.Value > 0.5).Select(x => x.Key).ToList();
                        Execution.Validate(graph, history, plan);
                        double objective = Execution.Cost(c, plan);
                        if (!Close(objective, integer.Objective)) throw new InvalidOperationException("Integer cost mismatch.");
                        foreach (var r in plan)
                        {
                            known[r.Key] = r;
                            childPool.Add(r);
                        }
                        if (objective < result.Objective)
                        {
                            result.Plan = plan;
                            result.Objective = objective;
                        }
                        if (!integer.Optimal) throw new TimeoutException("integer incumbent only");
                    }
                    TryInteger(pool, "priced integer");
                    // Complementary choices can still improve integrality. This
                    // separate trial is neither a price nor a global certificate.
                    if (pool.Count < domain.Count) TryInteger(domain, "complementary integer");

                    var branch = Fractional(lp, node.Branches);
                    if (branch != null)
                    {
                        foreach (bool use in new[] { false, true })
                            open.Enqueue(new Node {
                                Seed = childPool.ToList(), Branches = new List<Decision>(node.Branches) {
                                    new Decision(branch.Owner, branch.Id, use) }
                            });
                    }
                    else if (lp.Values.Values.Any(x => x > Tol && x < 1 - Tol))
                        result.Notes.Add(label + "fractional without an available original arc");
                    else if (lp.FractionalProducts) result.Notes.Add(label + "fractional W without an available original arc");
                    else log(label + "integral restricted choice only");
                }
            }
            catch (TimeoutException ex) { result.Notes.Add("open: " + ex.Message); }
            if (open.Count > 0) result.Notes.Add("pending nodes=" + open.Count);
            result.Limited = result.Notes.Count > 0;
            result.Pool = known.Values.ToList();
            return result;
        }
    }
}
