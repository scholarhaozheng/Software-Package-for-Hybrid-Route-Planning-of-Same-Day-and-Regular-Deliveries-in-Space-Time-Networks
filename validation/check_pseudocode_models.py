"""Small mathematical counterexamples for the pseudocode contracts.

Run with Python 3; no solver or third-party packages are needed. This evaluates
finite carrier-flow models and independent physical expectations. It does not
execute the .pseudo files, validate the research C#, or reproduce paper results.
"""

from collections import Counter
from dataclasses import dataclass
from fractions import Fraction
from itertools import product
import math
import random
import unittest


@dataclass(frozen=True)
class Edge:
    tail: str
    head: str
    arc: str
    required: tuple = ()
    occupied: tuple = ()


def rows_hold(edges, flow, package_use, vehicle_use, capacity, size=1):
    """Evaluate unit flow, projection, activation and capacity with exact values."""
    if len(edges) != len(flow) or any(value < 0 for value in flow):
        return False
    balance, projection, load = Counter(), Counter(), Counter()
    for edge, value in zip(edges, flow):
        balance[edge.tail] += value
        balance[edge.head] -= value
        projection[edge.arc] += value
        if any(value > vehicle_use.get(action, 0) for action in edge.required):
            return False
        for action in edge.occupied:
            load[action] += size * value
    vertices = set(balance) | {"source", "sink"}
    if any(balance[v] != (1 if v == "source" else -1 if v == "sink" else 0)
           for v in vertices):
        return False
    if any(projection[a] != package_use.get(a, 0)
           for a in set(projection) | set(package_use)):
        return False
    return all(load[m] <= capacity[m] * vehicle_use.get(m, 0) for m in load)


def feasible_flows(edges, package_use, vehicle_use, capacity, size=1):
    return [flow for flow in product((0, 1), repeat=len(edges))
            if rows_hold(edges, flow, package_use, vehicle_use, capacity, size)]


def joint_rows_hold(commodities, vehicle_use, capacity):
    load = Counter()
    for edges, flow, package_use, load_units in commodities:
        if not rows_hold(edges, flow, package_use, vehicle_use, capacity, load_units):
            return False
        for edge, value in zip(edges, flow):
            for action in edge.occupied:
                load[action] += load_units * value
    return all(load[m] <= capacity[m] * vehicle_use.get(m, 0) for m in load)


def check_graph_occupancy(edges):
    adjacency = {}
    for edge in edges:
        adjacency.setdefault(edge.tail, []).append(edge)

    def visit(vertex, visited, occupied):
        if vertex in visited:
            raise ValueError("cycle")
        for edge in adjacency.get(vertex, ()):
            counts = occupied + Counter(edge.occupied)
            if any(count > 1 for count in counts.values()):
                raise ValueError("repeated occupancy resource")
            visit(edge.head, visited | {vertex}, counts)

    visit("source", set(), Counter())


DIRECT = (
    Edge("source", "sink", "served", ("truck_move",), ("truck_move",)),
    Edge("source", "sink", "unserved"),
)


def transfer_fixture(allow_transfer=True, second_terminal="terminal:T:1"):
    edges = [Edge("source", "T:on_truck", "leg_1", ("truck_leg",), ("truck_leg",))]
    if allow_transfer:
        edges.append(Edge("T:on_truck", "terminal:T:1", "handover_I",
                          ("truck_unload",), ("truck_unload",)))
        edges.append(Edge(second_terminal, "T:on_robot", "handover_II",
                          ("robot_load",), ("robot_load",)))
    edges.append(Edge("T:on_robot", "sink", "leg_2", ("robot_leg",), ("robot_leg",)))
    edges.append(Edge("source", "sink", "unserved"))
    return tuple(edges)


@dataclass(frozen=True)
class Service:
    order: str
    action: str
    carrier: str
    start: int
    end: int
    next_carrier: str = ""
    site: str = ""


def replay_service(events, onboard=None, permitted_handover_sites=()):
    """Independent event oracle for pickup, carrier continuity and delivery."""
    aboard = dict(onboard or {})
    picked, delivered = set(aboard), set()
    last_event_end = {}
    for event in events:
        if event.end < event.start or event.start < last_event_end.get(event.order, -math.inf):
            raise ValueError("nonchronological service")
        if event.action == "pickup":
            if event.order in picked:
                raise ValueError("repeated pickup")
            picked.add(event.order)
            aboard[event.order] = event.carrier
        elif event.action in {"handover", "delivery"}:
            if aboard.get(event.order) != event.carrier:
                raise ValueError("carrier discontinuity")
            if event.action == "delivery":
                delivered.add(event.order)
                del aboard[event.order]
            else:
                if event.site not in permitted_handover_sites or not event.next_carrier:
                    raise ValueError("unauthorized handover")
                aboard[event.order] = event.next_carrier
        else:
            raise ValueError("unknown service event")
        last_event_end[event.order] = event.end
    return aboard, delivered


class CarrierModels(unittest.TestCase):
    def test_ghost_service_changes_the_optimum(self):
        old_choices, physical_choices, completed_choices = [], [], []
        for operate, served in product((0, 1), repeat=2):
            cost = 10 * operate + (1 if served else 100)
            # Old product w = (d*x_vehicle)*packageUse and w <= C*B*x_vehicle.
            # With an unused route, both d and B vanish, including when served=1.
            w = operate * served
            if w <= operate:
                old_choices.append(cost)
            # Independent physical oracle: service requires the truck to operate.
            if not served or operate:
                physical_choices.append(cost)
            package = {"served": served, "unserved": 1 - served}
            if feasible_flows(DIRECT, package, {"truck_move": operate}, {"truck_move": 1}):
                completed_choices.append(cost)
        self.assertEqual(min(old_choices), 1)
        self.assertEqual(min(physical_choices), 11)
        self.assertEqual(sorted(completed_choices), sorted(physical_choices))

    def test_served_arc_cannot_disappear_from_projection(self):
        self.assertFalse(rows_hold(DIRECT, (0, 1), {"served": 1},
                                   {"truck_move": 1}, {"truck_move": 1}))

    def test_unserved_choice_needs_no_vehicle(self):
        self.assertEqual(feasible_flows(DIRECT, {"unserved": 1}, {}, {"truck_move": 1}),
                         [(0, 1)])

    def test_legal_segmented_transfer(self):
        vehicle = dict.fromkeys(("truck_leg", "truck_unload", "robot_load", "robot_leg"), 1)
        package = dict.fromkeys(("leg_1", "handover_I", "handover_II", "leg_2"), 1)
        self.assertEqual(feasible_flows(transfer_fixture(), package, vehicle, vehicle),
                         [(1, 1, 1, 1, 0)])
        # Neither carrier needs to traverse the other carrier's travel segment.
        self.assertNotIn("robot_leg", transfer_fixture()[0].required)
        self.assertNotIn("truck_leg", transfer_fixture()[3].required)

    def test_missing_transfer_or_either_handling_action_is_rejected(self):
        vehicle = dict.fromkeys(("truck_leg", "truck_unload", "robot_load", "robot_leg"), 1)
        package = dict.fromkeys(("leg_1", "handover_I", "handover_II", "leg_2"), 1)
        self.assertFalse(feasible_flows(transfer_fixture(False), package, vehicle, vehicle))
        for action in ("truck_unload", "robot_load"):
            with self.subTest(action=action):
                unavailable = dict(vehicle, **{action: 0})
                self.assertFalse(feasible_flows(transfer_fixture(), package, unavailable, vehicle))

    def test_transfer_site_and_midpoint_must_both_match(self):
        vehicle = dict.fromkeys(("truck_leg", "truck_unload", "robot_load", "robot_leg"), 1)
        package = dict.fromkeys(("leg_1", "handover_I", "handover_II", "leg_2"), 1)
        for mismatched in ("terminal:other:1", "terminal:T:2"):
            with self.subTest(state=mismatched):
                self.assertFalse(feasible_flows(transfer_fixture(second_terminal=mismatched),
                                                package, vehicle, vehicle))

    def test_a_package_cannot_occupy_the_same_resource_twice(self):
        check_graph_occupancy(transfer_fixture())
        malformed = (Edge("source", "middle", "a", ("m",), ("m",)),
                     Edge("middle", "sink", "b", ("m",), ("m",)))
        # Capacity=2 alone would accept the two charges; graph validation must fail.
        self.assertTrue(rows_hold(malformed, (1, 1), {"a": 1, "b": 1}, {"m": 1}, {"m": 2}))
        with self.assertRaisesRegex(ValueError, "repeated occupancy"):
            check_graph_occupancy(malformed)

    def test_equal_places_do_not_allow_teleporting_between_carriers(self):
        edges = (Edge("source", "T:on_truck", "leg_1", ("truck_leg",), ("truck_leg",)),
                 Edge("T:on_robot", "sink", "leg_2", ("robot_leg",), ("robot_leg",)))
        vehicle = {"truck_leg": 1, "robot_leg": 1}
        self.assertFalse(feasible_flows(edges, {"leg_1": 1, "leg_2": 1}, vehicle, vehicle))

    def test_reserved_load_and_shared_capacity_boundary(self):
        self.assertTrue(feasible_flows(DIRECT, {"served": 1}, {"truck_move": 1},
                                       {"truck_move": 2}, size=2))
        self.assertFalse(feasible_flows(DIRECT, {"served": 1}, {"truck_move": 1},
                                        {"truck_move": 1}, size=2))
        # Two individually feasible unit orders compete for one capacity resource.
        for capacity in (1, 2):
            feasible = []
            for served_a, served_b in product((0, 1), repeat=2):
                commodities = [(DIRECT, (s, 1-s), {"served": s, "unserved": 1-s}, 1)
                               for s in (served_a, served_b)]
                if joint_rows_hold(commodities, {"truck_move": 1}, {"truck_move": capacity}):
                    feasible.append((served_a, served_b))
            self.assertEqual((1, 1) in feasible, capacity == 2)

    def test_source_sharing_switch_reserves_each_carriers_own_capacity(self):
        for capacity in (1, 2, 4):
            exclusive_load = (1-0)*(capacity-1)+1
            shared_load = (1-1)*(capacity-1)+1
            exclusive = (DIRECT, (1, 0), {"served": 1}, exclusive_load)
            shared = (DIRECT, (1, 0), {"served": 1}, shared_load)
            self.assertTrue(joint_rows_hold([exclusive], {"truck_move": 1}, {"truck_move": capacity}))
            self.assertFalse(joint_rows_hold([exclusive, shared], {"truck_move": 1},
                                            {"truck_move": capacity}))

    def test_route_integrality_does_not_imply_carrier_integrality(self):
        edges = (Edge("source", "sink", "served", ("v1",), ("v1",)),
                 Edge("source", "sink", "served", ("v2",), ("v2",)))
        flow = (Fraction(1, 2), Fraction(1, 2))
        self.assertTrue(rows_hold(edges, flow, {"served": 1}, {"v1": 1, "v2": 1},
                                  {"v1": 1, "v2": 1}))
        self.assertFalse(all(value in (0, 1) for value in flow))
        self.assertEqual(len(feasible_flows(edges, {"served": 1}, {"v1": 1, "v2": 1},
                                           {"v1": 1, "v2": 1})), 2)


class PricingCoefficients(unittest.TestCase):
    def test_capacity_dual_sign(self):
        # Raw Pi=-2 for load - 3*x <= 0. The coefficient in A is -3.
        self.assertEqual(0 - (-3) * (-2), -6)
        self.assertNotEqual(0 - 3 * (-2), -6)

    def test_pricing_matches_direct_sparse_columns(self):
        rng = random.Random(20261212)
        for _ in range(100):
            cap = rng.randint(1, 5)
            b = [rng.randint(0, 1) for _ in range(3)]
            mu = [[-rng.randint(0, 8) for _ in range(2)] for _ in range(3)]
            nu = [-rng.randint(0, 8) for _ in range(3)]
            epsilon, cost = rng.randint(-8, 8), rng.randint(0, 20)
            coefficients, pi = [1], [epsilon]
            for m in range(3):
                coefficients.extend([-b[m], -b[m], -cap*b[m]])
                pi.extend([*mu[m], nu[m]])
            direct = cost - sum(a * p for a, p in zip(coefficients, pi))
            pricing = cost - epsilon + sum(b[m] * (sum(mu[m]) + cap*nu[m])
                                           for m in range(3))
            self.assertEqual(direct, pricing)
            package_b = [rng.randint(0, 1) for _ in range(3)]
            projection_pi = [rng.randint(-8, 8) for _ in range(3)]
            tau = rng.randint(-8, 8)
            column = [1, *[-value for value in package_b]]
            duals = [tau, *projection_pi]
            self.assertEqual(cost - sum(a*p for a, p in zip(column, duals)),
                             cost - tau + sum(a*p for a, p in zip(package_b, projection_pi)))

    def test_redundant_upper_bound_can_make_an_existing_column_negative(self):
        # min 0*x; x=1, x<=1, x>=0. Valid duals: equality=1, upper=-1.
        # Full reduced cost is 0, while pricing that omits the bound sees -1.
        self.assertEqual(0 - 1 - (-1), 0)
        self.assertEqual(1 + (-1), 0)  # dual objective equals primal objective
        self.assertEqual(0 - 1, -1)


class DynamicBoundaries(unittest.TestCase):
    def test_residual_requires_assembly_before_full_source_check(self):
        prefix = [("D", "A", 0, 3, 5)]
        suffix = [("A", "B", 3, 5, 7), ("B", "D", 5, 6, 2)]
        self.assertNotEqual(suffix[0][0], "D")
        self.assertEqual((prefix[-1][1], prefix[-1][3]), (suffix[0][0], suffix[0][2]))
        complete = prefix + suffix
        self.assertEqual((complete[0][0], complete[-1][1]), ("D", "D"))
        self.assertEqual(sum(a[4] for a in complete), 14)
        self.assertEqual(5 + sum(a[4] for a in suffix), 14)
        self.assertNotEqual(5 + sum(a[4] for a in complete), 14)

    def test_in_progress_delivery_is_fixed_but_not_yet_completed(self):
        events = [Service("r1", "pickup", "truck", 0, 1),
                  Service("r1", "delivery", "truck", 2, 4)]
        for implementation, expected_now, expected_fixed in (
                (2, set(), set()), (3, set(), {"r1"}), (4, {"r1"}, {"r1"})):
            with self.subTest(implementation=implementation):
                completed_events = [e for e in events if e.end <= implementation]
                fixed_events = [e for e in events if e.start < implementation]
                _, completed_now = replay_service(completed_events)
                _, completed_at_boundary = replay_service(fixed_events)
                self.assertEqual(completed_now, expected_now)
                self.assertEqual(completed_at_boundary, expected_fixed)
                remaining = {"r1"} - completed_at_boundary
                self.assertEqual("r1" in remaining, not bool(expected_fixed))

    def test_residual_cannot_repick_an_onboard_order_or_change_carrier(self):
        onboard = {"r1": "truck"}
        valid = [Service("r1", "delivery", "truck", 4, 5)]
        self.assertEqual(replay_service(valid, onboard), ({}, {"r1"}))
        for invalid in ([Service("r1", "pickup", "truck", 4, 5)],
                        [Service("r1", "delivery", "robot", 4, 5)]):
            with self.assertRaises(ValueError):
                replay_service(invalid, onboard)
        transfer = [Service("r1", "handover", "truck", 4, 5, "robot", "T"),
                    Service("r1", "delivery", "robot", 6, 7)]
        with self.assertRaises(ValueError):
            replay_service(transfer, onboard)
        self.assertEqual(replay_service(transfer, onboard, {"T"}), ({}, {"r1"}))

    def test_expired_optional_penalty_is_not_committed_physical_cost(self):
        physical_prefix, old_optional_penalty, residual_objective = 5, 100, 9
        self.assertEqual(physical_prefix + residual_objective, 14)
        self.assertNotEqual(physical_prefix + old_optional_penalty + residual_objective, 14)

    def test_nonfinite_accumulated_cost_must_be_rejected(self):
        costs = [1e308, 1e308]
        self.assertTrue(all(math.isfinite(cost) for cost in costs))
        self.assertFalse(math.isfinite(sum(costs)))


if __name__ == "__main__":
    unittest.main(verbosity=2)
