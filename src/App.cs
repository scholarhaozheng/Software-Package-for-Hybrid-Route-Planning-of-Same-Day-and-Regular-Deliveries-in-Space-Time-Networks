using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Gurobi;

namespace LtAdr
{
    internal static class App
    {
#if LTADR_STANDALONE
        private static int Main(string[] args) => Run(args);
#endif
        internal static int Run(string[] args)
        {
            if (args.Length != 2 || !new[] { "--estimate", "--inspect", "--run", "--compare", "--diagnose-products" }.Contains(args[0]))
            {
                Console.Error.WriteLine("Usage: LtAdr --estimate|--inspect|--run|--compare|--diagnose-products case.txt");
                return 64;
            }
            try
            {
                var c = Cargo.Parse(File.ReadLines(args[1]), Console.WriteLine);
                if (c.Orders.Count == 0)
                {
                    Console.WriteLine("No eligible packages. No dispatch required.");
                    return 0;
                }
                Planning.Estimate(c, Console.WriteLine);
                if (args[0] == "--estimate") return 0;
                if (args[0] == "--inspect")
                {
                    var g = Network.Build(c, c.Orders.Keys);
                    foreach (var layer in g.Layers.Values) DirectModel.EnsureAcyclic(layer);
                    Planning.Inspect(g, Console.WriteLine);
                    Console.WriteLine("All visible. Layers=" + g.Layers.Count + " legs=" + g.Legs.Count() +
                        " actions=" + g.Layers.Values.Sum(x => (long)x.Edges.Count) +
                        " epochs=" + string.Join(",", Epochs.Times(c)) + " no optimization");
                    return 0;
                }
                var dll = Environment.GetEnvironmentVariable("LTADR_GUROBI_ASSEMBLY");
                if (!string.IsNullOrEmpty(dll))
                    AppDomain.CurrentDomain.AssemblyResolve += (sender, request) =>
                        new AssemblyName(request.Name).Name == "Gurobi110.NET" ? Assembly.LoadFrom(Path.GetFullPath(dll)) : null;
                return Optimize(c, args[0]);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.GetType().Name + " " + ex.Message);
                return 1;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int Optimize(Case c, string mode)
        {
            using (var env = new GRBEnv())
            {
                if (mode != "--run")
                {
                    Compare(env, c, mode == "--diagnose-products");
                    return 0;
                }
                Console.WriteLine("Rolling operational model. Bounded route search without a global certificate.");
                var result = Epochs.Run(c,
                    (g, h, seed, seconds, log) => Search.Solve(env, g, h, seed, seconds, log), Console.WriteLine);
                foreach (var route in result.Plan)
                {
                    Console.WriteLine("selected=" + route.Owner + " idleOrUnserved=" + route.Idle + " unweightedRouteCost=" + route.Cost);
                    foreach (var e in route.Edges) Console.WriteLine("  " + e.Id);
                }
                return result.Failed == 0 && result.Unseen == 0 && result.Pending == 0 && result.Limited == 0 ? 0 : 2;
            }
        }

        // All releases are visible for this static diagnostic only. Their earliest
        // physical pickup times still apply. No result here is ever dispatched.
        private static void Compare(GRBEnv env, Case c, bool literal)
        {
            Console.WriteLine("Static comparison only. Whole-order factors=" + literal);
            if (literal)
                Console.WriteLine("Algebra diagnostic on generated paths. No carrier links. P1 uses idle representatives for vehicle ties. Never dispatch these solutions.");
            var g = Network.Build(c, c.Orders.Keys);
            var h = new History(Array.Empty<Route>(), 0);
            var routes = DirectModel.Solve(env, g, h, literal, c.Seconds);
            var direct = Execution.Cost(c, routes);
            var domain = Paths.Domain(g, h, new List<Decision>(), Array.Empty<Route>(), out bool clipped);
            var keys = new HashSet<string>(domain.Select(r => r.Key));
            bool represented = routes.All(r => keys.Contains(r.Key));
            long w = Planning.Products(g, domain, literal);
            Console.WriteLine("P3 W=" + w + " productRows=" + 3m * w + " capacityRowsAtMost=" + w);
            Console.WriteLine("P1=" + direct + " directPathsInPool=" + represented +
                " bounded=" + clipped + " routes=" + domain.Count);
            double Solve(Form form)
            {
                var sol = RouteMaster.Solve(env, g, domain, form, literal, null, c.Seconds);
                if (!sol.Optimal) throw new InvalidOperationException(form + " unresolved " + sol.Status);
                Console.WriteLine("restricted=" + form + " cost=" + sol.Objective);
                if (form == Form.P3)
                {
                    Console.WriteLine("Existing LP columns only. Scores include bound-active choices.");
                    Search.Proposals(domain, sol, Console.WriteLine);
                }
                if (form != Form.P3 && !literal)
                {
                    var plan = sol.Values.Where(x => x.Value > 0.5).Select(x => x.Key).ToList();
                    Execution.Validate(g, h, plan);
                    if (!Search.Close(sol.Objective, Execution.Cost(c, plan)))
                        throw new InvalidOperationException("Reconstructed integer cost mismatch.");
                }
                return sol.Objective;
            }
            double p2 = Solve(Form.P2), lp = Solve(Form.P3), integer = Solve(Form.Integer);
            if (!Search.Close(p2, integer) || (lp > integer && !Search.Close(lp, integer)))
                throw new InvalidOperationException("Common-pool P2/P3 comparison failed.");
            if (literal)
            {
                // With no carrier links all vehicles may idle at zero cost.
                // The independent package minima attain the restricted LP lower bound.
                double floor = domain.Where(r => !r.Layer.IsVehicle).GroupBy(r => r.Owner)
                    .Sum(group => c.EtaR * group.Min(r => r.Cost));
                Console.WriteLine("Unlinked package minimum in pool=" + floor);
                if (!Search.Close(integer, floor) || !Search.Close(lp, floor))
                    throw new InvalidOperationException("Unlinked product diagnostic disagrees with independent minima.");
            }
            if (!literal && !clipped && !represented)
                throw new InvalidOperationException("Untruncated route domain omitted a direct path.");
            if (!Search.Close(direct, integer) && (represented || direct > integer || !clipped))
                throw new InvalidOperationException("Arc/route discrepancy. Check the represented paths.");
            if (!Search.Close(direct, integer))
                Console.WriteLine("Different path domains. Check search limits and route admissibility before comparing costs.");
        }
    }
}
