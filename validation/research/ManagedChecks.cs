using System;
using System.Collections.Generic;
using System.Linq;
using Gurobi;
using OptimizationIntegrationSystem.zhenghao;
using OptimizationIntegrationSystem.zhenghao.ClassName;
using ResearchProgram = OptimizationIntegrationSystem.zhenghao.Program;
using ArcLayers = System.Collections.Generic.Dictionary<OptimizationIntegrationSystem.zhenghao.IndividualType, System.Collections.Generic.Dictionary<OptimizationIntegrationSystem.zhenghao.IndividualID, System.Collections.Generic.Dictionary<OptimizationIntegrationSystem.zhenghao.ArcType, System.Collections.Generic.Dictionary<OptimizationIntegrationSystem.zhenghao.ArcID, System.Collections.Generic.Dictionary<OptimizationIntegrationSystem.zhenghao.ArcTime, OptimizationIntegrationSystem.zhenghao.Arc>>>>>;
using OwnerDuals = System.Collections.Generic.Dictionary<OptimizationIntegrationSystem.zhenghao.IndividualType, System.Collections.Generic.Dictionary<OptimizationIntegrationSystem.zhenghao.IndividualID, System.Collections.Generic.Dictionary<OptimizationIntegrationSystem.zhenghao.ClassName.SpaceTimeVertices, System.Collections.Generic.Dictionary<OptimizationIntegrationSystem.zhenghao.RouteID, double>>>>;
using RowDuals = System.Collections.Generic.Dictionary<OptimizationIntegrationSystem.zhenghao.MasterConstrType, System.Collections.Generic.Dictionary<OptimizationIntegrationSystem.zhenghao.IndividualType, System.Collections.Generic.Dictionary<OptimizationIntegrationSystem.zhenghao.IndividualID, System.Collections.Generic.Dictionary<OptimizationIntegrationSystem.zhenghao.ClassName.SpaceTimeVertices, System.Collections.Generic.Dictionary<OptimizationIntegrationSystem.zhenghao.RouteID, double>>>>>;

namespace ResearchValidation
{
    internal static class ManagedChecks
    {
        internal static List<CheckResult> Run()
        {
            var results = new List<CheckResult>();
            Check(results, "integral_weight_tolerance", () => {
                foreach (double value in new[] { 0.0, 1.0, 0.999999, 0.9999995, -0.0000005, 1.0000005 })
                    Require(GeneratingMasterProblem.IsIntegralWeight(value));
                foreach (double value in new[] { 0.5, 0.999998, 2.0, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
                    Require(!GeneratingMasterProblem.IsIntegralWeight(value));
            });
            Check(results, "binary_service_tolerance", () => {
                Equal(ResearchProgram.BinaryServiceValue(0.999999, "test"), 1);
                Equal(ResearchProgram.BinaryServiceValue(-0.000001, "test"), 0);
                foreach (double value in new[] { 0.5, -1.0, 2.0, double.NaN, double.PositiveInfinity })
                    Throws<InvalidOperationException>(() => ResearchProgram.BinaryServiceValue(value, "test"));
            });
            Check(results, "incumbent_guards_without_model", () => {
                Require(!ResearchProgram.HasIncumbent(null));
                Require(!ResearchProgram.CanActivateDynamicModel(null));
                Throws<InvalidOperationException>(() => ResearchProgram.RequireIncumbent(null, "test"));
            });
            Check(results, "fragment_cost_does_not_subtract_prior_service", () => {
                Equal(ResearchProgram.RemoveUnservedPenalty(7, 0), 7);
                Equal(ResearchProgram.RemoveUnservedPenalty(7 + 2 * 99999, 2), 7);
            });
            Check(results, "fragment_cost_rejects_invalid_values", () => {
                Throws<InvalidOperationException>(() => ResearchProgram.RemoveUnservedPenalty(7, -1));
                Throws<InvalidOperationException>(() => ResearchProgram.RemoveUnservedPenalty(double.NaN, 0));
                Throws<InvalidOperationException>(() => ResearchProgram.RemoveUnservedPenalty(7, double.PositiveInfinity));
            });
            Check(results, "arrivals_scan_all_unsorted_orders", () => {
                IndividualID future = new IndividualID("future") { subTime = 10 };
                IndividualID early = new IndividualID("early") { subTime = 2 };
                IndividualID boundary = new IndividualID("boundary") { subTime = 5 };
                var arrivals = new Dictionary<IndividualID, List<PointTW>> {
                    { future, new List<PointTW>() }, { early, new List<PointTW>() }, { boundary, new List<PointTW>() }
                };
                var active = new Dictionary<IndividualID, List<PointTW>>();
                var selected = ResearchProgram.SelectArrivedOrders(arrivals, active, 5);
                Require(selected.Count == 2 && selected.ContainsKey(early) && selected.ContainsKey(boundary));
                Require(!selected.ContainsKey(future) && active.Count == 0 && arrivals.Count == 3);
            });
            Check(results, "arrivals_preserve_existing_order_data", () => {
                IndividualID owner = new IndividualID("existing") { subTime = 0 };
                var original = new List<PointTW>();
                var active = new Dictionary<IndividualID, List<PointTW>> { { owner, original } };
                var arrivals = new Dictionary<IndividualID, List<PointTW>> { { owner, new List<PointTW>() } };
                var selected = ResearchProgram.SelectArrivedOrders(arrivals, active, 5);
                Require(selected.Count == 1 && ReferenceEquals(selected[owner], original));
            });
            Check(results, "order_preferences_reject_missing_or_invalid_flags", () => {
                IndividualID owner = "pasUp1";
                var transfer = new Dictionary<IndividualID, int> { { owner, 1 } };
                var sharing = new Dictionary<IndividualID, int>();
                Throws<ArgumentException>(() => ResearchProgram.ValidateOrderPreferences(new[] { owner }, transfer, sharing));
                sharing.Add(owner, 2);
                Throws<ArgumentException>(() => ResearchProgram.ValidateOrderPreferences(new[] { owner }, transfer, sharing));
                sharing[owner] = 0;
                transfer[owner] = -1;
                Throws<ArgumentException>(() => ResearchProgram.ValidateOrderPreferences(new[] { owner }, transfer, sharing));
                Throws<ArgumentException>(() => ResearchProgram.ValidateOrderPreferences(new[] { owner }, null, sharing));
            });
            Check(results, "order_preferences_accept_complete_new_order", () => {
                IndividualID existing = "pasUp1";
                IndividualID arrived = new IndividualID("pasUp2") { subTime = 5 };
                var transfer = new Dictionary<IndividualID, int> { { existing, 0 }, { arrived, 1 } };
                var sharing = new Dictionary<IndividualID, int> { { existing, 1 }, { arrived, 0 } };
                ResearchProgram.ValidateOrderPreferences(new[] { existing, arrived }, transfer, sharing);
                Require(transfer.Count == 2 && sharing.Count == 2 && transfer[arrived] == 1 && sharing[arrived] == 0);
            });
            Check(results, "equal_cost_columns_keep_distinct_identity", () => {
                var pool = new Dictionary<IndividualType, Dictionary<RouteID, double>> {
                    { "veh", new Dictionary<RouteID, double> { { "route1", 10 }, { "route2", 10 } } }
                };
                var keys = ResearchProgram.ColumnPoolKeys(pool);
                Require(keys.Count == 2 && keys.Contains("veh:route1") && keys.Contains("veh:route2"));
            });
            Check(results, "exploration_limit_validation", () => {
                const string key = "HYBRID_ROUTE_VALIDATION_LIMIT";
                string previous = Environment.GetEnvironmentVariable(key);
                try {
                    Environment.SetEnvironmentVariable(key, null);
                    Equal(ResearchProgram.ReadExplorationLimit(key, 17), 17);
                    Environment.SetEnvironmentVariable(key, "23");
                    Equal(ResearchProgram.ReadExplorationLimit(key, 17), 23);
                    foreach (string value in new[] { "0", "-1", "invalid" }) {
                        Environment.SetEnvironmentVariable(key, value);
                        Throws<ArgumentException>(() => ResearchProgram.ReadExplorationLimit(key, 17));
                    }
                } finally { Environment.SetEnvironmentVariable(key, previous); }
            });
            Check(results, "dynamic_inflight_arc_is_committed", () => {
                Require(DynConstrGenerater.IsCommittedInterval(4, 8, 6));
                Require(DynConstrGenerater.IsCommittedInterval(3, 6, 6));
                Require(DynConstrGenerater.IsCommittedInterval(5, 7, 6));
                Require(!DynConstrGenerater.IsCommittedInterval(6, 8, 6));
                Require(!DynConstrGenerater.IsCommittedInterval(7, 8, 6));
                Throws<ArgumentException>(() => DynConstrGenerater.IsCommittedInterval(8, 4, 6));
            });
            Check(results, "dynamic_arc_matching_uses_full_identity", () => {
                Arc arc = MakeArc("veh", "k1", "travel", "a", 4, 8, 10);
                Arc same = MakeArc("veh", "k1", "travel", "a", 4, 8, 10);
                Arc wrongType = MakeArc("veh", "k1", "dwell", "a", 4, 8, 10);
                Arc wrongCost = MakeArc("veh", "k1", "travel", "a", 4, 8, 11);
                Arc wrongTime = MakeArc("veh", "k1", "travel", "a", 4, 9, 10);
                var chosen = new ArcGRBVar { arc = same };
                var candidates = new[] { new ArcGRBVar { arc = wrongType }, new ArcGRBVar { arc = wrongCost }, new ArcGRBVar { arc = wrongTime }, chosen };
                Require(ReferenceEquals(DynConstrGenerater.FindMatchingArc(candidates, arc), chosen));
                Require(DynConstrGenerater.FindMatchingArc(candidates.Take(3), arc) == null);
                Throws<InvalidOperationException>(() => DynConstrGenerater.FindMatchingArc(new[] { chosen, chosen }, arc));
            });
            Check(results, "dynamic_unused_vehicle_connector_stays_available", () => {
                Arc unused = MakeArc("veh", "veh1", "end", "unused", 0, 0, 0, "vehOut1", "VD", "M", "VD");
                unused.individualID.IDIndex = 1;
                unused.individualID.individualType = "veh";
                unused.individualID.UpOrDown = "none";
                IndividualID origin = unused.SpaceTimeVertex1.spaceVertex.individualID;
                origin.IDIndex = 1;
                origin.individualType = "veh";
                origin.UpOrDown = "none";
                origin.OutOrBack = "Out";
                Require(DynConstrGenerater.IsUnusedVehicleEnd(unused));
                Require(!DynConstrGenerater.MustFreezeArc(unused, 6, true));
                origin.IDIndex = 2;
                Require(!DynConstrGenerater.IsUnusedVehicleEnd(unused));
                Require(DynConstrGenerater.MustFreezeArc(unused, 6, true));
                origin.IDIndex = 1;
                origin.OutOrBack = "Back";
                Require(!DynConstrGenerater.IsUnusedVehicleEnd(unused));
            });
            Check(results, "dynamic_bookkeeping_requires_physical_prefix", () => {
                Arc source = MakeArc("pasUp", "p1Up", "start", "s", 6, 6, 0, "O", "Op1Up", "O", "M");
                Require(DynConstrGenerater.IsBookkeepingArc(source));
                Require(!DynConstrGenerater.MustFreezeArc(source, 6, false));
                Require(DynConstrGenerater.MustFreezeArc(source, 6, true));
            });
            Check(results, "dynamic_positive_duration_actions_freeze", () => {
                Arc travel = MakeArc("veh", "k1", "travel", "move", 4, 8, 10);
                Arc handling = MakeArc("pasDown", "p1Down", "start", "handle", 4, 7, 3, "TsO", "node", "TsO", "M");
                Require(!DynConstrGenerater.IsBookkeepingArc(handling));
                Require(DynConstrGenerater.MustFreezeArc(handling, 6, false));
                Require(DynConstrGenerater.MustFreezeArc(travel, 6, false));
            });
            Check(results, "dynamic_constructor_initializes_virtual_points", () => {
                var layers = EmptyLayers();
                new DynConstrGenerater(null, null, 6, null, null, null, null, layers, layers, null, null, 0);
            });
            Check(results, "order_constructor_accepts_reordered_layers", () => {
                var layers = EmptyLayers();
                new OrderManager(null, null, null, 5, 6, null, null, null, null, layers, layers, null, null, 0, 0);
            });
            Check(results, "order_constructor_rejects_missing_layers", () => {
                var layers = EmptyLayers();
                layers.Remove("pasUp");
                Throws<ArgumentException>(() => new OrderManager(null, null, null, 5, 6, null, null, null, null, layers, layers, null, null, 0, 0));
            });
            PricingChecks(results);
            BranchChecks(results);
            PathChecks(results);
            return results;
        }

        private static void PricingChecks(List<CheckResult> results)
        {
            var rows = new RowDuals {
                { "w_b_a_theta_q_0", new OwnerDuals() },
                { "constr_sum_bq_dq_x_dl_w_1_constr", new OwnerDuals() },
                { "w_a_l_theta_l_0", new OwnerDuals() }
            };
            var coverage = new Dictionary<IndividualType, Dictionary<IndividualID, double>> {
                { "pasUp", new Dictionary<IndividualID, double> { { "p1Up", 4 } } },
                { "pasDown", new Dictionary<IndividualID, double> { { "p1Down", 6 } } }
            };
            Arc first = MakeArc("pasUp", "p1Up", "travel", "a", 1, 2, 10);
            Arc second = MakeArc("pasUp", "p1Up", "travel", "b", 2, 3, 10);
            AddDual(rows, "w_b_a_theta_q_0", "pasUp", "p1Up", first.spaceTimeVertices, "v1", 2);
            AddDual(rows, "constr_sum_bq_dq_x_dl_w_1_constr", "pasUp", "p1Up", first.spaceTimeVertices, "v1", 1);
            AddDual(rows, "w_b_a_theta_q_0", "pasUp", "p1Up", second.spaceTimeVertices, "v1", 5);
            AddDual(rows, "constr_sum_bq_dq_x_dl_w_1_constr", "pasUp", "p1Up", second.spaceTimeVertices, "v1", 3);
            AddDual(rows, "w_a_l_theta_l_0", "pasUp", "p1Up", first.spaceTimeVertices, "v1", 1000);
            AddDual(rows, "w_b_a_theta_q_0", "pasUp", "other", first.spaceTimeVertices, "v1", 99);
            Func<Arc, double> coefficient = arc => SubProblemGeneratorPas.PackageArcReducedCost(arc.individualType, arc.individualID, arc, coverage, rows);
            Check(results, "package_duals_are_per_arc_and_owner", () => {
                Equal(coefficient(first), 9);
                Equal(coefficient(second), 8);
            });
            Check(results, "package_expression_keeps_both_arc_coefficients", () => {
                var a = new GRBVar(); var b = new GRBVar();
                var expression = new GRBLinExpr();
                expression.AddTerm(coefficient(first), a);
                expression.AddTerm(coefficient(second), b);
                Require(expression.Size == 2);
                Equal(expression.GetCoeff(0), 9); Equal(expression.GetCoeff(1), 8);
                Require(ReferenceEquals(expression.GetVar(0), a) && ReferenceEquals(expression.GetVar(1), b));
            });
            Check(results, "package_coverage_applies_only_to_service_arc", () => {
                Arc pickup = MakeArc("pasUp", "p1Up", "start", "s", 0, 1, 10, "O", "Op1Up", "O", "M");
                Arc delivery = MakeArc("pasDown", "p1Down", "end", "e", 3, 4, 10, "Dp1Down", "D", "M", "D");
                Equal(coefficient(pickup), 6); Equal(coefficient(delivery), 4);
                Equal(coefficient(MakeArc("pasUp", "p1Up", "travel", "n", 8, 9, 10)), 10);
            });
            Check(results, "package_dual_families_are_independent", () => {
                Arc onlyCombined = MakeArc("pasUp", "p1Up", "travel", "c", 5, 6, 10);
                AddDual(rows, "constr_sum_bq_dq_x_dl_w_1_constr", "pasUp", "p1Up", onlyCombined.spaceTimeVertices, "v1", 3);
                AddDual(rows, "constr_sum_bq_dq_x_dl_w_1_constr", "pasUp", "p1Up", onlyCombined.spaceTimeVertices, "v2", 4);
                Equal(coefficient(onlyCombined), 17);
            });
        }

        private static void BranchChecks(List<CheckResult> results)
        {
            Arc first = MakeArc("veh", "k1", "oper", "first", 1, 2, 10);
            Arc alternative = MakeArc("veh", "k1", "dwell", "alternative", 1, 2, 10);
            Arc unrelated = MakeArc("veh", "k1", "travel", "other", 2, 3, 10);
            var firstVar = new ArcGRBVar { arc = first };
            var alternativeVar = new ArcGRBVar { arc = alternative };
            var variables = new Dictionary<IndividualID, List<ArcGRBVar>> {
                { "k1", new List<ArcGRBVar> { new ArcGRBVar { arc = unrelated }, alternativeVar, firstVar } }
            };
            var domains = new Dictionary<IndividualType, Dictionary<IndividualID, List<SpaceTimeVertices>>> {
                { "veh", new Dictionary<IndividualID, List<SpaceTimeVertices>> { { "k1", new List<SpaceTimeVertices> { first.spaceTimeVertices, unrelated.spaceTimeVertices } } } }
            };
            Func<int, int, string, BB_info> branch = (index, value, owner) => new BB_info {
                BB_indiType = "veh", BB_indiID = owner, BB_type_ID_index = index, BB_zero_or_one = value
            };
            Check(results, "vehicle_branch_uses_pair_domain_not_arc_position", () => {
                var selected = SubProblemGeneratorVeh.ResolveVehicleBranchVariables(variables, domains, branch(0, 1, "k1"));
                Require(selected.Count == 2 && selected.Contains(firstVar) && selected.Contains(alternativeVar));
            });
            Check(results, "vehicle_branch_rejects_invalid_index", () => {
                Throws<ArgumentException>(() => SubProblemGeneratorVeh.ResolveVehicleBranchVariables(variables, domains, branch(2, 1, "k1")));
                Throws<ArgumentException>(() => SubProblemGeneratorVeh.ResolveVehicleBranchVariables(variables, domains, branch(-1, 0, "k1")));
            });
            Check(results, "vehicle_branch_rejects_owner_or_value_mismatch", () => {
                Throws<ArgumentException>(() => SubProblemGeneratorVeh.ResolveVehicleBranchVariables(variables, domains, branch(0, 1, "missing")));
                Throws<ArgumentException>(() => SubProblemGeneratorVeh.ResolveVehicleBranchVariables(variables, domains, branch(0, 2, "k1")));
            });
        }

        private static void PathChecks(List<CheckResult> results)
        {
            Arc source = MakeArc("veh", "k1", "start", "s", 0, 1, 0, "source", "A", "S", "M");
            Arc sink = MakeArc("veh", "k1", "end", "t", 1, 2, 0, "A", "sink", "M", "T");
            Arc outward = MakeArc("veh", "k1", "travel", "ab", 1, 1, 0, "A", "B");
            Arc backward = MakeArc("veh", "k1", "travel", "ba", 1, 1, 0, "B", "A");
            Check(results, "path_accepts_single_source_sink_chain", () => {
                string reason;
                Require(SubProblemGeneratorVeh.IsSingleSelectedPath(new[] { sink, source }, "S", "T", out reason));
            });
            Check(results, "path_rejects_connected_zero_duration_cycle", () => {
                string reason;
                Require(!SubProblemGeneratorVeh.IsSingleSelectedPath(new[] { source, outward, backward, sink }, "S", "T", out reason));
            });
            Check(results, "path_rejects_disconnected_zero_duration_cycle", () => {
                string reason;
                Arc direct = MakeArc("veh", "k1", "travel", "direct", 0, 2, 0, "source", "sink", "S", "T");
                Require(!SubProblemGeneratorVeh.IsSingleSelectedPath(new[] { direct, outward, backward }, "S", "T", out reason));
            });
            Check(results, "path_rejects_branching_and_reverse_time", () => {
                string reason;
                Arc otherSink = MakeArc("veh", "k1", "end", "other", 1, 2, 0, "A", "otherSink", "M", "T");
                Require(!SubProblemGeneratorVeh.IsSingleSelectedPath(new[] { source, sink, otherSink }, "S", "T", out reason));
                Arc reverse = MakeArc("veh", "k1", "travel", "reverse", 2, 1, 0, "source", "sink", "S", "T");
                Require(!SubProblemGeneratorVeh.IsSingleSelectedPath(new[] { reverse }, "S", "T", out reason));
            });
            Check(results, "path_accepts_acyclic_same_time_transition", () => {
                string reason;
                Arc final = MakeArc("veh", "k1", "end", "t2", 1, 2, 0, "B", "sink", "M", "T");
                Require(SubProblemGeneratorVeh.IsSingleSelectedPath(new[] { source, outward, final }, "S", "T", out reason));
            });
        }

        private static ArcLayers EmptyLayers()
        {
            var layers = new ArcLayers();
            foreach (string name in new[] { "veh", "pasDown", "pasUp" })
                layers.Add(name, new Dictionary<IndividualID, Dictionary<ArcType, Dictionary<ArcID, Dictionary<ArcTime, Arc>>>>());
            return layers;
        }

        private static Arc MakeArc(string type, string owner, string arcType, string name, int departure, int arrival, double cost,
            string from = "i", string to = "j", string fromType = "M", string toType = "M")
        {
            var p = new Point { individualID = from, pointType = fromType };
            var q = new Point { individualID = to, pointType = toType };
            var s = new SpaceTimeVertex(p, departure); var t = new SpaceTimeVertex(q, arrival);
            return new Arc(type, owner, arcType, name, new List<Point> { p, q }, new List<int> { departure, arrival }, cost,
                s, t, departure + "_" + arrival, new SpaceTimeVertices(s, t)) { arcVarName = name };
        }

        private static void AddDual(RowDuals rows, string family, string type, string owner, SpaceTimeVertices pair, string route, double value)
        {
            var values = rows[family];
            if (!values.ContainsKey(type)) values.Add(type, new Dictionary<IndividualID, Dictionary<SpaceTimeVertices, Dictionary<RouteID, double>>>());
            if (!values[type].ContainsKey(owner)) values[type].Add(owner, new Dictionary<SpaceTimeVertices, Dictionary<RouteID, double>>());
            if (!values[type][owner].ContainsKey(pair)) values[type][owner].Add(pair, new Dictionary<RouteID, double>());
            values[type][owner][pair].Add(route, value);
        }

        private static void Check(List<CheckResult> results, string name, Action test)
        {
            try { test(); results.Add(new CheckResult { Name = name, Passed = true, Detail = "" }); }
            catch (Exception ex) { results.Add(new CheckResult { Name = name, Passed = false, Detail = ex.GetType().Name + ": " + ex.Message }); }
        }

        private static void Require(bool condition)
        {
            if (!condition) throw new InvalidOperationException("Assertion failed.");
        }

        private static void Equal(double actual, double expected)
        {
            if (double.IsNaN(actual) || Math.Abs(actual - expected) > 1e-8)
                throw new InvalidOperationException("Expected " + expected + "; received " + actual + ".");
        }

        private static void Throws<T>(Action action) where T : Exception
        {
            try { action(); } catch (T) { return; }
            throw new InvalidOperationException("Expected " + typeof(T).Name + ".");
        }
    }
}
