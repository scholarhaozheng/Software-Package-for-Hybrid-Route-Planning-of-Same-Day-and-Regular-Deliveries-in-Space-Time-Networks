using System;
using System.Collections.Generic;
using System.Linq;

namespace LtAdr
{
    internal enum Mode { LT, ADR }

    internal sealed class Site
    {
        internal string Id, Zone;
    }

    internal sealed class Stop
    {
        internal string Id;
        internal int Rank, Open, Close;
    }

    internal sealed class Vehicle
    {
        internal string Id, Home;
        internal Mode Mode;
        internal int Capacity, Duty, StartMin, StartMax, EndMin, EndMax;
        internal double Travel, Handling, Wait, Pass;
    }

    internal sealed class Order
    {
        internal string Id, From, To;
        // A split creates individual box paths but preserves the service request.
        internal string ParentId;
        internal string RequestId => ParentId ?? Id;
        internal bool Regular, Collection;
        internal int Release, PickMin, PickMax, DropMin, DropMax;
        internal double Penalty, Travel, Handling;
    }

    internal sealed class Leg
    {
        internal string Key, Order, From, To, Home;
        internal int Index;
        internal Mode Mode;
    }

    internal static class Transition
    {
        internal static string Sender(string key) => Segment(key, 0);
        internal static string Receiver(string key) => Segment(key, 1);
        private static string Segment(string key, int offset)
        {
            string[] fields = key.Split('/');
            if (fields.Length != 4) throw new InvalidOperationException("Malformed transfer " + key);
            return fields[0] + "/" + checked(int.Parse(fields[1]) + offset);
        }
    }

    internal sealed class Case
    {
        internal int Horizon, Handling, Transfer, Pre, Period, Delay, MaxPaths, MaxNodes, MaxRounds, MaxStates, Seconds;
        internal double EtaK, EtaR;
        internal bool LiteralTransferWindow;
        internal string Depot;
        internal readonly Dictionary<string, Stop> Stops = new Dictionary<string, Stop>();
        internal readonly Dictionary<string, Site> Sites = new Dictionary<string, Site>();
        internal readonly Dictionary<string, Vehicle> Fleet = new Dictionary<string, Vehicle>();
        internal readonly Dictionary<string, Order> Orders = new Dictionary<string, Order>();
        internal readonly Dictionary<string, Leg> Segments = new Dictionary<string, Leg>();
        internal readonly Dictionary<(Mode, string, string), int> Times = new Dictionary<(Mode, string, string), int>();
        internal int Travel(Mode mode, string a, string b) =>
            a == b ? 0 : Times.TryGetValue((mode, a, b), out int t) ? t : -1;
        internal List<Leg> Legs(string orderId) =>
            Segments.Values.Where(x => x.Order == orderId).OrderBy(x => x.Index).ToList();
    }

    internal sealed class Graph
    {
        internal readonly Case Data;
        internal readonly Dictionary<string, Layer> Layers = new Dictionary<string, Layer>();
        private readonly Action checkTime;
        internal Graph(Case data, Action checkTime = null) { Data = data; this.checkTime = checkTime; }
        internal Layer Add(string id)
        {
            var layer = new Layer(id, Data.Fleet.ContainsKey(id), checkTime);
            Layers.Add(id, layer);
            return layer;
        }
        internal IEnumerable<Layer> Vehicles => Layers.Values.Where(x => x.IsVehicle);
        internal IEnumerable<Layer> Packages => Layers.Values.Where(x => !x.IsVehicle);
        internal IEnumerable<Leg> Legs => Data.Segments.Values.Where(x => Layers.ContainsKey(x.Order));
    }

    internal sealed class Layer
    {
        internal readonly string Id;
        internal readonly bool IsVehicle;
        internal readonly List<Edge> Edges = new List<Edge>();
        internal readonly Dictionary<string, Edge> ById = new Dictionary<string, Edge>();
        internal readonly Dictionary<string, List<Edge>> Out = new Dictionary<string, List<Edge>>();
        internal readonly Action CheckTime;
        internal Layer(string id, bool isVehicle, Action checkTime = null)
        {
            Id = id;
            IsVehicle = isVehicle;
            CheckTime = checkTime;
        }
        // Remove only edges that cannot occur on any S-to-T path. Keep the
        // exact objects and identities of all survivors for branch/history keys.
        internal void Trim()
        {
            var incoming = Edges.ToLookup(e => e.To);
            HashSet<string> Reach(string first, bool reverse)
            {
                var seen = new HashSet<string> { first };
                var open = new Queue<string>();
                open.Enqueue(first);
                while (open.Count != 0)
                {
                    if ((seen.Count & 255) == 0) CheckTime?.Invoke();
                    var node = open.Dequeue();
                    IEnumerable<Edge> options = reverse ? incoming[node] :
                        Out.TryGetValue(node, out var edges) ? edges : Enumerable.Empty<Edge>();
                    foreach (var edge in options)
                    {
                        string next = reverse ? edge.From : edge.To;
                        if (seen.Add(next)) open.Enqueue(next);
                    }
                }
                return seen;
            }
            var forward = Reach("S", false);
            var backward = Reach("T", true);
            Edges.RemoveAll(e => !forward.Contains(e.From) || !backward.Contains(e.To));
            ById.Clear();
            Out.Clear();
            foreach (var e in Edges)
            {
                ById.Add(e.Id, e);
                if (!Out.ContainsKey(e.From)) Out.Add(e.From, new List<Edge>());
                Out[e.From].Add(e);
            }
        }

        internal Edge Add(string from, string to, int t, int end, int family, double cost,
            string resource = null, string leg = null, string mark = null, string send = null, string receive = null)
        {
            if ((Edges.Count & 255) == 0) CheckTime?.Invoke();
            if (t > end || from == to || from == "T" || to == "S" || double.IsNaN(cost) ||
                double.IsInfinity(cost) || cost < 0 || family < 1 || family > (IsVehicle ? 13 : 15))
                throw new InvalidOperationException("Invalid action in layer " + Id);
            var id = string.Join("|", Id, from, to, t, end, family, resource, leg, mark, send, receive);
            if (ById.TryGetValue(id, out var existing))
            {
                if (existing.Cost != cost) throw new InvalidOperationException("Ambiguous action " + id);
                return existing;
            }
            var edge = new Edge { Id = id, Owner = Id, From = from, To = to, Start = t, End = end,
                Family = family, Cost = cost, Resource = resource, Leg = leg, Mark = mark,
                Send = send, Receive = receive };
            ById.Add(id, edge);
            Edges.Add(edge);
            if (!Out.ContainsKey(from)) Out.Add(from, new List<Edge>());
            Out[from].Add(edge);
            return edge;
        }
    }

    internal sealed class Edge
    {
        internal string Id, Owner, From, To, Resource, Leg, Mark, Send, Receive, OperationOrder;
        // A pass identifies the operation, without its time. Only an actual
        // movement to another site starts a new visit.
        internal string PassPoint;
        // Lock the participants when a shared physical action starts.
        internal int? TransferStart, HandlingStart;
        internal int CommitTime => HandlingStart ?? TransferStart ?? Start;
        internal bool TransferControl => TransferStart.HasValue && Start == End && Send == null && Receive == null;
        // Ordinary handling has one edge. Split orders use a timed interval
        // and one identified zero-time incidence per box in that interval.
        internal bool HandlingMember => (Family == 5 || Family == 6) &&
            (!HandlingStart.HasValue || OperationOrder != null);
        internal bool HandlingControl => HandlingStart.HasValue && Start == End && Resource == null && Mark == null;
        internal bool Unloads => Family == 6 && HandlingMember;
        internal bool IsTravelBetweenSites => Family == 4 && End > Start;
        internal int Start, End, Family;
        internal double Cost;
        internal bool Idle => Family == 3;
        internal bool Connector => Family <= 3;
    }

    internal sealed class Route
    {
        internal readonly Layer Layer;
        internal string Owner => Layer.Id;
        internal readonly string Key;
        internal readonly List<Edge> Edges;
        internal readonly double Cost;
        internal bool Idle => Edges[0].Idle;
        internal readonly HashSet<string> Marks = new HashSet<string>(), Resources = new HashSet<string>(),
            Sends = new HashSet<string>(), Receives = new HashSet<string>(), Ids = new HashSet<string>();
        internal readonly Dictionary<string, HashSet<string>> Load = new Dictionary<string, HashSet<string>>();

        internal Route(Layer layer, IEnumerable<Edge> path)
        {
            Layer = layer;
            Edges = path.ToList();
            var visited = new HashSet<string> { "S" };
            Edge last = null;
            foreach (var e in Edges)
            {
                if (!layer.ById.TryGetValue(e.Id, out var found) || !ReferenceEquals(e, found) ||
                    e.From != (last?.To ?? "S") || (last != null && e.Start != last.End) ||
                    !visited.Add(e.To) || !Ids.Add(e.Id) || (e.Mark != null && !Marks.Add(e.Mark)) ||
                    (e.Send != null && !Sends.Add(e.Send)) || (e.Receive != null && !Receives.Add(e.Receive)) ||
                    (e.Resource != null && !Resources.Add(e.Resource)))
                    throw new InvalidOperationException("Invalid or repeated action in route of " + Owner);
                if (e.Leg != null && e.Resource != null)
                {
                    if (!Load.ContainsKey(e.Leg)) Load.Add(e.Leg, new HashSet<string>());
                    Load[e.Leg].Add(e.Resource);
                }
                last = e;
            }
            if (last == null || last.To != "T") throw new InvalidOperationException("Incomplete route of " + Owner);
            Cost = Edges.Sum(e => e.Cost);
            if (double.IsInfinity(Cost)) throw new OverflowException("Route cost overflow.");
            Key = string.Join(";", Edges.Select(e => e.Id));
        }
    }
}
