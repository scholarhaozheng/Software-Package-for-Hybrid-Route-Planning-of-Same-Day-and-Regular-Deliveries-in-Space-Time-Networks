using System;
using System.Collections.Generic;
using System.Linq;

namespace LtAdr
{
    // Full-horizon decisions: the prefix is part of every subsequent route,
    // so the previous objective is never added a second time.
    internal sealed class History
    {
        private readonly int cut;
        private readonly Dictionary<string, HashSet<string>> required = new Dictionary<string, HashSet<string>>();
        private readonly HashSet<string> accepted = new HashSet<string>();
        private readonly Dictionary<string, double> cost = new Dictionary<string, double>();
        internal History(IEnumerable<Route> oldPlan, int implementationTime)
        {
            cut = implementationTime;
            foreach (var route in oldPlan)
            {
                if (route.Idle) continue;
                if (!route.Layer.IsVehicle) accepted.Add(route.Owner);
                var past = new HashSet<string>();
                foreach (var e in route.Edges)
                {
                    if (e.Connector || e.CommitTime >= cut) continue;
                    past.Add(e.Id);
                }
                if (past.Count > 0)
                {
                    required.Add(route.Owner, past);
                    foreach (var e in route.Edges.Where(e => past.Contains(e.Id))) cost.Add(e.Id, e.Cost);
                }
            }
        }

        internal bool Accepted(string order) => accepted.Contains(order);
        internal bool Requires(Edge e) => required.TryGetValue(e.Owner, out var ids) && ids.Contains(e.Id);
        internal bool Allows(Edge e) => e.Idle ? !Accepted(e.Owner) && !required.ContainsKey(e.Owner) :
            e.Connector || e.CommitTime >= cut || Requires(e);
        internal bool Accepts(Route r) => r.Edges.All(Allows) &&
            (!required.TryGetValue(r.Owner, out var ids) || ids.IsSubsetOf(r.Ids));

        internal void CheckGraph(Graph graph)
        {
            foreach (var entry in required)
            {
                if (!graph.Layers.TryGetValue(entry.Key, out var layer) || !entry.Value.IsSubsetOf(layer.ById.Keys))
                    throw new InvalidOperationException("Rebuild removed a committed action of " + entry.Key);
                if (entry.Value.Any(id => layer.ById[id].Cost != cost[id]))
                    throw new InvalidOperationException("Rebuild repriced a committed action of " + entry.Key);
            }
            if (!accepted.IsSubsetOf(graph.Layers.Keys))
                throw new InvalidOperationException("Rebuild removed an accepted order.");
        }
    }

    internal static class Execution
    {
        // The handover is outside (17). The midpoint lists all outgoing
        // units before incoming units, so a full vehicle can exchange loads
        // without an artificial overload. No time passes between these entries.
        internal static int InventoryChange(Edge e) =>
            (e.Mark != null ? 1 : 0) - (e.Send != null ? 1 : 0) - (e.Unloads ? 1 : 0);

        internal static double Cost(Case c, IEnumerable<Route> plan)
        {
            var cost = plan.Sum(r => r.Cost * (r.Layer.IsVehicle ? c.EtaK : c.EtaR));
            if (double.IsInfinity(cost) || double.IsNaN(cost)) throw new ArithmeticException("Invalid plan cost.");
            return cost;
        }

        internal static bool ValidRoute(Case c, Route r)
        {
            if (r.Idle) return r.Edges.Count == 1;
            if (r.Edges[0].Family != 1 || r.Edges.Last().Family != 2) return false;
            var passed = new HashSet<string>();
            foreach (var edge in r.Edges)
            {
                if (edge.IsTravelBetweenSites) passed.Clear();
                if (edge.PassPoint != null && !passed.Add(edge.PassPoint)) return false;
            }
            if (r.Layer.IsVehicle)
            {
                if (r.Edges.Count == 2) return false; // S -> home -> T is not a dispatch.
                var vehicle = c.Fleet[r.Owner];
                if (r.Edges.Sum(e => e.End - e.Start) > vehicle.Duty) return false;
                int aboard = 0;
                foreach (var edge in r.Edges)
                {
                    aboard += InventoryChange(edge);
                    if (aboard < 0 || aboard > vehicle.Capacity) return false;
                }
                if (aboard != 0) return false;
                var delivered = r.Edges.Where(e => e.Unloads)
                    .Select(e => c.Legs(e.OperationOrder).Last().Key).ToList();
                if (delivered.Count != delivered.Distinct().Count() ||
                    !delivered.All(r.Marks.Contains)) return false;
                var sending = new HashSet<string>(r.Sends.Select(Transition.Sender));
                var receiving = new HashSet<string>(r.Receives.Select(Transition.Receiver));
                if (sending.Count != r.Sends.Count || receiving.Count != r.Receives.Count ||
                    !sending.IsSubsetOf(r.Marks) || !receiving.IsSubsetOf(r.Marks)) return false;
                foreach (string mark in r.Marks)
                {
                    var leg = c.Segments[mark];
                    if (leg.Mode != vehicle.Mode || leg.Home != vehicle.Home ||
                        (leg.Index > 0) != receiving.Contains(mark) ||
                        (leg.Index + 1 < c.Legs(leg.Order).Count) != sending.Contains(mark)) return false;
                    var board = r.Edges.Single(e => e.Mark == mark);
                    if (leg.Index + 1 == c.Legs(leg.Order).Count &&
                        !r.Edges.Any(e => e.Unloads && e.OperationOrder == leg.Order &&
                            e.CommitTime >= board.End)) return false;
                    if (sending.Contains(mark) && r.Edges.Single(e => e.Send != null &&
                        Transition.Sender(e.Send) == mark).CommitTime < board.End) return false;
                }
                return true;
            }
            var legs = c.Legs(r.Owner);
            if (!r.Sends.SetEquals(r.Receives) || r.Sends.Count != legs.Count - 1 ||
                r.Edges.Count(e => e.Family == 5 && e.HandlingMember) != 1 ||
                r.Edges.Count(e => e.Unloads) != 1) return false;
            int stage = 0;
            foreach (var e in r.Edges)
            {
                if (e.Leg != null && e.Leg != legs[stage].Key) return false;
                if (e.Send == null) continue;
                if (stage + 1 >= legs.Count || Transition.Sender(e.Send) != legs[stage].Key) return false;
                stage++;
            }
            return stage == legs.Count - 1;
        }

        // Independent, integer-only validation. No product variable, solver
        // objective or dual value is trusted to establish operational service.
        internal static void Validate(Graph graph, History history, IReadOnlyList<Route> plan)
        {
            var c = graph.Data;
            history.CheckGraph(graph);
            if (plan.Count != graph.Layers.Count ||
                !new HashSet<string>(plan.Select(r => r.Owner)).SetEquals(graph.Layers.Keys))
                throw new InvalidOperationException("Require exactly one route per visible layer.");
            foreach (var r in plan)
            {
                if (r.Layer != graph.Layers[r.Owner] || !history.Accepts(r) || !ValidRoute(c, r))
                    throw new InvalidOperationException("Invalid path or history for " + r.Owner);
            }
            var vehicles = plan.Where(r => r.Layer.IsVehicle).ToList();
            var packages = plan.Where(r => !r.Layer.IsVehicle && !r.Idle).ToList();
            var carriers = new Dictionary<string, Route>();
            foreach (var v in vehicles)
                foreach (string mark in v.Marks)
                {
                    if (carriers.ContainsKey(mark)) throw new InvalidOperationException("Duplicate carrier " + mark);
                    carriers.Add(mark, v);
                }
            if (!new HashSet<string>(packages.SelectMany(p => c.Legs(p.Owner)).Select(x => x.Key))
                .SetEquals(carriers.Keys)) throw new InvalidOperationException("Missing or spurious carrier.");
            var load = new Dictionary<(string Owner, string Resource), int>();
            foreach (var p in packages)
            {
                foreach (string key in p.Sends)
                {
                    var sender = carriers[Transition.Sender(key)];
                    var receiver = carriers[Transition.Receiver(key)];
                    if (sender.Owner == receiver.Owner || !sender.Sends.Contains(key) || !receiver.Receives.Contains(key))
                        throw new InvalidOperationException("Mismatched physical handover " + key);
                }
                foreach (var e in p.Edges.Where(e => e.Resource != null))
                {
                    Route v = carriers[e.Leg];
                    if (!v.Resources.Contains(e.Resource))
                        throw new InvalidOperationException("Carrier misses a package movement " + e.Resource);
                    var key = (v.Owner, e.Resource);
                    int n = load.TryGetValue(key, out int used) ? used + 1 : 1;
                    if (n > c.Fleet[v.Owner].Capacity) throw new InvalidOperationException("Overload on " + e.Resource);
                    load[key] = n;
                }
            }
            var performed = Operations(vehicles);
            var requested = Operations(packages);
            if (!performed.SequenceEqual(requested))
                throw new InvalidOperationException("Loading or unloading is missing, duplicated or spurious.");
        }

        private static IEnumerable<string> Operations(IEnumerable<Route> routes) =>
            routes.SelectMany(r => r.Edges).Where(e => e.HandlingMember)
                .Select(e => e.Resource).OrderBy(id => id, StringComparer.Ordinal);
    }
}
