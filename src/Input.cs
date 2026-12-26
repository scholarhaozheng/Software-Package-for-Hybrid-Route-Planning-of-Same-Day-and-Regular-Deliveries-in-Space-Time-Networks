using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;

namespace LtAdr
{
    // Each mode uses the directed road distances supplied in the input.
    internal static class Input
    {
        private static int Int(string token) => int.Parse(token, NumberStyles.Integer, CultureInfo.InvariantCulture);
        private static double Num(string token, bool positive = false)
        {
            double n = double.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture);
            if (!(n >= 0) || double.IsInfinity(n) || (positive && n == 0))
                throw new FormatException("Invalid nonnegative number or rate " + token);
            return n;
        }
        private static Mode Kind(string s) => s == "ADR" ? Mode.ADR : s == "LT" ? Mode.LT :
            throw new FormatException("Expected LT or ADR.");
        private static string Id(string s)
        {
            if (!Regex.IsMatch(s, "^[a-zA-Z0-9_-]+$")) throw new FormatException("Invalid ID " + s);
            return s;
        }

        // Keep the text's exact decimal scale until after taking the ceiling.
        // Cost rates remain floating point. They never determine reachability.
        private static (BigInteger Units, int Power, int Digits) Measure(string token)
        {
            var m = Regex.Match(token, @"^\+?(?<whole>[0-9]*)(?:\.(?<part>[0-9]*))?(?:[eE](?<exp>[+-]?[0-9]+))?$");
            string part = m.Groups["part"].Value;
            string digits = (m.Groups["whole"].Value + part).TrimStart('0');
            if (!m.Success || digits.Length == 0) throw new FormatException("Expected a positive decimal distance or speed.");
            int exponent = m.Groups["exp"].Success ? Int(m.Groups["exp"].Value) : 0;
            int power = checked(exponent - part.Length);
            return (BigInteger.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture), power, digits.Length);
        }

        private static int TravelMinutes((BigInteger Units, int Power, int Digits) distance,
            (BigInteger Units, int Power, int Digits) speed)
        {
            long shift = (long)distance.Power - speed.Power;
            // Compare lengths before scaling. A large exponent alone must never
            // cause a large allocation for a tiny or out-of-range travel time.
            long difference = distance.Digits + shift - speed.Digits;
            if (difference < 0) return 1;
            if (difference > 9) throw new InvalidDataException("Invalid travel time.");
            BigInteger n = distance.Units, d = speed.Units;
            if (shift > 0) n *= BigInteger.Pow(10, checked((int)shift));
            if (shift < 0) d *= BigInteger.Pow(10, checked((int)-shift));
            BigInteger minutes = BigInteger.DivRem(n, d, out var remainder);
            if (!remainder.IsZero) ++minutes;
            if (minutes >= int.MaxValue / 4) throw new InvalidDataException("Invalid travel time.");
            return (int)minutes;
        }

        internal static Case Parse(IEnumerable<string> lines)
        {
            var c = new Case();
            var speeds = new Dictionary<Mode, (BigInteger Units, int Power, int Digits)>();
            var links = new List<(Mode Mode, string A, string B, (BigInteger Units, int Power, int Digits) Distance)>();
            bool limits = false;
            int number = 0;
            foreach (string line in lines)
            {
                number++;
                var row = line.Split('#')[0].Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (row.Length == 0) continue;
                try
                {
                    void Expect(int count)
                    {
                        if (row.Length != count) throw new FormatException("Expected " + count + " fields.");
                    }
                    switch (row[0])
                    {
                        case "case":
                            Expect(11);
                            if (c.Depot != null) throw new FormatException("Duplicate case.");
                            c.Depot = Id(row[1]); c.Horizon = Int(row[2]); c.Handling = Int(row[3]);
                            c.Transfer = Int(row[4]); c.Pre = Int(row[5]); c.Period = Int(row[6]);
                            c.Delay = Int(row[7]); c.EtaK = Num(row[8]); c.EtaR = Num(row[9]);
                            c.LiteralTransferWindow = row[10] == "pickup" ? true :
                                row[10] == "service" ? false : throw new FormatException("Expected pickup or service.");
                            break;
                        case "limits":
                            Expect(6);
                            if (limits) throw new FormatException("Duplicate limits.");
                            limits = true;
                            c.MaxPaths = Int(row[1]); c.MaxStates = Int(row[2]); c.MaxRounds = Int(row[3]);
                            c.MaxNodes = Int(row[4]); c.Seconds = Int(row[5]);
                            break;
                        case "stop":
                            Expect(5);
                            string stop = Id(row[1]);
                            c.Stops.Add(stop, new Stop { Id = stop, Rank = Int(row[2]), Open = Int(row[3]), Close = Int(row[4]) });
                            c.Sites.Add(stop, new Site { Id = stop, Zone = stop });
                            break;
                        case "site":
                            Expect(3);
                            c.Sites.Add(Id(row[1]), new Site { Id = row[1], Zone = Id(row[2]) });
                            break;
                        case "speed":
                            Expect(3);
                            speeds.Add(Kind(row[1]), Measure(row[2]));
                            break;
                        case "link":
                            Expect(5);
                            links.Add((Kind(row[1]), Id(row[2]), Id(row[3]), Measure(row[4])));
                            break;
                        case "vehicle":
                            Expect(14);
                            c.Fleet.Add(Id(row[1]), new Vehicle { Id = row[1], Mode = Kind(row[2]), Home = Id(row[3]),
                                Capacity = Int(row[4]), Duty = Int(row[5]), StartMin = Int(row[6]), StartMax = Int(row[7]),
                                EndMin = Int(row[8]), EndMax = Int(row[9]), Travel = Num(row[10]), Handling = Num(row[11]),
                                Wait = Num(row[12]), Pass = Num(row[13]) });
                            break;
                        case "order":
                            Expect(13);
                            c.Orders.Add(Id(row[1]), new Order { Id = row[1],
                                Collection = row[2] == "regular_pickup",
                                Regular = row[2] == "regular" || row[2] == "regular_pickup" ? true :
                                    row[2] == "instant" ? false :
                                    throw new FormatException("Expected regular, regular_pickup or instant."),
                                From = Id(row[3]), To = Id(row[4]), Release = Int(row[5]),
                                PickMin = Int(row[6]), PickMax = Int(row[7]), DropMin = Int(row[8]), DropMax = Int(row[9]),
                                Travel = Num(row[10]), Handling = Num(row[11]), Penalty = Num(row[12], true) });
                            break;
                        default: throw new FormatException("Unknown record " + row[0]);
                    }
                }
                catch (Exception ex) when (ex is FormatException || ex is ArgumentException || ex is OverflowException)
                {
                    throw new InvalidDataException("Case line " + number + ". " + ex.Message, ex);
                }
            }

            void Need(bool condition, string description)
            {
                if (!condition) throw new InvalidDataException(description);
            }
            bool Window(int a, int b) => 0 <= a && a <= b && b <= c.Horizon;
            Need(c.Depot != null && c.Horizon > 0 && c.Horizon < int.MaxValue / 4 &&
                c.Transfer > 0 && c.Transfer % 2 == 0 && c.Transfer <= c.Horizon &&
                c.Handling > 0 && c.Handling <= c.Horizon && c.Pre > 0 && c.Period > 0 &&
                c.Period <= c.Horizon && c.Delay >= 0 && c.Delay < c.Period && c.EtaK + c.EtaR > 0,
                "Invalid case, horizon, duty grid, objective or epoch timing.");
            Need(c.MaxPaths > 0 && c.MaxStates > 0 && c.MaxRounds > 0 && c.MaxNodes > 0 && c.Seconds > 0,
                "Explicit positive search limits are required.");
            Need(c.Stops.Count > 0 && !c.Sites.ContainsKey(c.Depot), "Invalid terminals or depot.");
            foreach (var s in c.Stops.Values) Need(s.Rank > 0 && Window(s.Open, s.Close), "Invalid stop " + s.Id);
            foreach (var s in c.Sites.Values) Need(c.Stops.ContainsKey(s.Zone), "Unknown zone for " + s.Id);
            c.Sites.Add(c.Depot, new Site { Id = c.Depot, Zone = c.Depot });
            Need(c.Fleet.Count > 0 && c.Orders.Count > 0, "Missing vehicles or orders.");
            foreach (var v in c.Fleet.Values)
            {
                Need(!c.Orders.ContainsKey(v.Id) && v.Capacity > 0 && v.Duty >= 0 &&
                    Window(v.StartMin, v.StartMax) && Window(v.EndMin, v.EndMax) && v.StartMin <= v.EndMax &&
                    (v.Mode == Mode.LT ? v.Home == c.Depot : c.Stops.ContainsKey(v.Home)) &&
                    speeds.ContainsKey(v.Mode), "Invalid vehicle, speed or home for " + v.Id);
            }
            foreach (var link in links)
            {
                Need(c.Sites.ContainsKey(link.A) && c.Sites.ContainsKey(link.B) && link.A != link.B &&
                    speeds.ContainsKey(link.Mode), "Invalid travel link or speed.");
                c.Times.Add((link.Mode, link.A, link.B), TravelMinutes(link.Distance, speeds[link.Mode]));
            }
            foreach (var o in c.Orders.Values)
            {
                Need(c.Sites.ContainsKey(o.From) && c.Sites.ContainsKey(o.To) &&
                    (o.Collection ? o.From != c.Depot && !c.Stops.ContainsKey(o.From) &&
                        (o.To == c.Depot || o.To == c.Sites[o.From].Zone)
                        : o.To != c.Depot && o.Regular == (o.From == c.Depot)) &&
                    Window(o.PickMin, o.PickMax) &&
                    Window(o.DropMin, o.DropMax) && o.PickMin <= o.DropMax &&
                    (o.Regular ? o.Release <= -c.Pre : o.Release > -c.Pre && o.Release < c.Horizon),
                    "Invalid pickup, delivery, release or zone for " + o.Id);
                string origin = c.Sites[o.From].Zone, destination = c.Sites[o.To].Zone;
                int index = 0;
                void Add(Mode mode, string from, string to, string home)
                {
                    var leg = new Leg { Key = o.Id + "/" + index, Order = o.Id, Index = index++,
                        Mode = mode, Home = home, From = from, To = to };
                    c.Segments.Add(leg.Key, leg);
                }
                if (o.Collection)
                {
                    // The declared endpoint determines the completion event.
                    // No implicit storage or next-day movement is inferred.
                    Add(Mode.ADR, o.From, origin, origin);
                    if (o.To == c.Depot) Add(Mode.LT, origin, c.Depot, c.Depot);
                }
                else if (!o.Regular && origin == destination) Add(Mode.ADR, o.From, o.To, origin);
                else
                {
                    if (!o.Regular) Add(Mode.ADR, o.From, origin, origin);
                    Add(Mode.LT, origin, destination, c.Depot);
                    Add(Mode.ADR, destination, o.To, destination);
                }
            }
            return c;
        }
    }
}
