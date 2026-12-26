using System;
using System.Collections.Generic;
using System.Linq;

namespace LtAdr
{
    internal static class Planning
    {
        // Bound DC operations, not individual boxes. Deduct just one shared
        // terminal handover per active truck, even across multiple visits.
        internal static long RegularUpper(Case c, bool includeTravel)
        {
            long movement = 0;
            if (includeTravel)
            {
                var outbound = c.Stops.Keys.Select(s => c.Travel(Mode.LT, c.Depot, s)).Where(t => t > 0);
                var inbound = c.Stops.Keys.Select(s => c.Travel(Mode.LT, s, c.Depot)).Where(t => t > 0);
                movement = (long)outbound.DefaultIfEmpty(int.MaxValue).Min() +
                    inbound.DefaultIfEmpty(int.MaxValue).Min();
            }
            return c.Fleet.Values.Where(v => v.Mode == Mode.LT).Sum(v =>
                Math.Max(0L, Math.Min(v.Duty, v.EndMax - v.StartMin) - movement - c.Transfer) / c.Handling);
        }

        // Estimated number of candidate connections between depot loading states before reachability filtering.
        internal static decimal DenseDepotPairs(Case c)
        {
            var forward = c.Orders.Values.Where(o => o.Regular && !o.Collection).ToList();
            long ticks = forward.Sum(o => Math.Max(0L, (long)o.DropMax - Math.Max(o.Release, o.PickMin) + 1));
            return (decimal)ticks * forward.Count * (forward.Count - 1);
        }

        internal static void Estimate(Case c, Action<string> log)
        {
            var regular = c.Orders.Values.Where(o => o.Regular && (!o.Collection || o.To == c.Depot))
                .GroupBy(o => o.RequestId).ToList();
            int largest = c.Fleet.Values.Where(v => v.Mode == Mode.LT).Select(v => v.Capacity).DefaultIfEmpty().Max();
            // Even the largest truck cannot handle more than its capacity
            // in one operation. Additional vehicle or timing splits may be needed.
            long minimum = largest == 0 ? 0 : regular.Sum(g => (g.LongCount() + largest - 1) / largest);
            long upper = RegularUpper(c, true);
            log("Input inventory in boxes. Forward=" + c.Orders.Values.Count(o => o.Regular && !o.Collection) +
                " pickupToDepot=" + c.Orders.Values.Count(o => o.Collection && o.To == c.Depot) +
                " pickupToTerminal=" + c.Orders.Values.Count(o => o.Collection && o.To != c.Depot) +
                " sameDay=" + c.Orders.Values.Count(o => !o.Regular));
            log("LT regular requests=" + regular.Count + " boxes=" + regular.Sum(g => g.LongCount()) +
                " minimumDCOperations=" + (largest == 0 && regular.Count > 0 ? "unavailable" : minimum.ToString()) +
                " DC operations: noTravelUpper=" + RegularUpper(c, false) +
                " withMinimumTravelUpper=" + upper + " estimatedDenseDepotPairs=" + DenseDepotPairs(c));
            // Count all potential endpoint pairs before link, time and
            // reachability pruning. This is only the family 4 contribution.
            decimal travel = 0;
            var origins = new Dictionary<(Mode, string), HashSet<string>>();
            var arrivals = new Dictionary<(Mode, string), int>();
            foreach (var group in c.Segments.Values.GroupBy(l => l.Order))
            {
                var chain = group.OrderBy(l => l.Index).ToList();
                foreach (var endpoint in new[] { (chain.First(), chain.First().From), (chain.Last(), chain.Last().To) })
                {
                    var key = (endpoint.Item1.Mode, endpoint.Item1.Home);
                    if (!arrivals.ContainsKey(key))
                    {
                        arrivals[key] = 0;
                        origins[key] = new HashSet<string>();
                    }
                    arrivals[key]++;
                    origins[key].Add(endpoint.Item2);
                }
            }
            void Accumulate(Mode mode, string home, int ticks)
            {
                var key = (mode, home);
                int hubs = mode == Mode.LT ? c.Stops.Count + 2 : 1;
                int departures = mode == Mode.ADR && origins.ContainsKey(key) ? origins[key].Count : 0;
                arrivals.TryGetValue(key, out int targets);
                // A customer operation can start after a road arrival or
                // directly after a previous operation at the same site.
                long selectors = (mode == Mode.ADR ? 2L : 1L) * targets;
                travel += (decimal)ticks * ((decimal)(hubs + departures) * ((long)hubs + targets) + selectors);
            }
            foreach (var vehicle in c.Fleet.Values)
                Accumulate(vehicle.Mode, vehicle.Home, vehicle.EndMax - vehicle.StartMin + 1);
            foreach (var leg in c.Segments.Values)
            {
                var o = c.Orders[leg.Order];
                Accumulate(leg.Mode, leg.Home, Math.Max(0, o.DropMax - Math.Max(o.Release, o.PickMin) + 1));
            }
            log("All-visible travel slots upper=" + travel + " (family 4 only, before link and window filtering)");
            if (largest == 0 && regular.Count > 0)
                log("WARNING: Regular orders require truck service but no LT is available.");
            else if (minimum > upper)
                log("WARNING: Required DC operations exceed the LT time bound even with shared transfers.");
        }

        private static Dictionary<string, int> ResourceCounts(Graph g, bool whole)
        {
            return g.Packages.SelectMany(p => p.Edges).Where(DirectModel.IsCarried)
                .GroupBy(e => whole ? g.Data.Segments[e.Leg].Order : e.Leg)
                .ToDictionary(group => group.Key, group => group.Select(e => e.Resource).Distinct().Count());
        }

        // Exact for a specified P3 pool, including zero vehicle incidences.
        internal static long Products(Graph g, IEnumerable<Route> pool, bool whole = false)
        {
            return Products(pool, k => whole ? g.Data.Segments[k].Order : k, ResourceCounts(g, whole));
        }

        internal static long Products(IEnumerable<Route> pool, Func<string, string> unit, Dictionary<string, int> counts)
        {
            return pool.Where(r => r.Layer.IsVehicle).Sum(r =>
                r.Marks.Select(unit).Distinct()
                    .Sum(k => counts.TryGetValue(k, out int n) ? (long)n : 0));
        }

        internal static void CheckLinearSize(long paths, long w, long sharedRows, Func<long> capacityRows)
        {
            if ((decimal)paths + w > int.MaxValue)
                throw new InvalidOperationException("The linear master exceeds the supported variable index range.");
            decimal baseRows = 3m * w + sharedRows;
            // Count distinct capacity rows only if the cheaper upper bound is inconclusive.
            if (baseRows > int.MaxValue ||
                (baseRows + w > int.MaxValue && baseRows + capacityRows() > int.MaxValue))
                throw new InvalidOperationException("The linear master exceeds the supported row index range.");
        }

        internal static void Inspect(Graph g, Action<string> log)
        {
            var counts = ResourceCounts(g, false);
            decimal total = g.Vehicles.Sum(v => v.Edges.Where(e => e.Mark != null).Select(e => e.Mark).Distinct()
                .Sum(k => counts.TryGetValue(k, out int n) ? (decimal)n : 0));
            decimal w = total * g.Data.MaxPaths;
            log("P3 sizing scenario only, MaxPaths routes per vehicle with every reachable mark. W=" + w +
                " productRows=" + 3 * w + " capacityRowsAtMost=" + w +
                " (excludes extra support, inherited and later pricing routes)");
        }
    }
}
