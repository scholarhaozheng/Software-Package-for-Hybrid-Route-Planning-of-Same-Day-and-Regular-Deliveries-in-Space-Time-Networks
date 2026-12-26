using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Gurobi;

namespace LtAdr
{
    // P1. The literal whole-order product is an equation comparison only.
    // The operational model indexes entry into ts_r by transport leg and
    // enforces service, handling and transfer synchronization independently.
    internal static class DirectModel
    {
        internal static bool IsCarried(Edge edge) =>
            (edge.Family >= 4 && edge.Family <= 11) || edge.Family == 14 || edge.Family == 15;

        internal static string EntryKey(Edge vehicleArc, bool literal)
        {
            if (vehicleArc.Family != 12 || vehicleArc.TransferControl ||
                (vehicleArc.TransferStart.HasValue && vehicleArc.End > vehicleArc.Start)) return null;
            // Count each request marker once, excluding shared time and routing
            // through the midpoint. The sender already boarded on its own leg.
            if (!literal) return vehicleArc.Mark;
            string leg = vehicleArc.Mark ?? (vehicleArc.Send == null ? null : Transition.Sender(vehicleArc.Send));
            int separator = leg?.LastIndexOf('/') ?? -1;
            if (separator <= 0) throw new InvalidOperationException("Unidentified vehicle tfI: " + vehicleArc.Id);
            return leg.Substring(0, separator);
        }

        // (13) expressed as load minus available capacity, constrained to <= 0.
        internal static GRBQuadExpr CapacityExpression(IEnumerable<(GRBVar Use, GRBLinExpr Entries)> terms,
            GRBLinExpr physicalUse, int capacity)
        {
            var load = new GRBQuadExpr();
            foreach (var term in terms) load += term.Entries * term.Use;
            return load - capacity * physicalUse;
        }

        // Positive-time edges alone do not rule out cycles of instantaneous
        // connectors. Check the actual state graph before relying on unit flow.
        internal static void EnsureAcyclic(Layer layer)
        {
            var degree = new Dictionary<string, int>();
            foreach (var edge in layer.Edges)
            {
                if (!degree.ContainsKey(edge.From)) degree.Add(edge.From, 0);
                degree.TryGetValue(edge.To, out int incoming);
                degree[edge.To] = incoming + 1;
            }
            var queue = new Queue<string>(degree.Where(item => item.Value == 0).Select(item => item.Key));
            int remaining = degree.Count;
            while (queue.Count != 0)
            {
                string vertex = queue.Dequeue();
                remaining--;
                if (!layer.Out.TryGetValue(vertex, out var outgoing)) continue;
                foreach (var edge in outgoing)
                    if (--degree[edge.To] == 0) queue.Enqueue(edge.To);
            }
            if (remaining != 0) throw new InvalidOperationException("Cycle in direct layer " + layer.Id);
        }

        internal static Route ExtractRoute(Layer layer, IEnumerable<Edge> selected)
        {
            var next = new Dictionary<string, Edge>();
            foreach (var edge in selected)
            {
                if (next.ContainsKey(edge.From)) throw new InvalidOperationException("Branch in route " + layer.Id);
                next.Add(edge.From, edge);
            }
            var path = new List<Edge>();
            string node = "S";
            while (node != "T")
            {
                if (!next.TryGetValue(node, out var edge))
                    throw new InvalidOperationException("Broken or cyclic route " + layer.Id);
                next.Remove(node);
                path.Add(edge);
                node = edge.To;
            }
            if (next.Count != 0) throw new InvalidOperationException("Disconnected actions in route " + layer.Id);
            return new Route(layer, path);
        }

        private static GRBLinExpr Sum(IEnumerable<Edge> edges, Dictionary<Edge, GRBVar> y)
        {
            var result = new GRBLinExpr();
            foreach (var edge in edges) result.AddTerm(1, y[edge]);
            return result;
        }

        private static void AddLayer(GRBModel model, Layer layer, Case data, History history,
            Dictionary<Edge, GRBVar> y)
        {
            EnsureAcyclic(layer);
            double weight = layer.IsVehicle ? data.EtaK : data.EtaR;
            var duty = new GRBLinExpr();
            var balance = new Dictionary<string, GRBLinExpr>
            {
                { "S", new GRBLinExpr() }, { "T", new GRBLinExpr() }
            };
            bool mandatory = !layer.IsVehicle && history.Accepted(layer.Id);
            foreach (var edge in layer.Edges)
            {
                bool required = history.Requires(edge);
                bool allowed = history.Allows(edge) && !(mandatory && edge.Idle);
                if (required && !allowed)
                    throw new InvalidOperationException("Conflicting history for " + edge.Id);
                double cost = weight * edge.Cost;
                if (double.IsInfinity(cost) || double.IsNaN(cost))
                    throw new InvalidOperationException("Invalid weighted cost on " + edge.Id);
                var variable = model.AddVar(required ? 1 : 0, allowed ? 1 : 0, cost,
                    GRB.BINARY, "y_" + y.Count);
                y.Add(edge, variable);
                if (!balance.ContainsKey(edge.From)) balance.Add(edge.From, new GRBLinExpr());
                if (!balance.ContainsKey(edge.To)) balance.Add(edge.To, new GRBLinExpr());
                balance[edge.From].AddTerm(1, variable);
                balance[edge.To].AddTerm(-1, variable);
                if (layer.IsVehicle) duty.AddTerm(edge.End - edge.Start, variable);
            }

            // (6)-(12) S and T each aggregate all admissible times. Every other
            // state, including each transfer station and time, has zero balance.
            int row = 0;
            foreach (var state in balance)
                model.AddConstr(state.Value, GRB.EQUAL, state.Key == "S" ? 1 : state.Key == "T" ? -1 : 0,
                    "flow_" + layer.Id + "_" + row++);
            AddPassRows(model, layer, y);
            if (layer.IsVehicle)
            {
                model.AddConstr(duty, GRB.LESS_EQUAL, data.Fleet[layer.Id].Duty, "duty_" + layer.Id);
                var ends = layer.Edges.Where(e => e.Family == 2).ToLookup(e => e.From);
                foreach (var start in layer.Edges.Where(e => e.Family == 1 && ends.Contains(e.To)))
                    model.AddConstr(y[start] + Sum(ends[start.To], y), GRB.LESS_EQUAL, 1,
                        "dispatch_" + layer.Id + "_" + start.Start);
            }
        }

        // A visit ends only on travel between sites. The time-expanded
        // path can otherwise pass the same operation again at a later time.
        private static void AddPassRows(GRBModel model, Layer layer, Dictionary<Edge, GRBVar> y)
        {
            var points = layer.Edges.Where(e => e.PassPoint != null)
                .GroupBy(e => e.PassPoint).Where(g => g.Count() > 1).ToList();
            if (points.Count == 0) return;
            var moves = layer.Edges.Where(e => e.IsTravelBetweenSites)
                .GroupBy(e => e.Start).ToDictionary(g => g.Key, g => Sum(g, y));
            // Share the movement sum across all pass points at a minute.
            // Otherwise a dense travel layer is copied into every reset row.
            var reset = new Dictionary<int, GRBVar>();
            int row = 0;
            foreach (var point in points)
            {
                var passes = point.ToLookup(e => e.Start);
                int first = point.Min(e => e.Start), last = point.Max(e => e.Start);
                var resets = moves.Keys.Where(t => first < t && t < last).ToList();
                if (resets.Count == 0)
                {
                    model.AddConstr(Sum(point, y), GRB.LESS_EQUAL, 1, "pass_" + layer.Id + "_" + row++);
                    continue;
                }

                // Both pass I and travel take positive time. Unit flow cannot
                // start both at once, so a single lower bound per event keeps
                // the flag at one from a pass until the next selected move.
                GRBVar previous = null;
                foreach (int t in passes.Select(g => g.Key).Union(resets).OrderBy(t => t))
                {
                    string name = layer.Id + "_" + row++;
                    var used = Sum(passes[t], y);
                    if (previous is object) used.AddTerm(1, previous);
                    if (t == last)
                    {
                        model.AddConstr(used, GRB.LESS_EQUAL, 1, "pass_" + name);
                        break;
                    }
                    if (t > first && moves.TryGetValue(t, out var move))
                    {
                        if (!reset.TryGetValue(t, out var flag))
                        {
                            flag = model.AddVar(0, 1, 0, GRB.CONTINUOUS, "moved_" + layer.Id + "_" + t);
                            model.AddConstr(move - flag, GRB.EQUAL, 0, "move_" + layer.Id + "_" + t);
                            reset.Add(t, flag);
                        }
                        used.AddTerm(-1, flag);
                    }
                    previous = model.AddVar(0, 1, 0, GRB.CONTINUOUS, "passed_" + name);
                    model.AddConstr(used - previous, GRB.LESS_EQUAL, 0, "pass_" + name);
                }
            }
        }

        private static void AddServiceRows(GRBModel model, Graph graph, Dictionary<Edge, GRBVar> y)
        {
            var vehicles = graph.Vehicles.SelectMany(layer => layer.Edges).ToList();
            var packages = graph.Packages.SelectMany(layer => layer.Edges).ToList();
            var entries = vehicles.Where(e => e.Family == 12 && e.Mark != null).ToLookup(e => e.Mark);
            var legs = graph.Legs.ToList();
            foreach (var leg in legs)
            {
                var idle = graph.Layers[leg.Order].Edges.Where(edge => edge.Idle);
                model.AddConstr(Sum(entries[leg.Key], y) + Sum(idle, y), GRB.EQUAL, 1, "serve_" + leg.Key);
            }

            // Match both parties to exactly the same package handoff event,
            // including station and midpoint time. Include one-sided keys too.
            void Match(string family, Func<Edge, string> key)
            {
                var lhs = vehicles.Where(edge => key(edge) != null).ToLookup(key);
                var rhs = packages.Where(edge => key(edge) != null).ToLookup(key);
                int row = 0;
                foreach (string id in lhs.Select(group => group.Key).Union(rhs.Select(group => group.Key)))
                    model.AddConstr(Sum(lhs[id], y) - Sum(rhs[id], y), GRB.EQUAL, 0, family + "_" + row++);
            }
            Match("send", e => e.Send);
            Match("receive", e => e.Receive);
            // Only own handling activates an operation. Packages riding through
            // that operation (14/15) still contribute to its load in (13).
            Match("handle", e => e.HandlingMember ? e.Resource : null);

            var finalLegs = new HashSet<string>(legs.GroupBy(leg => leg.Order)
                .Select(group => group.OrderBy(leg => leg.Index).Last().Key));
            foreach (var vehicle in graph.Vehicles)
            {
                // Sum every send and receipt at a common midpoint before
                // bounding the new stock. The entering stock was already bounded.
                var changes = vehicle.Edges.Where(e => Execution.InventoryChange(e) != 0)
                    .GroupBy(e => e.End).OrderBy(g => g.Key).ToList();
                GRBVar previous = null;
                foreach (var slot in changes)
                {
                    string name = vehicle.Id + "_" + slot.Key;
                    double upper = slot == changes.Last() ? 0 : graph.Data.Fleet[vehicle.Id].Capacity;
                    var stock = model.AddVar(0, upper, 0, GRB.CONTINUOUS, "aboard_" + name);
                    var balance = new GRBLinExpr();
                    if (previous is object) balance.AddTerm(1, previous);
                    foreach (var e in slot) balance.AddTerm(Execution.InventoryChange(e), y[e]);
                    model.AddConstr(balance - stock, GRB.EQUAL, 0, "inventory_" + name);
                    previous = stock;
                }
                var marks = vehicle.Edges.Where(e => e.Family == 12 && e.Mark != null).ToLookup(e => e.Mark);
                var sends = vehicle.Edges.Where(e => e.Send != null).ToLookup(e => Transition.Sender(e.Send));
                var receives = vehicle.Edges.Where(e => e.Receive != null).ToLookup(e => Transition.Receiver(e.Receive));
                foreach (var leg in legs)
                {
                    if (!marks.Contains(leg.Key) && !sends.Contains(leg.Key) && !receives.Contains(leg.Key)) continue;
                    string suffix = vehicle.Id + "_" + leg.Key;
                    var carried = Sum(marks[leg.Key], y);
                    model.AddConstr(carried, GRB.LESS_EQUAL, 1, "unique_" + suffix);
                    if (!finalLegs.Contains(leg.Key))
                    {
                        model.AddConstr(Sum(sends[leg.Key], y) - carried, GRB.EQUAL, 0, "sender_" + suffix);
                        var sequence = new GRBLinExpr();
                        foreach (var board in marks[leg.Key]) sequence.AddTerm(-board.End, y[board]);
                        foreach (var send in sends[leg.Key]) sequence.AddTerm(send.CommitTime, y[send]);
                        model.AddConstr(sequence, GRB.GREATER_EQUAL, 0, "sequence_" + suffix);
                    }
                    if (leg.Index > 0)
                        model.AddConstr(Sum(receives[leg.Key], y) - carried, GRB.EQUAL, 0, "receiver_" + suffix);
                }
            }
        }

        private static void AddCapacityRows(GRBModel model, Graph graph, bool literal, Dictionary<Edge, GRBVar> y)
        {
            var carried = graph.Packages.SelectMany(layer => layer.Edges).Where(IsCarried).ToList();
            foreach (var edge in carried)
            {
                if (edge.Resource == null || edge.Leg == null ||
                    !graph.Data.Segments.TryGetValue(edge.Leg, out var leg) || leg.Order != edge.Owner)
                    throw new InvalidOperationException("Missing physical resource or leg on " + edge.Id);
            }

            var uses = carried.ToLookup(edge => literal ? edge.Owner : edge.Leg);
            int row = 0;
            foreach (var vehicle in graph.Vehicles)
            {
                var physical = vehicle.Edges.Where(e => e.Resource != null).ToLookup(e => e.Resource);
                var entries = vehicle.Edges.Where(e => e.Family == 12)
                    .GroupBy(e => EntryKey(e, literal)).Where(group => group.Key != null)
                    .ToDictionary(group => group.Key, group => Sum(group, y));
                int capacity = graph.Data.Fleet[vehicle.Id].Capacity;
                // All orders and legs occupying this same physical action share
                // one row. Missing vehicle use gives a zero RHS, not a dropped row.
                var relevant = entries.Keys.SelectMany(key => uses[key]).GroupBy(edge => edge.Resource);
                foreach (var action in relevant)
                {
                    var terms = action.Select(edge => (Use: y[edge], Entries: entries[literal ? edge.Owner : edge.Leg]));
                    var expression = CapacityExpression(terms, Sum(physical[action.Key], y), capacity);
                    model.AddQConstr(expression, GRB.LESS_EQUAL, 0, "capacity_" + row++);
                }
            }
        }

        private static bool Selected(GRBVar variable)
        {
            double value = variable.X;
            if (Search.Binary(value)) return value > 0.5;
            throw new InvalidOperationException("Nonbinary direct decision " + variable.VarName);
        }

        internal static List<Route> Solve(GRBEnv env, Graph graph, History history, bool literal, double seconds)
        {
            var watch = Stopwatch.StartNew();
            string scope = literal ? "P1 unlinked product diagnostic" : "P1 operational";
            if (graph.Layers.Count == 0 || graph.Layers.Values.Any(layer => layer.Edges.Count == 0))
                throw new InvalidOperationException(scope + " status=empty_graph_or_layer");
            if (!(seconds > 0) || double.IsInfinity(seconds))
                throw new ArgumentOutOfRangeException(nameof(seconds), "A finite positive P1 budget is required.");
            history.CheckGraph(graph);
            using (var model = new GRBModel(env))
            {
                var y = new Dictionary<Edge, GRBVar>();
                foreach (var layer in graph.Layers.Values) AddLayer(model, layer, graph.Data, history, y);
                if (!literal) AddServiceRows(model, graph, y);
                AddCapacityRows(model, graph, literal, y);
                model.ModelSense = GRB.MINIMIZE;
                model.Set(GRB.IntParam.NonConvex, 2);
                model.Set(GRB.DoubleParam.MIPGap, 0);
                model.Set(GRB.DoubleParam.MIPGapAbs, 0);
                model.Set(GRB.DoubleParam.IntFeasTol, Search.Tol);
                double remaining = seconds - watch.Elapsed.TotalSeconds;
                if (remaining <= 0) throw new InvalidOperationException(scope + " status=budget_exhausted_before_solve");
                model.Set(GRB.DoubleParam.TimeLimit, remaining);
                model.Optimize();
                string status = scope + " status=" + model.Status + ", incumbents=" + model.SolCount;
                if (model.SolCount > 0 && model.Status != GRB.Status.OPTIMAL)
                    status += ", objective=" + model.ObjVal + ", bound=" + model.ObjBound + ", gap=" + model.MIPGap;
                if (model.Status != GRB.Status.OPTIMAL || model.SolCount == 0)
                    throw new InvalidOperationException(status + ". An optimal incumbent is required.");
                try
                {
                    var routes = new List<Route>();
                    foreach (var layer in graph.Layers.Values)
                    {
                        // In the unlinked static diagnostic any vehicle may
                        // idle at zero cost. Canonicalize equivalent zero-cost
                        // ties before interpreting them as operational paths.
                        var route = literal && layer.IsVehicle
                            ? new Route(layer, layer.Edges.Where(e => e.Idle))
                            : ExtractRoute(layer, layer.Edges.Where(e => Selected(y[e])));
                        if (!history.Accepts(route))
                            throw new InvalidOperationException("History conflict for " + route.Owner);
                        routes.Add(route);
                    }
                    if (!literal) Execution.Validate(graph, history, routes);
                    if (!Search.Close(Execution.Cost(graph.Data, routes), model.ObjVal))
                        throw new InvalidOperationException("P1 action objective disagrees with extracted paths.");
                    return routes;
                }
                catch (Exception exception)
                {
                    throw new InvalidOperationException(status + ". Invalid direct result: " + exception.Message, exception);
                }
            }
        }
    }
}
