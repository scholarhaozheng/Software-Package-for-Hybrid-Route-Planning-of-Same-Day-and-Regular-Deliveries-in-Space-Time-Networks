using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Gurobi;

namespace LtAdr
{
    internal enum Form { P2, P3, Integer }

    internal sealed class Solution
    {
        internal bool Optimal, Feasible, FractionalProducts;
        internal string Status;
        internal double Objective = double.NaN;
        internal Dictionary<Route, double> Values = new Dictionary<Route, double>();
        // Populated only for an optimal LP, including columns whose UB was fixed to zero.
        internal Dictionary<Route, double> Matrix = new Dictionary<Route, double>();
        internal Dictionary<Route, double> Written = new Dictionary<Route, double>();
        internal Pricing Prices;
    }

    internal static class RouteMaster
    {
        // (25)-(27), in this order: gamma, beta and alpha. RHS = 0, 0, -1.
        internal static GRBLinExpr[] ProductRows(GRBLinExpr packageUse, GRBVar selected, GRBVar w)
        {
            return new[] { packageUse - w, selected - w, w - selected - packageUse };
        }

        // (28) and (21) are both stored as available capacity minus load >= 0.
        // The coefficient includes b_la, even when the vehicle omits the resource.
        internal static GRBLinExpr LinearCapacity(double coefficient, GRBVar selected, GRBLinExpr load)
            => coefficient * selected - load;

        internal static GRBQuadExpr QuadraticCapacity(double coefficient, GRBVar selected, GRBLinExpr load)
            => -(load * selected - coefficient * selected);

        internal static double Written32(double weightedCost, double ownership, double beta,
            double alpha, double capacityCredit)
            => weightedCost - ownership - beta + alpha - capacityCredit;

        internal static double Written37(double weightedCost, double coverage, double gamma, double alpha)
            => weightedCost - coverage - gamma + alpha;

        internal static Solution Solve(GRBEnv env, Graph graph, List<Route> pool, Form form,
            bool literal, HashSet<Route> fixedZero, double seconds, Action<string> log = null)
        {
            var clock = Stopwatch.StartNew();
            if (!Finite(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
            if (seconds <= 0) return new Solution { Status = "TIME_LIMIT" };
            if (form != Form.P2 && form != Form.P3 && form != Form.Integer)
                throw new ArgumentOutOfRangeException(nameof(form));
            if (fixedZero != null && fixedZero.Count != 0 &&
                (form != Form.P3 || !fixedZero.IsSubsetOf(new HashSet<Route>(pool))))
                throw new ArgumentException("Only LP columns in this pool can be fixed for a pricing probe.");

            using (var model = new GRBModel(env))
            {
                var master = new Builder(model, graph, pool, form, literal, clock, seconds);
                try { master.Build(fixedZero, log); }
                catch (TimeoutException) { return new Solution { Status = "TIME_LIMIT" }; }

                if (form == Form.P2) model.Set(GRB.IntParam.NonConvex, 2);
                if (form != Form.P3)
                {
                    model.Set(GRB.DoubleParam.MIPGap, 0);
                    model.Set(GRB.DoubleParam.MIPGapAbs, 0);
                    model.Set(GRB.DoubleParam.IntFeasTol, Search.Tol);
                }
                model.Update();
                double remaining = seconds - clock.Elapsed.TotalSeconds;
                if (remaining <= 0) return new Solution { Status = "TIME_LIMIT" };
                model.Set(GRB.DoubleParam.TimeLimit, remaining);
                model.Optimize();
                try { return master.ReadSolution(); }
                catch (TimeoutException) { return new Solution { Status = "TIME_LIMIT" }; }
            }
        }

        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        private static void Check(double actual, double expected, string context)
        {
            double tolerance = 1e-6 + 1e-9 * Math.Max(Math.Abs(actual), Math.Abs(expected));
            if (!Finite(actual) || !Finite(expected) || Math.Abs(actual - expected) > tolerance)
                throw new InvalidOperationException(context + ": " + actual + " vs " + expected);
        }

        private sealed class Product
        {
            internal string Unit, Resource;
            internal GRBConstr Gamma, Beta, Alpha;
        }

        private sealed class Builder
        {
            private readonly GRBModel model;
            private readonly Graph graph;
            private readonly List<Route> pool;
            private readonly Form form;
            private readonly bool literal;
            private readonly Stopwatch clock;
            private readonly double seconds;
            private readonly ILookup<string, Leg> legs;
            private readonly Dictionary<Route, GRBVar> x = new Dictionary<Route, GRBVar>();
            private readonly List<GRBVar> couplings = new List<GRBVar>();
            private readonly Dictionary<string, GRBConstr> choice = new Dictionary<string, GRBConstr>();
            private readonly Dictionary<(string Kind, string Id), GRBConstr> service =
                new Dictionary<(string, string), GRBConstr>();
            private readonly Dictionary<Route, List<Product>> products = new Dictionary<Route, List<Product>>();
            private readonly Dictionary<Route, Dictionary<string, GRBConstr>> capacity =
                new Dictionary<Route, Dictionary<string, GRBConstr>>();

            internal Builder(GRBModel model, Graph graph, List<Route> pool, Form form, bool literal,
                Stopwatch clock, double seconds)
            {
                this.model = model;
                this.graph = graph;
                this.pool = pool;
                this.form = form;
                this.literal = literal;
                this.clock = clock;
                this.seconds = seconds;
                legs = graph.Legs.ToLookup(leg => leg.Order);
            }

            private void CheckTime()
            {
                if (clock.Elapsed.TotalSeconds >= seconds) throw new TimeoutException();
            }

            private double Weight(Route route) => route.Layer.IsVehicle ? graph.Data.EtaK : graph.Data.EtaR;

            internal void Build(HashSet<Route> fixedZero, Action<string> log)
            {
                var objective = new GRBLinExpr();
                var keys = new HashSet<string>();
                char domain = form == Form.P3 ? GRB.CONTINUOUS : GRB.BINARY;
                foreach (var route in pool)
                {
                    CheckTime();
                    if (!graph.Layers.TryGetValue(route.Owner, out var owner) || owner != route.Layer ||
                        !keys.Add(route.Key) || (!literal && !Execution.ValidRoute(graph.Data, route)))
                        throw new InvalidOperationException("Foreign, invalid or duplicate column for " + route.Owner);
                    double cost = Weight(route) * route.Cost;
                    if (!Finite(cost)) throw new InvalidOperationException("Nonfinite route cost.");
                    // Keep the candidate's actual rows and objective. An extra fixing row
                    // would add a spurious dual term to the proposed column.
                    double upper = fixedZero != null && fixedZero.Contains(route) ? 0 : 1;
                    x.Add(route, model.AddVar(0, upper, 0, domain, "x_" + x.Count));
                    objective += cost * x[route];
                }
                model.SetObjective(objective, GRB.MINIMIZE);

                // (19),(20),(23),(24): one complete choice per layer. In particular
                // an unserved route covers its own choice row and pays its penalty once.
                var byOwner = pool.ToLookup(r => r.Owner);
                foreach (var layer in graph.Layers.Values)
                {
                    var sum = new GRBLinExpr();
                    foreach (var route in byOwner[layer.Id]) sum += x[route];
                    choice.Add(layer.Id, model.AddConstr(sum, GRB.EQUAL, 1, "choice_" + choice.Count));
                }
                if (!literal) AddServiceRows();
                AddCoupling(domain, log);
            }

            // In the operational model all vehicle incidences have sign +1, all
            // package incidences sign -1. A one-sided event is forced to zero.
            // Families 14 and 15 travel through another order's handling operation.
            private IEnumerable<(string Kind, string Id)> Services(Route route)
            {
                if (route.Layer.IsVehicle)
                {
                    foreach (string mark in route.Marks) yield return ("leg", mark);
                }
                else if (!route.Idle)
                {
                    foreach (var leg in legs[route.Owner]) yield return ("leg", leg.Key);
                }
                foreach (string id in route.Sends) yield return ("send", id);
                foreach (string id in route.Receives) yield return ("receive", id);
                foreach (var edge in route.Edges)
                    if (edge.HandlingMember)
                    {
                        if (edge.Resource == null) throw new InvalidOperationException("Missing handling resource.");
                        yield return ("handling", edge.Resource);
                    }
            }

            private void AddServiceRows()
            {
                var balances = new Dictionary<(string Kind, string Id), GRBLinExpr>();
                foreach (var route in pool)
                {
                    CheckTime();
                    double sign = route.Layer.IsVehicle ? 1 : -1;
                    foreach (var key in Services(route))
                    {
                        if (!balances.ContainsKey(key)) balances.Add(key, new GRBLinExpr());
                        balances[key] += sign * x[route];
                    }
                }
                foreach (var pair in balances)
                    service.Add(pair.Key, model.AddConstr(pair.Value, GRB.EQUAL, 0, pair.Key.Kind + "_" + service.Count));
            }

            private string Unit(string mark)
            {
                if (mark == null || !graph.Data.Segments.TryGetValue(mark, out var leg) ||
                    !graph.Layers.ContainsKey(leg.Order))
                    throw new InvalidOperationException("Unknown service segment " + mark);
                return literal ? leg.Order : leg.Key;
            }

            private void AddCoupling(char domain, Action<string> log)
            {
                // Use the entire package catalog for Phi, including arcs absent from Q.
                // Equivalent projections onto one physical event have one incidence.
                var phi = new Dictionary<string, HashSet<string>>();
                foreach (var layer in graph.Packages)
                    foreach (var edge in layer.Edges.Where(DirectModel.IsCarried))
                    {
                        CheckTime();
                        string unit = Unit(edge.Leg);
                        if (edge.Resource == null || graph.Data.Segments[edge.Leg].Order != layer.Id)
                            throw new InvalidOperationException("Invalid package projection on " + edge.Id);
                        if (!phi.ContainsKey(unit)) phi.Add(unit, new HashSet<string>());
                        phi[unit].Add(edge.Resource);
                    }

                if (form != Form.P2)
                {
                    long wCount = Planning.Products(pool, Unit, phi.ToDictionary(k => k.Key, k => k.Value.Count));
                    log?.Invoke("master=" + form + " paths=" + pool.Count + " W=" + wCount +
                        " productRows=" + 3m * wCount + " capacityRowsAtMost=" + wCount);
                    long CapacityRows()
                    {
                        long total = 0;
                        foreach (var route in pool.Where(r => r.Layer.IsVehicle))
                        {
                            CheckTime();
                            total += route.Marks.Select(Unit).Distinct().Where(phi.ContainsKey)
                                .SelectMany(u => phi[u]).Distinct().LongCount();
                        }
                        return total;
                    }
                    Planning.CheckLinearSize(pool.Count, wCount, (long)choice.Count + service.Count, CapacityRows);
                    CheckTime();
                }
                var use = new Dictionary<(string Unit, string Resource), GRBLinExpr>();
                foreach (var route in pool.Where(r => !r.Layer.IsVehicle))
                    foreach (var edge in route.Edges.Where(DirectModel.IsCarried))
                    {
                        var key = (Unit(edge.Leg), edge.Resource);
                        if (!use.ContainsKey(key)) use.Add(key, new GRBLinExpr());
                        use[key] += x[route];
                    }

                int wIndex = 0, capIndex = 0;
                foreach (var route in pool.Where(r => r.Layer.IsVehicle))
                {
                    CheckTime();
                    int seats = graph.Data.Fleet[route.Owner].Capacity;
                    if (seats <= 0) throw new InvalidOperationException("Invalid capacity for " + route.Owner);
                    var load = new Dictionary<string, GRBLinExpr>();
                    products.Add(route, new List<Product>());
                    capacity.Add(route, new Dictionary<string, GRBConstr>());
                    // (26) fixes W to zero for d_lr=0. Omit those blocks and
                    // extend their duals by zero. Keep every b_la=0 for d_lr=1.
                    foreach (string unit in route.Marks.Select(Unit).Distinct())
                    {
                        if (!phi.TryGetValue(unit, out var resources)) continue;
                        foreach (string resource in resources)
                        {
                            CheckTime();
                            if (!use.TryGetValue((unit, resource), out var packageUse))
                            {
                                if (form == Form.P2) continue; // Zero factor for this pool.
                                packageUse = new GRBLinExpr();
                            }
                            if (!load.ContainsKey(resource)) load.Add(resource, new GRBLinExpr());
                            if (form == Form.P2)
                            {
                                load[resource] += packageUse;
                                continue;
                            }

                            int id = wIndex++;
                            var w = model.AddVar(0, 1, 0, domain, "w_" + id);
                            couplings.Add(w);
                            var rows = ProductRows(packageUse, x[route], w);
                            products[route].Add(new Product
                            {
                                Unit = unit, Resource = resource,
                                Gamma = model.AddConstr(rows[0], GRB.GREATER_EQUAL, 0, "gamma_" + id),
                                Beta = model.AddConstr(rows[1], GRB.GREATER_EQUAL, 0, "beta_" + id),
                                Alpha = model.AddConstr(rows[2], GRB.GREATER_EQUAL, -1, "alpha_" + id)
                            });
                            load[resource] += w;
                        }
                    }
                    // One capacity constraint per vehicle route and physical action,
                    // summing all orders and legs that occupy that action.
                    foreach (var pair in load)
                    {
                        CheckTime();
                        double coefficient = route.Resources.Contains(pair.Key) ? seats : 0;
                        string name = "cap_" + capIndex++;
                        if (form == Form.P2)
                            model.AddQConstr(QuadraticCapacity(coefficient, x[route], pair.Value),
                                GRB.GREATER_EQUAL, 0, name);
                        else
                            capacity[route].Add(pair.Key, model.AddConstr(LinearCapacity(coefficient, x[route], pair.Value),
                                GRB.GREATER_EQUAL, 0, name));
                    }
                }
            }

            internal Solution ReadSolution()
            {
                int status = model.Status;
                var result = new Solution
                {
                    Status = status == GRB.Status.OPTIMAL ? "OPTIMAL" :
                        status == GRB.Status.INFEASIBLE ? "INFEASIBLE" :
                        status == GRB.Status.TIME_LIMIT ? "TIME_LIMIT" : "STATUS_" + status,
                    Feasible = model.SolCount > 0
                };
                if (!result.Feasible) return result;
                result.Optimal = status == GRB.Status.OPTIMAL;
                result.Objective = model.ObjVal;
                double objective = 0;
                foreach (var route in pool)
                {
                    double value = x[route].X;
                    if (!Finite(value) || value < -Search.Tol || value > 1 + Search.Tol ||
                        (form != Form.P3 && !Search.Binary(value)))
                        throw new InvalidOperationException("Invalid route weight for " + route.Owner);
                    result.Values.Add(route, value);
                    objective += value * Weight(route) * route.Cost;
                }
                Check(objective, result.Objective, "Pool objective");
                foreach (var w in couplings)
                {
                    if (form == Form.P3) CheckTime();
                    double value = w.X;
                    if (!Finite(value) || value < -Search.Tol || value > 1 + Search.Tol)
                        throw new InvalidOperationException("Invalid W solution value.");
                    if (form == Form.P3) result.FractionalProducts |= !Search.Binary(value);
                    else if (!Search.Binary(value))
                        throw new InvalidOperationException("Non-binary W in integer solve.");
                }
                if (form == Form.P3 && result.Optimal) AuditPricing(result);
                return result;
            }

            // All Pi values refer to this one LP. When a candidate was fixed at
            // zero its route-indexed rows may have nonunique duals. A negative
            // probe score alone does not establish an objective improvement.
            private void AuditPricing(Solution result)
            {
                var prices = new Pricing();
                foreach (var pair in choice)
                {
                    CheckTime();
                    prices.Choice.Add(pair.Key, Pricing.Finite(pair.Value.Pi));
                }
                foreach (var pair in service)
                {
                    CheckTime();
                    prices.Service.Add(pair.Key, Pricing.Finite(pair.Value.Pi));
                }
                // The independent edge decomposition must agree with the
                // columns of this very LP. A later probe can have different Pi.
                var matrixCost = new Dictionary<Layer, Func<Edge, double>>();
                var printedCost = new Dictionary<Layer, Func<Edge, double>>();
                if (!literal)
                    foreach (var layer in graph.Layers.Values)
                    {
                        CheckTime();
                        matrixCost[layer] = prices.EdgeCost(graph.Data, layer);
                        if (!layer.IsVehicle) printedCost[layer] = prices.EdgeCost(graph.Data, layer, true);
                    }
                foreach (var route in pool.Where(r => r.Layer.IsVehicle))
                {
                    CheckTime();
                    double cost = Weight(route) * route.Cost;
                    double ownership = prices.Choice[route.Owner];
                    double beta = 0, alpha = 0, writtenBeta = 0, writtenAlpha = 0;
                    foreach (var row in products[route])
                    {
                        CheckTime();
                        // (26),(27) have column coefficients +d_lr and -d_lr on
                        // every arc of the service unit. Printed (32) uses y_la
                        // instead, so its sums only include arcs on this path.
                        double b = row.Beta.Pi, a = row.Alpha.Pi;
                        beta += b;
                        alpha += a;
                        if (route.Resources.Contains(row.Resource))
                        {
                            writtenBeta += b;
                            writtenAlpha += a;
                        }
                        // A package using the arc has coefficients +1 in (25)
                        // and -1 in (27), summed across every applicable vehicle.
                        var key = (row.Unit, row.Resource);
                        prices.Products.TryGetValue(key, out var previous);
                        prices.Products[key] = (Pricing.Finite(previous.Gamma + row.Gamma.Pi),
                            Pricing.Finite(previous.Alpha + a));
                    }

                    // In the >= orientation of (28), the coefficient is +Cp_l*b_la.
                    // Subtract this credit once per physical resource, not once per W.
                    double credit = 0;
                    foreach (var row in capacity[route])
                        if (route.Resources.Contains(row.Key))
                            credit += graph.Data.Fleet[route.Owner].Capacity * row.Value.Pi;
                    double rebuilt = cost - ownership - beta + alpha - credit;
                    double written = Written32(cost, route.Idle ? 0 : ownership, writtenBeta, writtenAlpha, credit);
                    AuditColumn(result, route, rebuilt, written);
                    if (!literal)
                        Check(route.Edges.Sum(matrixCost[route.Layer]) - beta + alpha - credit,
                            result.Matrix[route], "Vehicle shared and route-specific terms");
                }

                foreach (var route in pool.Where(r => !r.Layer.IsVehicle))
                {
                    CheckTime();
                    double cost = Weight(route) * route.Cost;
                    double coverage = prices.Choice[route.Owner];
                    double gamma = 0, alpha = 0;
                    foreach (var edge in route.Edges.Where(DirectModel.IsCarried))
                        if (prices.Products.TryGetValue((Unit(edge.Leg), edge.Resource), out var price))
                        {
                            gamma += price.Gamma;
                            alpha += price.Alpha;
                        }
                    // (37) multiplies the coverage and product terms by the
                    // pickup indicator. An unserved connector has no such arc.
                    double rebuilt = cost - coverage - gamma + alpha;
                    double written = route.Idle ? Written37(cost, 0, 0, 0) : Written37(cost, coverage, gamma, alpha);
                    AuditColumn(result, route, rebuilt, written);
                    if (!literal)
                    {
                        Check(route.Edges.Sum(matrixCost[route.Layer]), result.Matrix[route], "Package matrix arc sum");
                        Check(route.Edges.Sum(printedCost[route.Layer]), written, "Package (37) arc sum");
                    }
                }
                if (!literal) result.Prices = prices;
            }

            private void AuditColumn(Solution result, Route route, double rebuilt, double written)
            {
                if (!literal)
                {
                    double sign = route.Layer.IsVehicle ? 1 : -1;
                    foreach (var key in Services(route)) rebuilt -= sign * service[key].Pi;
                }

                GRBVar variable = x[route];
                GRBColumn column = model.GetCol(variable);
                double reduced = variable.Obj;
                for (int i = 0; i < column.Size; ++i)
                    reduced -= column.GetCoeff(i) * column.GetConstr(i).Pi;
                Check(reduced, variable.RC, "Solver reduced cost " + variable.VarName);
                Check(rebuilt, reduced, "Reconstructed reduced cost " + variable.VarName);
                if (!Finite(written)) throw new InvalidOperationException("Invalid printed score for " + variable.VarName);
                result.Matrix.Add(route, reduced);
                // The paper scores exclude the additional operational equalities.
                // They also omit the choice dual for direct S -> T connectors.
                result.Written.Add(route, written);
            }
        }
    }
}
