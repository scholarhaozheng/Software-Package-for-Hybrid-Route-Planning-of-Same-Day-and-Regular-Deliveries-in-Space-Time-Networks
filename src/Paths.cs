using System;
using System.Collections.Generic;
using System.Linq;

namespace LtAdr
{
    internal sealed class Decision
    {
        internal readonly string Owner, Id;
        internal readonly bool Use;
        internal Decision(string owner, string id, bool use) { Owner = owner; Id = id; Use = use; }
        internal bool Accepts(Route r) => r.Owner != Owner || r.Ids.Contains(Id) == Use;
    }

    // The initial search uses physical cost. Later rounds use the current
    // dual weights on the same graph with the same feasibility checks.
    internal static class Paths
    {
        private sealed class Label
        {
            internal Edge Edge;
            internal Label Parent;
            internal int Depth, Duty, Sequence, Aboard;
            internal double Cost, Bound;
            internal IEnumerable<Edge> Reverse()
            {
                for (var p = this; p.Edge != null; p = p.Parent) yield return p.Edge;
            }
        }

        // A path through the DAG can use a required edge at most once.
        // Maximize their count first, then minimize cost for that count.
        // This detects skipped midpoint choices even when time has not advanced.
        private static Dictionary<string, (int Required, double Cost)> TailCosts(List<Edge> edges,
            Func<Edge, double> weight, HashSet<string> required, Action checkTime)
        {
            int visits = 0;
            var reverse = edges.ToLookup(e => {
                if ((visits++ & 255) == 0) checkTime?.Invoke();
                return e.To;
            });
            var count = new Dictionary<string, int>();
            foreach (var e in edges)
            {
                if ((visits++ & 255) == 0) checkTime?.Invoke();
                if (!count.ContainsKey(e.From)) count[e.From] = 0;
                if (!count.ContainsKey(e.To)) count[e.To] = 0;
                count[e.From]++;
            }
            var queue = new Queue<string>(count.Where(x => x.Value == 0).Select(x => x.Key));
            var dist = new Dictionary<string, (int Required, double Cost)> { ["T"] = (0, 0) };
            int seen = 0;
            while (queue.Count > 0)
            {
                var node = queue.Dequeue();
                seen++;
                foreach (var e in reverse[node])
                {
                    if ((visits++ & 255) == 0) checkTime?.Invoke();
                    if (dist.TryGetValue(node, out var suffix))
                    {
                        int hits = suffix.Required + (required.Contains(e.Id) ? 1 : 0);
                        double candidate = Pricing.Finite(suffix.Cost + weight(e));
                        if (!dist.TryGetValue(e.From, out var old) || hits > old.Required ||
                            (hits == old.Required && candidate < old.Cost))
                            dist[e.From] = (hits, candidate);
                    }
                    if (--count[e.From] == 0) queue.Enqueue(e.From);
                }
            }
            if (seen != count.Count) throw new InvalidOperationException("Cycle in a space-time layer.");
            return dist;
        }

        internal static List<Route> Enumerate(Case c, Layer layer, History history, List<Decision> branches,
            int limit, out bool truncated, Route package = null, Leg leg = null, Action checkTime = null,
            bool dedicated = false, ISet<string> existing = null, Route companion = null, Leg other = null,
            Func<Edge, double> weight = null, Route carrier = null)
        {
            checkTime?.Invoke();
            var result = new List<Route>();
            truncated = false;
            var required = new HashSet<string>();
            var forbidden = new HashSet<string>();
            foreach (var d in branches.Where(d => d.Owner == layer.Id))
                (d.Use ? required : forbidden).Add(d.Id);
            var marked = carrier?.Marks.Select(key => c.Segments[key]).Where(u => u.Order == layer.Id).ToList();
            if (carrier != null && (layer.IsVehicle || marked.Count == 0))
                throw new ArgumentException("Expected a vehicle serving this package layer.");
            var available = new List<Edge>();
            int visits = 0;
            foreach (var edge in layer.Edges)
            {
                if ((visits++ & 255) == 0) checkTime?.Invoke();
                if (history.Requires(edge)) required.Add(edge.Id);
                if (edge.Idle || !history.Allows(edge) || forbidden.Contains(edge.Id)) continue;
                // Only constrain the package legs carried by this vehicle. A
                // handover has no Leg and encodes both parties on one edge.
                if (carrier != null)
                {
                    if (edge.Leg != null && carrier.Marks.Contains(edge.Leg) && edge.Resource != null &&
                        !carrier.Resources.Contains(edge.Resource)) continue;
                    if (edge.Send != null && carrier.Marks.Contains(Transition.Sender(edge.Send)) &&
                        !carrier.Sends.Contains(edge.Send)) continue;
                    if (edge.Receive != null && carrier.Marks.Contains(Transition.Receiver(edge.Receive)) &&
                        !carrier.Receives.Contains(edge.Receive)) continue;
                }
                available.Add(edge);
            }
            // First try to avoid commitments to unrelated, unaccepted orders.
            if (dedicated && package != null)
                available.RemoveAll(e => {
                    string mark = e.Mark ?? (e.Send == null ? null : Transition.Sender(e.Send));
                    string order = e.OperationOrder ?? (mark == null ? null : c.Segments[mark].Order);
                    return order != null && order != package.Owner && !history.Accepted(order) && !required.Contains(e.Id);
                });
            var ids = new HashSet<string>(available.Select(e => e.Id));
            if (!required.IsSubsetOf(ids)) return result;
            bool AddRequirements(Route p, Leg unit)
            {
                if (p == null) return true;
                string give = p.Sends.SingleOrDefault(x => Transition.Sender(x) == unit.Key);
                string take = p.Receives.SingleOrDefault(x => Transition.Receiver(x) == unit.Key);
                if (p.Load.TryGetValue(unit.Key, out var load))
                foreach (string resource in load)
                {
                    checkTime?.Invoke();
                    var choices = available.Where(e => e.Resource == resource).ToList();
                    if (choices.Count == 0) return false;
                    if (choices.Count == 1) required.Add(choices[0].Id);
                }
                foreach (var test in new Func<Edge, bool>[] {
                    e => e.Mark == unit.Key,
                    e => give != null && e.Send == give,
                    e => take != null && e.Receive == take })
                {
                    var choices = available.Where(test).ToList();
                    if (choices.Count == 1) required.Add(choices[0].Id);
                }
                return available.Any(e => e.Mark == unit.Key) &&
                    (give == null || available.Any(e => e.Send == give)) &&
                    (take == null || available.Any(e => e.Receive == take));
            }
            if (!AddRequirements(package, leg) || !AddRequirements(companion, other)) return result;

            // Reject overlapping physical actions before the graph scan.
            var mandatory = required.Select(id => layer.ById[id]).OrderBy(e => e.Start).ToList();
            int until = 0;
            foreach (var action in mandatory.Where(e => e.End > e.Start))
            {
                if (action.Start < until) return result;
                until = action.End;
            }
            // Negative dual weights are valid on this DAG. The suffix bound
            // and the forward labels must use exactly the same weights.
            if (weight == null) weight = e => e.Cost;
            var suffix = TailCosts(available, weight, required, checkTime);
            if (!suffix.TryGetValue("S", out var start) || start.Required != required.Count) return result;
            // Keep every continuation covering the remaining obligations,
            // including higher-cost alternatives needed for feasible support.
            var outgoing = available.Where(e => suffix.TryGetValue(e.To, out var tail) &&
                tail.Required + (required.Contains(e.Id) ? 1 : 0) == suffix[e.From].Required).ToLookup(e => e.From);
            int next = 0, states = 0;
            var open = new SortedSet<Label>(Comparer<Label>.Create((a, b) => {
                int cmp = a.Bound.CompareTo(b.Bound);
                if (cmp == 0) cmp = b.Depth.CompareTo(a.Depth);
                return cmp != 0 ? cmp : a.Sequence.CompareTo(b.Sequence);
            })) { new Label() };
            while (open.Count != 0 && result.Count < limit && states < c.MaxStates)
            {
                if (states % 64 == 0) checkTime?.Invoke();
                Label here = open.Min;
                open.Remove(here);
                states++;
                if (here.Edge?.To == "T")
                {
                    var route = new Route(layer, here.Reverse().Reverse());
                    if ((existing == null || !existing.Contains(route.Key)) &&
                        required.IsSubsetOf(route.Ids) && history.Accepts(route) && Execution.ValidRoute(c, route) &&
                        (carrier == null || marked.All(u => Supports(carrier, route, u))) &&
                        (package == null || Supports(route, package, leg)) &&
                        (companion == null || Supports(route, companion, other))) result.Add(route);
                    continue;
                }
                foreach (var edge in outgoing[here.Edge?.To ?? "S"])
                {
                    if ((visits++ & 255) == 0) checkTime?.Invoke();
                    int duty = here.Duty + edge.End - edge.Start;
                    if (layer.IsVehicle && duty > c.Fleet[layer.Id].Duty) continue;
                    int aboard = layer.IsVehicle ? here.Aboard + Execution.InventoryChange(edge) : 0;
                    if (layer.IsVehicle && (aboard < 0 || aboard > c.Fleet[layer.Id].Capacity)) continue;
                    if (edge.Mark != null && here.Reverse().Any(a => a.Mark == edge.Mark)) continue;
                    if (edge.Send != null && layer.IsVehicle)
                    {
                        string unit = Transition.Sender(edge.Send);
                        if (!here.Reverse().Any(a => a.Mark == unit) ||
                            here.Reverse().Any(a => a.Send != null && Transition.Sender(a.Send) == unit)) continue;
                    }
                    if (edge.Unloads && layer.IsVehicle)
                    {
                        string unit = c.Legs(edge.OperationOrder).Last().Key;
                        if (!here.Reverse().Any(a => a.Mark == unit) ||
                            here.Reverse().Any(a => a.Unloads && a.OperationOrder == edge.OperationOrder)) continue;
                    }
                    if (edge.Resource != null && here.Reverse().Any(a => a.Resource == edge.Resource)) continue;
                    if (edge.PassPoint != null && here.Reverse().TakeWhile(a => !a.IsTravelBetweenSites)
                        .Any(a => a.PassPoint == edge.PassPoint)) continue;
                    double cost = Pricing.Finite(here.Cost + weight(edge));
                    open.Add(new Label { Edge = edge, Depth = here.Depth + 1, Duty = duty, Aboard = aboard, Cost = cost,
                        Parent = here, Sequence = checked(++next), Bound = Pricing.Finite(cost + suffix[edge.To].Cost) });
                }
            }
            truncated = open.Count != 0;
            return result;
        }

        internal static bool Supports(Route vehicle, Route package, Leg leg)
        {
            if (package.Idle || package.Owner != leg.Order || !vehicle.Marks.Contains(leg.Key)) return false;
            if (package.Load.TryGetValue(leg.Key, out var actions) && !actions.IsSubsetOf(vehicle.Resources))
                return false;
            return package.Sends.Where(x => Transition.Sender(x) == leg.Key).All(vehicle.Sends.Contains) &&
                package.Receives.Where(x => Transition.Receiver(x) == leg.Key).All(vehicle.Receives.Contains);
        }

        internal static Route MatchingPackage(IEnumerable<Route> choices, Route vehicle, IGrouping<string, Leg> marks)
            => choices.Where(p => p.Owner == marks.Key && marks.All(u => Supports(vehicle, p, u)))
                .OrderBy(p => p.Cost).ThenBy(p => p.Key, StringComparer.Ordinal).FirstOrDefault();

        internal static List<Route> Domain(Graph graph, History history, List<Decision> branches,
            IEnumerable<Route> inherited, out bool truncated, Action checkTime = null, Action<string> log = null)
        {
            history.CheckGraph(graph);
            bool clipped = false;
            var routes = new Dictionary<string, Route>();
            var c = graph.Data;
            void Add(Route r)
            {
                if (!routes.ContainsKey(r.Key) && history.Accepts(r) && branches.All(b => b.Accepts(r)) &&
                    Execution.ValidRoute(c, r)) routes.Add(r.Key, r);
            }
            foreach (var r in inherited)
            {
                checkTime?.Invoke();
                if (!graph.Layers.TryGetValue(r.Owner, out var layer) || !r.Ids.IsSubsetOf(layer.ById.Keys)) continue;
                Add(r.Layer == layer ? r : new Route(layer, r.Edges.Select(e => layer.ById[e.Id])));
            }
            var inheritedKeys = new HashSet<string>(routes.Keys);
            foreach (var layer in graph.Layers.Values)
            {
                foreach (var e in layer.Edges.Where(e => e.Idle)) Add(new Route(layer, new[] { e }));
                var candidates = Enumerate(c, layer, history, branches, c.MaxPaths, out bool shortList,
                    checkTime: checkTime, existing: inheritedKeys);
                clipped |= shortList;
                foreach (var route in candidates) Add(route);
            }
            clipped |= AddSupport(graph, history, branches, routes, null, null, clipped, checkTime, log);
            truncated = clipped;
            return routes.Values.OrderBy(r => r.Key, StringComparer.Ordinal).ToList();
        }

        // Search outside the known finite domain, including after a child
        // feasibility repair that has already released every known column.
        // Both package passes use the same exclusions. Retain the original
        // object for every known key because the master indexes by reference.
        internal static List<Route> Expand(Graph graph, History history, List<Decision> branches,
            List<Route> domain, Pricing prices, out bool truncated, Action checkTime, Action<string> log)
        {
            var routes = domain.ToDictionary(r => r.Key);
            var known = new HashSet<string>(routes.Keys);
            var packages = new List<Route>();
            truncated = false;
            foreach (var layer in graph.Layers.Values)
            {
                foreach (bool printed in layer.IsVehicle ? new[] { false } : new[] { true, false })
                {
                    checkTime?.Invoke();
                    var weight = prices.EdgeCost(graph.Data, layer, printed);
                    var found = Enumerate(graph.Data, layer, history, branches, 1, out bool partial,
                        checkTime: checkTime, existing: known, weight: weight);
                    string channel = layer.IsVehicle ? "vehicle-shared" : printed ? "package-37" : "package-matrix";
                    string label = "owner=" + layer.Id + " guide=" + channel;
                    if (found.Count == 0)
                    {
                        truncated |= partial;
                        log(label + (partial ? " state limit" : " no new path"));
                        continue;
                    }
                    var route = found[0];
                    log(label + " score=" + Pricing.Finite(route.Edges.Sum(weight)));
                    if (routes.ContainsKey(route.Key)) continue;
                    routes.Add(route.Key, route);
                    if (!layer.IsVehicle) packages.Add(route);
                }
            }
            truncated |= AddSupport(graph, history, branches, routes, packages, known, true, checkTime, log);
            checkTime?.Invoke();
            return routes.Values.OrderBy(r => r.Key, StringComparer.Ordinal).ToList();
        }

        private static bool AddSupport(Graph graph, History history, List<Decision> branches,
            Dictionary<string, Route> routes, List<Route> fresh, ISet<string> known, bool shared,
            Action checkTime, Action<string> log)
        {
            var packages = fresh ?? routes.Values.Where(r => !r.Layer.IsVehicle && !r.Idle).ToList();
            bool clipped = AddVehicleSupport(graph, history, branches, routes, packages, checkTime);
            if (packages.Count != 0 && (shared || clipped))
                clipped |= AddPairSupport(graph, history, branches, routes, packages, checkTime, log);

            // Reverse once, including vehicles found for pairs and vehicles
            // serving extra orders. The final leg search cannot recurse.
            var recheck = new List<Route>();
            clipped |= AddPackageSupport(graph, history, branches, routes, known, packages, recheck, checkTime, log);
            if (recheck.Count == 0) return clipped;
            var before = new HashSet<string>(routes.Keys);
            clipped |= AddVehicleSupport(graph, history, branches, routes, recheck, checkTime);
            // Secondary carriers can also serve unrelated orders. Report
            // unresolved matches and let a later round try them, without
            // recursively growing the current probe.
            var choices = routes.Values.Where(p => !p.Layer.IsVehicle && !p.Idle).ToLookup(p => p.Owner);
            int pending = 0;
            foreach (var v in routes.Values.Where(r => r.Layer.IsVehicle && !before.Contains(r.Key)))
            foreach (var group in v.Marks.Select(k => graph.Data.Segments[k]).GroupBy(u => u.Order))
            {
                checkTime?.Invoke();
                if (MatchingPackage(choices[group.Key], v, group) == null) pending++;
            }
            if (pending > 0) log?.Invoke("pendingPackageMatches=" + pending);
            return clipped || pending > 0;
        }

        private static bool AddVehicleSupport(Graph graph, History history, List<Decision> branches,
            Dictionary<string, Route> routes, List<Route> packages, Action checkTime)
        {
            var c = graph.Data;
            bool clipped = false;
            // Look for a compatible physical path for every package leg, even
            // if inexpensive empty vehicle routes used up the first path budget.
            foreach (var package in packages)
                foreach (var leg in c.Legs(package.Owner))
                    foreach (var vehicle in c.Fleet.Values.Where(v => v.Mode == leg.Mode && v.Home == leg.Home))
                    {
                        checkTime?.Invoke();
                        bool Match(Route r) => r.Owner == vehicle.Id && Supports(r, package, leg);
                        if (routes.Values.Any(r => Match(r) && r.Marks.All(m => m == leg.Key ||
                            history.Accepted(c.Segments[m].Order)))) continue;
                        foreach (bool dedicated in new[] { true, false })
                        {
                            var support = Enumerate(c, graph.Layers[vehicle.Id], history, branches, 1,
                                out bool partial, package, leg, checkTime, dedicated);
                            clipped |= partial && support.Count == 0;
                            foreach (var r in support)
                                if (!routes.ContainsKey(r.Key)) routes.Add(r.Key, r);
                            if (routes.Values.Any(Match)) break;
                        }
                    }
            return clipped;
        }

        private static bool AddPairSupport(Graph graph, History history, List<Decision> branches,
            Dictionary<string, Route> routes, List<Route> packages, Action checkTime, Action<string> log)
        {
            var c = graph.Data;
            bool clipped = false;
            // Put fresh schedules first to avoid spending this round's pair
            // budget repeating old combinations. Also try fresh + inherited.
            var targets = new HashSet<Route>(packages);
            foreach (var vehicle in c.Fleet.Values)
            {
                checkTime?.Invoke();
                var options = packages.Concat(routes.Values.Where(r => !r.Layer.IsVehicle && !r.Idle && !targets.Contains(r)))
                    .SelectMany(p => c.Legs(p.Owner).Where(l => l.Mode == vehicle.Mode && l.Home == vehicle.Home)
                        .Select(l => (P: p, L: l)))
                    .GroupBy(z => z.L.Key + "|" + string.Join(";", z.P.Edges.Where(e => e.Leg == z.L.Key ||
                        (e.Send != null && (Transition.Sender(e.Send) == z.L.Key ||
                        Transition.Receiver(e.Send) == z.L.Key))).Select(e => e.Id)))
                    .Select(group => group.First()).ToList();
                int attempts = 0, added = 0;
                bool capped = false, partialSearch = false;
                for (int i = 0; !capped && i < options.Count && targets.Contains(options[i].P); ++i)
                for (int j = i + 1; j < options.Count; ++j)
                {
                    checkTime?.Invoke();
                    if (options[i].P.Owner == options[j].P.Owner) continue;
                    // Report only a budget that actually skips an eligible pair.
                    if (attempts >= c.MaxStates || added >= c.MaxPaths)
                    {
                        capped = true;
                        break;
                    }
                    attempts++;
                    var a = options[i];
                    var b = options[j];
                    if (routes.Values.Any(r => r.Owner == vehicle.Id && Supports(r, a.P, a.L) &&
                        Supports(r, b.P, b.L))) continue;
                    var support = Enumerate(c, graph.Layers[vehicle.Id], history, branches, 1, out bool partial,
                        a.P, a.L, checkTime, companion: b.P, other: b.L);
                    partialSearch |= partial && support.Count == 0;
                    foreach (var r in support) { routes.Add(r.Key, r); added++; }
                }
                clipped |= capped || partialSearch;
                log?.Invoke("owner=" + vehicle.Id + " pairAttempts=" + attempts + " pairAdded=" + added +
                    " pairClipped=" + (capped || partialSearch));
            }
            return clipped;
        }

        private static bool AddPackageSupport(Graph graph, History history, List<Decision> branches,
            Dictionary<string, Route> routes, ISet<string> known, List<Route> packages, List<Route> recheck,
            Action checkTime, Action<string> log)
        {
            var c = graph.Data;
            bool clipped = false;
            var checkedPackages = new HashSet<Route>(packages);
            // Freeze the vehicle set before adding any paths. Each request
            // needs one full package path matching all its marks on that vehicle.
            var targets = routes.Values.Where(r => r.Layer.IsVehicle && r.Marks.Count != 0)
                .OrderBy(v => known != null && known.Contains(v.Key))
                .SelectMany(v => {
                    checkTime?.Invoke();
                    return v.Marks.Select(key => c.Segments[key]).GroupBy(u => u.Order)
                        .Select(group => (Vehicle: v, Marks: group));
                }).ToLookup(t => t.Marks.Key);
            if (targets.Count == 0) return false;
            var schedules = routes.Values.Where(p => !p.Layer.IsVehicle && !p.Idle).ToLookup(p => p.Owner);
            foreach (var order in targets)
            {
                var choices = schedules[order.Key].ToList();
                int attempts = 0, added = 0;
                bool limited = false;
                foreach (var t in order)
                {
                    checkTime?.Invoke();
                    var match = MatchingPackage(choices, t.Vehicle, t.Marks);
                    // Retry previously unpaired vehicles after fresh ones
                    // without repeating a completed support search.
                    if (match != null && known != null && known.Contains(t.Vehicle.Key)) continue;
                    if (match == null)
                    {
                        if (attempts >= c.MaxStates || added >= c.MaxPaths)
                        {
                            limited = true;
                            continue;
                        }
                        attempts++;
                        var found = Enumerate(c, graph.Layers[order.Key], history, branches, 1,
                            out bool partial, checkTime: checkTime, carrier: t.Vehicle);
                        if (found.Count == 0)
                        {
                            limited |= partial;
                            continue;
                        }
                        match = found[0];
                        routes.Add(match.Key, match);
                        choices.Add(match);
                        added++;
                    }
                    // A reused schedule can still need another carrier on an
                    // unmarked leg, especially after an earlier bounded search.
                    if (checkedPackages.Add(match)) recheck.Add(match);
                }
                clipped |= limited;
                log?.Invoke("owner=" + order.Key + " packageAttempts=" + attempts + " packageAdded=" + added +
                    " packageClipped=" + limited);
            }
            return clipped;
        }
    }
}
