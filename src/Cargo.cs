using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace LtAdr
{
    // The operator supplies the result of the modular-cargo inspection.
    // A rejection is an input decision, before any routing penalty can apply.
    internal static class Cargo
    {
        internal static Case Parse(IEnumerable<string> lines, Action<string> log)
        {
            if (lines == null) throw new ArgumentNullException(nameof(lines));
            var input = new List<string>();
            var decisions = new Dictionary<string, (string Kind, int Units, int Line)>(StringComparer.Ordinal);
            foreach (string line in lines)
            {
                var row = line.Split('#')[0].Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                bool cargo = row.Length > 0 && row[0] == "cargo";
                input.Add(cargo ? "" : line); // Preserve the line numbers used by Input.Parse.
                if (!cargo) continue;
                if (row.Length != 4 ||
                    !int.TryParse(row[3], NumberStyles.None, CultureInfo.InvariantCulture, out int units) ||
                    !Allowed(row[2], units))
                    throw new InvalidDataException("Invalid cargo decision or unit count at line " + input.Count);
                if (decisions.ContainsKey(row[1]))
                    throw new InvalidDataException("Duplicate cargo decision for " + row[1] + " at line " + input.Count);
                decisions.Add(row[1], (row[2], units, input.Count));
            }

            // Validate every original request, including rejected ones. Only valid cases
            // can produce notification events or allocate package identifiers.
            var data = Input.Parse(input);
            if (decisions.Count == 0) return data;
            long packages = data.Orders.Count;
            long segments = data.Segments.Count;
            var chains = data.Segments.Values.ToLookup(x => x.Order);
            foreach (var item in decisions)
            {
                if (!data.Orders.ContainsKey(item.Key))
                    throw new InvalidDataException("Unknown cargo request " + item.Key + " at line " + item.Value.Line);
                long change = item.Value.Units - 1L;
                packages += change;
                segments += change * chains[item.Key].Count();
            }
            if (packages + data.Fleet.Count > int.MaxValue || segments > int.MaxValue)
                throw new InvalidDataException("The expanded cargo exceeds the number of addressable layers or legs.");

            // Reserve all original names, even if a later decision removes the request.
            var reserved = new HashSet<string>(data.Orders.Keys, StringComparer.Ordinal);
            reserved.UnionWith(data.Fleet.Keys);
            reserved.UnionWith(data.Sites.Keys);
            foreach (var item in decisions.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                int count = item.Value.Units;
                if (count == 1) continue;
                string id = item.Key;
                var original = data.Orders[id];
                data.Orders.Remove(id);
                foreach (var leg in chains[id]) data.Segments.Remove(leg.Key);
                if (count == 0)
                {
                    log?.Invoke("CARGO_REJECT_NOTIFY request=" + id + " reason=" + item.Value.Kind);
                    continue;
                }

                var names = new List<string>();
                long suffix = 0;
                while (names.Count < count)
                {
                    string child = id + "__unit" + (++suffix).ToString(CultureInfo.InvariantCulture);
                    if (!reserved.Add(child)) continue;
                    names.Add(child);
                    data.Orders.Add(child, new Order
                    {
                        Id = child, ParentId = original.Id, Regular = original.Regular, Collection = original.Collection,
                        From = original.From, To = original.To,
                        Release = original.Release, PickMin = original.PickMin, PickMax = original.PickMax,
                        DropMin = original.DropMin, DropMax = original.DropMax, Travel = original.Travel,
                        Handling = original.Handling, Penalty = original.Penalty
                    });
                    foreach (var leg in chains[id])
                    {
                        string key = child + "/" + leg.Index;
                        data.Segments.Add(key, new Leg
                        {
                            Key = key, Order = child, Index = leg.Index, Mode = leg.Mode,
                            Home = leg.Home, From = leg.From, To = leg.To
                        });
                    }
                }
                log?.Invoke("CARGO_SPLIT request=" + id + " units=" + count + " packages=" + string.Join(",", names));
            }
            return data;
        }

        private static bool Allowed(string kind, int units)
        {
            switch (kind)
            {
                case "standard": return units == 1;
                case "split": return units >= 2;
                case "unsplittable":
                case "perishable":
                case "special": return units == 0;
                default: return false;
            }
        }
    }
}
