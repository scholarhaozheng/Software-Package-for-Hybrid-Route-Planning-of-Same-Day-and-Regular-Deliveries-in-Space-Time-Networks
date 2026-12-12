using HybridExamples;
using OptimizationIntegrationSystem.zhenghao;

return Input.Run(() =>
{
    var data = Input.Read<DynamicInput>(args);
    var planner = new Planner(data);
    var accepted = data.Accepted.ToList();
    var oldPlan = planner.Solve(data.Depot, 0, accepted, [], []) ?? throw new ArgumentException("Initial accepted orders are infeasible.");
    planner.CheckPlan(oldPlan.Steps, accepted);
    var originalPrefix = oldPlan.Steps.TakeWhile(x => x.Start < data.Now).ToArray();
    var frozen = originalPrefix;
    string anchorSite = frozen.Length == 0 ? data.Depot : frozen[^1].To;
    int anchorTime = frozen.Length == 0 ? 0 : frozen[^1].End;
    if (anchorTime < data.Now)
    {
        frozen = frozen.Append(new Step("wait", anchorSite, anchorSite, anchorTime, data.Now)).ToArray();
        anchorTime = data.Now;
    }
    var picked = frozen.Where(x => x.Kind == "pickup").Select(x => x.Order!).ToHashSet();
    var delivered = frozen.Where(x => x.Kind == "delivery").Select(x => x.Order!).ToHashSet();
    var suffix = planner.Solve(anchorSite, anchorTime, accepted, picked, delivered)
        ?? throw new InvalidOperationException("Frozen prefix has no feasible continuation.");
    Console.WriteLine($"At t={data.Now}: frozenSteps={frozen.Length}; replanFrom={anchorSite}@{anchorTime}; onboard={string.Join(',', picked.Except(delivered))}");

    int acceptCount = 0, rejectCount = 0;
    foreach (var incoming in data.Incoming)
    {
        Input.Require(incoming.Release <= data.Now, "Future order cannot be processed before release: " + incoming.Id);
        var candidateOrders = accepted.Append(incoming).ToList();
        var candidate = planner.Solve(anchorSite, anchorTime, candidateOrders, picked, delivered);
        if (candidate is null)
        {
            rejectCount++;
            Console.WriteLine($"REJECT {incoming.Id}: no feasible suffix for the accepted orders and this request");
        }
        else
        {
            planner.CheckPlan(frozen.Concat(candidate.Steps).ToArray(), candidateOrders);
            acceptCount++;
            accepted.Add(incoming);
            suffix = candidate;
            Console.WriteLine($"ACCEPT {incoming.Id}: suffixTravel={candidate.Cost:F2}; returnTime={candidate.End}");
        }
    }
    var updated = frozen.Concat(suffix.Steps).ToArray();
    planner.CheckPlan(updated, accepted);
    Input.Assert(updated.Take(frozen.Length).SequenceEqual(frozen), "committed steps must remain unchanged records");
    Input.Assert(updated.Where(x => x.Kind == "pickup").Select(x => x.Order).ToHashSet().SetEquals(accepted.Select(x => x.Id)), "each accepted order picked once");
    Input.Assert(updated.Where(x => x.Kind == "delivery").Select(x => x.Order).ToHashSet().SetEquals(accepted.Select(x => x.Id)), "each accepted order delivered");
    Input.Assert(updated.Where(x => x.Kind == "pickup").Count() == accepted.Count && updated.Where(x => x.Kind == "delivery").Count() == accepted.Count, "one pickup and delivery per accepted order");
    Input.Assert(updated.Take(originalPrefix.Length).SequenceEqual(originalPrefix), "started operations must be preserved through completion");
    Input.Assert(frozen.Length == 0 || frozen[^1].End >= data.Now, "suffix starts after the update time and every committed step");
    foreach (var step in updated)
    {
        ArcType kind = step.Kind;
        ArcTime time = $"{step.Start}:{step.End}";
        Console.WriteLine($"{time} {kind} {step.From}->{step.To} {step.Order ?? ""}".TrimEnd());
    }
    Console.WriteLine($"PASS: {accepted.Count} served orders; {acceptCount} accepted updates; {rejectCount} rejected updates; frozen prefix and full route validated.");
});

sealed record Order(string Id, string Pickup, string Delivery, int Release, int LatestDelivery, int Quantity);
sealed record Link(string From, string To, int Duration, double Cost);
sealed record DynamicInput(string Depot, int Capacity, int Now, int Horizon, int ServiceTime, Link[] Links, Order[] Accepted, Order[] Incoming);
sealed record Step(string Kind, string From, string To, int Start, int End, string? Order = null);
sealed record Plan(Step[] Steps, double Cost, int End);

sealed class Planner
{
    readonly DynamicInput data;
    readonly Dictionary<(string, string), Link> links;
    readonly HashSet<string> sites;

    public Planner(DynamicInput data)
    {
        Input.Require(data.Capacity > 0 && data.Now >= 0 && data.Horizon > data.Now && data.ServiceTime > 0, "invalid planning horizon/capacity/service time");
        Input.Require(data.Links is not null && data.Accepted is not null && data.Incoming is not null, "links and order arrays are required");
        Input.Require(!string.IsNullOrWhiteSpace(data.Depot), "depot is required");
        Input.Require(data.Links.All(x => x is not null && !string.IsNullOrWhiteSpace(x.From) && !string.IsNullOrWhiteSpace(x.To)), "link locations are required");
        Input.Require(data.Links.Select(x => (x.From, x.To)).Distinct().Count() == data.Links.Length, "duplicate directed link");
        var orders = data.Accepted.Concat(data.Incoming).ToArray();
        Input.Require(orders.All(x => x is not null && !string.IsNullOrWhiteSpace(x.Id)
            && !string.IsNullOrWhiteSpace(x.Pickup) && !string.IsNullOrWhiteSpace(x.Delivery)), "order identities and locations are required");
        Input.Require(orders.Select(x => x.Id).Distinct().Count() == orders.Length, "duplicate order id");
        this.data = data;
        links = data.Links.ToDictionary(x => (x.From, x.To));
        sites = data.Links.SelectMany(x => new[] { x.From, x.To })
            .Concat(orders.SelectMany(x => new[] { x.Pickup, x.Delivery }))
            .Append(data.Depot).ToHashSet();
        foreach (var link in data.Links)
            Input.Require(link.Duration > 0 && Input.FiniteNonnegative(link.Cost) && link.From != link.To, "invalid directed link");
        // Require a direct travel link between each pair of distinct locations.
        foreach (var a in sites) foreach (var b in sites)
            Input.Require(a == b || links.ContainsKey((a, b)), "missing direct travel link " + a + "->" + b);
        foreach (var order in orders)
            Input.Require(order.Quantity > 0 && order.Release >= 0 && order.LatestDelivery >= order.Release, "invalid order " + order.Id);
    }

    public Plan? Solve(string start, int time, IReadOnlyList<Order> orders, HashSet<string> picked, HashSet<string> delivered)
    {
        // Enumerate pickup/delivery sequences that respect precedence.
        // State is copied at each branch so a rejected candidate cannot mutate a plan.
        Plan? best = null;
        bool costOverflow = false;
        void Search(string site, int at, HashSet<string> hasPicked, HashSet<string> hasDelivered, List<Step> path, double cost)
        {
            if (at > data.Horizon || (best is not null && cost > best.Cost)) return;
            if (hasDelivered.Count == orders.Count)
            {
                var (duration, travelCost) = Travel(site, data.Depot);
                if (duration > data.Horizon - at) return;
                var endPath = new List<Step>(path);
                if (duration > 0) endPath.Add(new("move", site, data.Depot, at, at + duration));
                double totalCost = cost + travelCost;
                if (!double.IsFinite(totalCost)) { costOverflow = true; return; }
                var plan = new Plan(endPath.ToArray(), totalCost, at + duration);
                if (best is null || plan.Cost < best.Cost || (plan.Cost == best.Cost && plan.End < best.End)) best = plan;
                return;
            }
            int load = orders.Where(o => hasPicked.Contains(o.Id) && !hasDelivered.Contains(o.Id)).Sum(o => o.Quantity);
            foreach (var order in orders)
            {
                if (hasDelivered.Contains(order.Id)) continue;
                bool pickup = !hasPicked.Contains(order.Id);
                if (pickup && order.Quantity > data.Capacity - load) continue;
                string nextSite = pickup ? order.Pickup : order.Delivery;
                var (duration, travelCost) = Travel(site, nextSite);
                if (duration > data.Horizon - at) continue;
                int arrive = at + duration;
                int begin = pickup ? Math.Max(arrive, order.Release) : arrive;
                if (begin > data.Horizon || data.ServiceTime > data.Horizon - begin) continue;
                int end = begin + data.ServiceTime;
                if (end > order.LatestDelivery || end > data.Horizon) continue;
                var nextPath = new List<Step>(path);
                if (duration > 0) nextPath.Add(new("move", site, nextSite, at, arrive));
                if (begin > arrive) nextPath.Add(new("wait", nextSite, nextSite, arrive, begin));
                nextPath.Add(new(pickup ? "pickup" : "delivery", nextSite, nextSite, begin, end, order.Id));
                var nextPicked = new HashSet<string>(hasPicked);
                var nextDelivered = new HashSet<string>(hasDelivered);
                if (pickup) nextPicked.Add(order.Id); else nextDelivered.Add(order.Id);
                double nextCost = cost + travelCost;
                if (!double.IsFinite(nextCost)) { costOverflow = true; continue; }
                Search(nextSite, end, nextPicked, nextDelivered, nextPath, nextCost);
            }
        }
        Search(start, time, new HashSet<string>(picked), new HashSet<string>(delivered), [], 0);
        if (best is null && costOverflow)
            throw new OverflowException("Travel cost exceeds finite range; rescale input costs.");
        return best;
    }

    public void CheckPlan(Step[] steps, IReadOnlyList<Order> accepted)
    {
        string site = data.Depot;
        int time = 0, load = 0;
        double travelCost = 0;
        var pickup = new HashSet<string>();
        var delivery = new HashSet<string>();
        foreach (var step in steps)
        {
            Input.Assert(step.From == site && step.Start == time && step.End > step.Start, "route continuity");
            if (step.Kind == "move")
            {
                Input.Assert(links[(step.From, step.To)].Duration == step.End - step.Start, "travel duration");
                travelCost += links[(step.From, step.To)].Cost;
                Input.Assert(double.IsFinite(travelCost), "full-plan travel cost exceeds finite range");
            }
            else
            {
                Input.Assert(step.Kind is "wait" or "pickup" or "delivery", "known step kind");
                Input.Assert(step.From == step.To, "service/wait location");
                if (step.Kind is "pickup" or "delivery")
                {
                    var order = accepted.Single(o => o.Id == step.Order);
                    Input.Assert(step.End - step.Start == data.ServiceTime, "service duration");
                    if (step.Kind == "pickup")
                    {
                        Input.Assert(order.Pickup == site && step.Start >= order.Release && pickup.Add(order.Id), "pickup once after release");
                        load += order.Quantity;
                    }
                    else
                    {
                        Input.Assert(order.Delivery == site && step.End <= order.LatestDelivery && pickup.Contains(order.Id) && delivery.Add(order.Id), "delivery precedence/deadline");
                        load -= order.Quantity;
                    }
                }
            }
            Input.Assert(load >= 0 && load <= data.Capacity, "onboard capacity");
            site = step.To;
            time = step.End;
        }
        Input.Assert(site == data.Depot && time <= data.Horizon && load == 0 && delivery.Count == accepted.Count, "completed plan");
    }

    (int duration, double cost) Travel(string from, string to)
    {
        if (from == to) return (0, 0);
        var link = links[(from, to)];
        return (link.Duration, link.Cost);
    }
}
