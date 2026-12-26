using System;
using System.Collections.Generic;
using System.Linq;

namespace LtAdr
{
    // Table 3 uses the proof numbering. Costs here are unweighted.
    // A package layer has one source/sink and one set of states per carrier leg.
    internal static class Network
    {
        internal static Graph Build(Case data, IEnumerable<string> visible, Action checkTime = null, bool trim = true)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (data.Handling <= 0 || data.Transfer <= 0 || data.Transfer % 2 != 0)
                throw new ArgumentException("Handling must advance time and a terminal transfer needs two positive integral halves.");
            var orders = visible.Distinct().OrderBy(id => id, StringComparer.Ordinal)
                .Select(id => data.Orders[id]).ToList();
            var legs = orders.ToDictionary(o => o.Id, o => data.Legs(o.Id));
            // Cargo.Parse copies the same endpoints and windows to each box.
            // Keep the original request explicit, even if a user ID looks like a box ID.
            var split = orders.Where(o => o.ParentId != null).GroupBy(o => o.ParentId)
                .ToDictionary(g => g.Key, g => g.Select(o => o.Id).ToArray());
            var graph = new Graph(data, checkTime);
            foreach (var order in orders)
            {
                var chain = legs[order.Id];
                if (chain.Count == 0 || chain[0].From != order.From || chain.Last().To != order.To)
                    throw new ArgumentException("Incomplete delivery chain for " + order.Id);
                for (int i = 0; i < chain.Count; ++i)
                    if (chain[i].Index != i || chain[i].Key != order.Id + "/" + i ||
                        (i > 0 && (chain[i - 1].To != chain[i].From || !data.Stops.ContainsKey(chain[i].From))))
                        throw new ArgumentException("Invalid leg sequence for " + order.Id);
            }
            // Only a vehicle handover can support a multi-minute hold for other
            // parcels aboard. Index surviving resources once across vehicles.
            var handoverHolds = new HashSet<string>();
            foreach (var v in data.Fleet.Values.OrderBy(x => x.Id, StringComparer.Ordinal))
            {
                var layer = graph.Add(v.Id);
                new Builder(data, layer, legs, v, null, handoverHolds).AddActions(split);
                layer.Add("S", "T", v.StartMin, v.StartMin, 3, 0);
                if (trim) layer.Trim();
                if (data.Transfer <= 2) continue;
                for (int i = 0; i < layer.Edges.Count; ++i)
                {
                    if ((i & 255) == 0) checkTime?.Invoke();
                    var e = layer.Edges[i];
                    if ((e.Family == 12 || e.Family == 13) && e.Resource != null)
                        handoverHolds.Add(e.Resource);
                }
            }
            foreach (var order in orders)
            {
                var layer = graph.Add(order.Id);
                foreach (var leg in legs[order.Id])
                    new Builder(data, layer, legs, null, leg, handoverHolds).AddActions(split);
                // This connector represents a choice, not a physical action or
                // notification. A request received too late can only be refused.
                int earliest = Math.Min(order.DropMax, Math.Max(order.Release, order.PickMin));
                layer.Add("S", "T", earliest, earliest, 3, order.Penalty);
                if (trim) layer.Trim();
            }
            return graph;
        }

        private sealed class Builder
        {
            private readonly Case data;
            private readonly Layer layer;
            private readonly Dictionary<string, List<Leg>> chains;
            private readonly Vehicle vehicle;
            private readonly ISet<string> handoverHolds;
            private readonly Leg leg;
            private readonly Order parcel;
            private readonly Mode mode;
            private readonly string home, prefix;
            private readonly int first, last;
            private readonly List<(string site, string state)> origins = new List<(string, string)>();
            private readonly HashSet<string> serviceDepartures = new HashSet<string>();
            private readonly HashSet<string> serviceArrivals = new HashSet<string>();
            private readonly List<(string site, string state)> destinations = new List<(string, string)>();
            private readonly Dictionary<(string Site, int Start), List<(Order Order, string Key, string Mark)>> windows =
                new Dictionary<(string, int), List<(Order, string, string)>>();

            internal Builder(Case data, Layer layer, Dictionary<string, List<Leg>> chains,
                Vehicle vehicle, Leg leg, ISet<string> handoverHolds)
            {
                this.data = data;
                this.layer = layer;
                this.chains = chains;
                this.vehicle = vehicle;
                this.handoverHolds = handoverHolds;
                this.leg = leg;
                parcel = leg == null ? null : data.Orders[leg.Order];
                mode = vehicle?.Mode ?? leg.Mode;
                home = vehicle?.Home ?? leg.Home;
                prefix = leg == null ? "v/" : leg.Key + "/";
                first = Math.Max(0, vehicle?.StartMin ?? Math.Max(parcel.Release, parcel.PickMin));
                last = Math.Min(data.Horizon, vehicle?.EndMax ?? parcel.DropMax);
            }

            private string Node(string state, int time) => prefix + state + "@" + time;
            private static string StopState(string site) => "stop/" + site;
            private string Action(string action, int start, int end) => mode + "/" + action + "/" + start + "/" + end;
            private bool Eligible(Leg candidate) => candidate.Mode == mode && candidate.Home == home;
            private bool Open(string site, int t) => !data.Stops.TryGetValue(site, out var stop) ||
                (t >= stop.Open && t <= stop.Close);
            private bool Accessible(string site) => mode == Mode.LT
                ? site == data.Depot || data.Stops.ContainsKey(site)
                : site == home || (site != data.Depot && !data.Stops.ContainsKey(site) && data.Sites[site].Zone == home);

            internal void AddActions(Dictionary<string, string[]> split)
            {
                // An LT may start at the DC once. Only its final return reaches the return state.
                // An ADR can visit its home terminal between local jobs.
                AddStop(home);
                if (mode == Mode.LT)
                {
                    foreach (var stop in data.Stops.Values.OrderBy(s => s.Rank)
                        .ThenBy(s => s.Id, StringComparer.Ordinal)) AddStop(stop.Id);
                    if (vehicle != null || leg.To == data.Depot)
                    {
                        // Keep the arrival depot separate from the dispatch depot.
                        // An inbound truck may unload several collections, never restart.
                        origins.Add((home, "return/" + home));
                        destinations.Add((home, "return/" + home));
                        Dwell(home, "return/" + home);
                    }
                }
                if (vehicle != null)
                {
                    string end = mode == Mode.LT ? "return/" + home : StopState(home);
                    for (int t = first; t <= last; ++t)
                    {
                        if (!Open(home, t)) continue;
                        if (t <= vehicle.StartMax)
                            layer.Add("S", Node(StopState(home), t), t, t, 1, 0);
                        if (t >= vehicle.EndMin)
                            layer.Add(Node(end, t), "T", t, t, 2, 0);
                    }
                }
                foreach (var chain in chains.Values)
                {
                    var order = data.Orders[chain[0].Order];
                    var boxes = order.ParentId == null ? null : split[order.ParentId];
                    if (boxes == null || boxes[0] == order.Id)
                    {
                        if (Eligible(chain[0])) Service(chain[0], true, boxes);
                        if (Eligible(chain.Last())) Service(chain.Last(), false, boxes);
                    }
                    // A change of carrier remains a separate decision for each box.
                    for (int i = 1; i < chain.Count; ++i) Transfer(chain[i - 1], chain[i]);
                }
                foreach (var window in windows)
                    Exchange(window.Key.Site, window.Key.Start, window.Value);
                Travel();
            }

            private void AddStop(string site)
            {
                string state = StopState(site);
                origins.Add((site, state));
                destinations.Add((site, state));
                Dwell(site, state);
            }

            // These are occupied movements, including waiting and carried-through handling.
            private Edge Occupied(string from, string to, int t, int end, int family, double cost, string action)
            {
                return layer.Add(Node(from, t), Node(to, end), t, end, family, cost, Action(action, t, end), leg?.Key);
            }

            private void Dwell(string site, string state)
            {
                // Standby ends at each grid boundary. A longer hold is only
                // for a parcel riding through one half of a real transfer.
                int half = data.Transfer / 2;
                bool through = parcel != null && half > 1 && data.Stops.ContainsKey(site) && state == StopState(site);
                for (int t = first; t < last; ++t)
                {
                    if (!Open(site, t)) continue;
                    double rate = vehicle?.Wait ?? parcel.Travel;
                    if (Open(site, t + 1)) Occupied(state, state, t, t + 1, 7, rate, "hold/" + state);
                    if (through && half <= last - t && Open(site, t + half) &&
                        handoverHolds.Contains(Action("hold/" + state, t, t + half)))
                        Occupied(state, state, t, t + half, 7, half * rate, "hold/" + state);
                }
            }

            private void Travel()
            {
                // A drive ends at a physical location. Customer arrivals have
                // no outgoing drive. They must wait or enter a service phase.
                foreach (var from in origins)
                foreach (var to in destinations)
                {
                    if (from.state == to.state) continue;
                    // Re-entering a customer approach before the next operation
                    // would freeze a fictitious arrival. Keep terminal returns.
                    if (from.site == to.site && !data.Stops.ContainsKey(to.site)) continue;
                    if (mode == Mode.LT)
                    {
                        if (from.state == "return/" + home) continue;
                        if (to.site == home && (from.site == home || to.state != "return/" + home)) continue;
                        // Rank is only a deterministic iteration order. Directed
                        // travel data and stop hours decide which visits are legal.
                    }
                    int duration = data.Travel(mode, from.site, to.site);
                    if (duration < 0 || duration > last - first) continue;
                    if (duration == 0 && from.site != to.site)
                        throw new ArgumentException("Travel between distinct sites must advance time.");
                    for (int t = first; t <= last - duration; ++t)
                    {
                        if (!Open(from.site, t) || !Open(to.site, t + duration)) continue;
                        Occupied(from.state, to.state, t, t + duration, 4,
                            duration * (vehicle?.Travel ?? parcel.Travel), "move/" + from.state + "/" + to.state);
                    }
                }
            }

            private void Service(Leg service, bool pickup, string[] boxes)
            {
                var order = data.Orders[service.Order];
                string site = pickup ? order.From : order.To;
                if (!Accessible(site)) return;
                bool own = parcel?.RequestId == order.RequestId;
                if (own && leg.Index != service.Index) return;
                string action = (pickup ? "load/" : "unload/") + order.RequestId;
                string point = action + "/" + site;
                string arrival = "a/" + point, pass = "p/" + point;
                // Co-located operations return to one neutral state. This
                // factors out the dense DC departure-by-arrival cross product.
                // Own unloading keeps a private completion state before T.
                bool atDepot = mode == Mode.LT && site == home;
                string onward = atDepot ? (pickup ? StopState(home) : "return/" + home) : "d/site/" + site;
                string departure = own && !pickup ? "d/" + point : onward;
                // An aboard unit may visit its own pickup again. Only the
                // private initial entrance can load it. Passing its delivery
                // point stays on the route and cannot reach the end connector.
                string entrance = own && pickup ? "initial/" + point : arrival;
                // The driver can choose among co-located operations when service
                // actually starts. Never freeze a future order into an inbound
                // road arc. A depot return cannot lead back to a new LT sortie.
                string approach = atDepot ? onward
                    : data.Stops.ContainsKey(site) ? StopState(site) : "a/site/" + site;
                bool customer = !atDepot && !data.Stops.ContainsKey(site);
                if (customer && serviceArrivals.Add(site))
                {
                    destinations.Add((site, approach));
                    Dwell(site, approach);
                }
                if (!atDepot && serviceDepartures.Add(onward))
                {
                    origins.Add((site, onward));
                    Dwell(site, onward);
                }
                int min = Math.Max(first, Math.Max(order.Release, pickup ? order.PickMin : order.DropMin));
                int max = Math.Min(last, pickup ? order.PickMax : order.DropMax);
                int h = data.Handling;
                for (int t = min; t <= max; ++t)
                {
                    // The delivery window constrains the beginning of unloading.
                    if (h > data.Horizon - t || (!(own && !pickup) && h > last - t)) continue;
                    int end = t + h;
                    if (!Open(site, t) || !Open(site, end)) continue;
                    if (own && pickup) layer.Add("S", Node(entrance, t), t, t, 1, 0);
                    Occupied(approach, arrival, t, t, 4, 0, "move/" + approach + "/" + arrival);
                    // After service, wait on the departure side until deciding
                    // to drive away or start another operation at this site.
                    if (customer)
                        Occupied(onward, arrival, t, t, 4, 0, "move/" + onward + "/" + arrival);
                    if (own && !pickup) layer.Add(Node(departure, end), "T", end, end, 2, 0);

                    if (vehicle != null && pickup && data.LiteralTransferWindow && end > max) continue;
                    if (boxes != null && (vehicle != null || own))
                    {
                        BoxHandling(boxes, pickup, action, entrance, departure, t, end);
                        // The same vehicle may handle siblings on separate visits.
                        // A box that stays aboard must not be loaded or unloaded again.
                        if (own && boxes.Length > 1 && end <= last)
                            Occupied(arrival, onward, t, end, pickup ? 14 : 15, 0, action);
                    }
                    else if (vehicle != null || own)
                    {
                        // The vehicle's zero-duration tfI/tfII pair starts
                        // when loading finishes. The proof uses I_r for both.
                        string handled = pickup ? "loaded/" + point : departure;
                        var operation = Occupied(entrance, handled, t, end, pickup ? 5 : 6,
                            h * (vehicle?.Handling ?? parcel.Handling), action);
                        operation.OperationOrder = order.Id;
                        if (pickup)
                        {
                            // Distinct before/after phases prevent the zero-time tfI/tfII pair cycling.
                            string mid = Node("ts/" + point, end);
                            layer.Add(Node(handled, end), mid, end, end, 12, 0, mark: vehicle == null ? null : service.Key);
                            layer.Add(mid, Node(departure, end), end, end, 13, 0);
                        }
                    }
                    else
                        Occupied(arrival, departure, t, end, pickup ? 14 : 15, 0, action);

                    if (end > max) continue;
                    int family = pickup ? 8 : 10;
                    Occupied(arrival, pass, t, end, family, h * (vehicle?.Pass ?? parcel.Handling),
                        "passI/" + point).PassPoint = point;
                    Occupied(pass, onward, end, end, family + 1, 0, "passII/" + point);
                }
            }

            private void BoxHandling(string[] boxes, bool pickup, string action, string entrance,
                string departure, int t, int end)
            {
                int family = pickup ? 5 : 6;
                string done = "handled/" + action;
                // One timed resource per vehicle operation. Every participating
                // box and every box riding through uses one place on this resource.
                var interval = Occupied(entrance, done, t, end, family,
                    data.Handling * (vehicle?.Handling ?? parcel.Handling), action);
                interval.HandlingStart = t;
                string enter = interval.To, exit = Node(departure, end);

                void Member(string id, string from, string to)
                {
                    // The second resource identifies the box on its own carrier.
                    // Two robots may use the same timed resource at the same site.
                    string key = "box/" + action + "/" + id;
                    string selected = pickup ? Node("board/" + key, end) : to;
                    var member = layer.Add(from, selected, end, end, family, 0,
                        resource: Action(key, t, end), leg: leg?.Key);
                    member.OperationOrder = id;
                    member.HandlingStart = t;
                    if (!pickup) return;
                    string mid = Node("ts/" + key, end);
                    layer.Add(selected, mid, end, end, 12, 0,
                        mark: vehicle == null ? null : chains[id][0].Key).HandlingStart = t;
                    layer.Add(mid, to, end, end, 13, 0).HandlingStart = t;
                }

                if (parcel != null)
                {
                    Member(parcel.Id, enter, exit);
                    return;
                }
                void Link(string from, string to) =>
                    layer.Add(from, to, end, end, family, 0).HandlingStart = t;
                ChooseMembers(enter, exit, end, boxes.Length, i => "box/" + action + "/" + boxes[i],
                    Link, (i, from, to) => Member(boxes[i], from, to));
            }

            private void Transfer(Leg sender, Leg receiver)
            {
                bool package = parcel != null;
                bool send = package ? leg.Key == sender.Key : Eligible(sender);
                bool receive = !package && Eligible(receiver);
                if (!send && !receive) return;
                string site = sender.To;
                if (!Accessible(site)) return;
                var order = data.Orders[sender.Order];
                int half = data.Transfer / 2;
                int begin = Math.Max(first, Math.Max(order.Release, order.PickMin));
                int cutoff = !package && data.LiteralTransferWindow ? order.PickMax : order.DropMax;
                for (int t = begin; t <= last - data.Transfer && t <= cutoff - half; ++t)
                {
                    // Vehicle options are collected before the first edge is
                    // emitted, so the usual Layer.Add budget check comes later.
                    if (((t - begin) & 255) == 0) layer.CheckTime?.Invoke();
                    int mid = t + half, end = mid + half;
                    if (!Open(site, t) || !Open(site, end)) continue;
                    string key = order.Id + "/" + sender.Index + "/" + site + "/" + mid;
                    if (!package)
                    {
                        if (!windows.TryGetValue((site, t), out var options))
                            windows.Add((site, t), options = new List<(Order, string, string)>());
                        options.Add((order, key, receive ? receiver.Key : null));
                        continue;
                    }
                    string station = StopState(site);
                    string state = Node("ts/" + key, mid);
                    string after = receiver.Key + "/" + station + "@" + end;
                    double cost = order.Travel * half;
                    layer.Add(Node(station, t), state, t, mid, 12, cost, send: key, receive: key).TransferStart = t;
                    layer.Add(state, after, mid, end, 13, cost).TransferStart = t;
                }
            }

            private void Exchange(string site, int t, List<(Order Order, string Key, string Mark)> options)
            {
                int mid = t + data.Transfer / 2, end = t + data.Transfer;
                string station = StopState(site);
                string enter = Node("exchange/" + site + "/enter", mid);
                string exit = Node("exchange/" + site + "/exit", mid);
                layer.Add(Node(station, t), enter, t, mid, 12, 0,
                    resource: Action("hold/" + station, t, mid)).TransferStart = t;
                layer.Add(exit, Node(station, end), mid, end, 13, 0,
                    resource: Action("hold/" + station, mid, end)).TransferStart = t;

                // Later releases prepend sends and append receipts. No new item
                // splits a link in an earlier path. Only visible requests occur.
                var items = options.Where(x => x.Mark == null).OrderByDescending(x => x.Order.Release)
                    .ThenBy(x => x.Key, StringComparer.Ordinal)
                    .Concat(options.Where(x => x.Mark != null).OrderBy(x => x.Order.Release)
                        .ThenBy(x => x.Key, StringComparer.Ordinal)).ToList();
                void Link(string from, string to) =>
                    layer.Add(from, to, mid, mid, 12, 0).TransferStart = t;

                void Member(int i, string before, string after)
                {
                    // Time is shared. Each participating vehicle still incurs
                    // both halves of this request's transfer cost exactly once.
                    var item = items[i];
                    bool sending = item.Mark == null;
                    layer.Add(before, after, mid, mid, 12, item.Order.Travel * data.Transfer,
                        mark: item.Mark, send: sending ? item.Key : null,
                        receive: sending ? null : item.Key).TransferStart = t;
                }
                ChooseMembers(enter, exit, mid, items.Count, i => items[i].Key, Link, Member);
            }

            // Every nonempty subset has one path. Only a chosen item can exit.
            // Scan links skip intermediate items without consuming time.
            private void ChooseMembers(string enter, string exit, int time, int count,
                Func<int, string> key, Action<string, string> link, Action<int, string, string> member)
            {
                string previous = null, scan = null;
                for (int i = 0; i < count; i++)
                {
                    string id = key(i);
                    string before = Node("take/" + id, time);
                    string after = Node("taken/" + id, time);
                    link(enter, before);
                    if (previous != null)
                    {
                        string next = Node("scan/" + id, time);
                        link(previous, next);
                        if (scan != null) link(scan, next);
                        link(next, before);
                        scan = next;
                    }
                    member(i, before, after);
                    link(after, exit);
                    previous = after;
                }
            }
        }
    }
}
