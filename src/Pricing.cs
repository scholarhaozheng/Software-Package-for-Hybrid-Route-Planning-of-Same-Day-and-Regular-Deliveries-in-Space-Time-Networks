using System;
using System.Collections.Generic;
using System.Linq;

namespace LtAdr
{
    // Values from a single optimal operational P3. Nothing here is a handle
    // into the model, which is disposed before the next search starts.
    internal sealed class Pricing
    {
        internal readonly Dictionary<string, double> Choice = new Dictionary<string, double>();
        internal readonly Dictionary<(string Kind, string Id), double> Service =
            new Dictionary<(string, string), double>();
        internal readonly Dictionary<(string Unit, string Resource), (double Gamma, double Alpha)> Products =
            new Dictionary<(string, string), (double, double)>();

        internal static double Finite(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new InvalidOperationException("Nonfinite pricing value.");
            return value;
        }

        // A service event absent from this pool has no row yet. Extend its
        // price by zero here and reprice on the expanded matrix in the probe.
        private double Event(string kind, string id) =>
            Service.TryGetValue((kind, id), out double pi) ? Finite(pi) : 0;

        internal Func<Edge, double> EdgeCost(Case data, Layer layer, bool printed = false)
        {
            bool vehicle = layer.IsVehicle;
            if (vehicle && printed)
                throw new ArgumentException("Equation (32) needs the vehicle column's own rows.");
            double weight = vehicle ? data.EtaK : data.EtaR;
            double choice = Finite(Choice[layer.Id]);
            // A served package occupies each of its legs once, including a leg
            // that has no movement. Count these incidences on the source arc.
            double legs = vehicle || printed ? 0 : Finite(data.Legs(layer.Id).Sum(l => Event("leg", l.Key)));
            return edge => {
                if (edge.Owner != layer.Id) throw new InvalidOperationException("Foreign pricing arc.");
                double cost = Finite(weight * edge.Cost);
                if (edge.From == "S")
                {
                    if (!printed || !edge.Idle) cost -= choice;
                    if (!edge.Idle) cost += legs;
                }
                if (!vehicle && DirectModel.IsCarried(edge) &&
                    Products.TryGetValue((edge.Leg, edge.Resource), out var product))
                    cost += product.Alpha - product.Gamma;
                if (!printed)
                {
                    // The service equalities are vehicle use minus package use.
                    // Both events can occur on one package handover arc.
                    double sign = vehicle ? -1 : 1;
                    if (vehicle && edge.Mark != null) cost -= Event("leg", edge.Mark);
                    if (edge.Send != null) cost += sign * Event("send", edge.Send);
                    if (edge.Receive != null) cost += sign * Event("receive", edge.Receive);
                    if (edge.HandlingMember)
                        cost += sign * Event("handling", edge.Resource);
                }
                // A new vehicle route has no beta, alpha or capacity rows in
                // this LP. Its shared-row score only guides a candidate search.
                return Finite(cost);
            };
        }
    }
}
