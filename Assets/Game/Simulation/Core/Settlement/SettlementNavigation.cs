using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Game.Simulation.Core
{
    internal sealed class SettlementNavigation
    {
        internal sealed class Resident
        {
            internal SurfacePose Pose;
            internal int Home;
            internal int LastSurface = -1;
            internal int FailedSteps;
            internal long RetryAt;
            internal int AvoidPortal = -1;
            internal readonly Queue<int> SeenOrder = new Queue<int>();
            internal readonly HashSet<int> Known = new HashSet<int>();
            internal readonly HashSet<int> Visited = new HashSet<int>();
        }

        internal const int KnowledgeCapacity = 128;
        private const float Separation = 0.49f;
        private readonly Dictionary<(WorldEntityKind, int), SurfacePose> anchors =
            new Dictionary<(WorldEntityKind, int), SurfacePose>();
        private readonly Dictionary<int, Resident> residents = new Dictionary<int, Resident>();
        private readonly Queue<int> queue = new Queue<int>();
        private readonly Dictionary<int, int> previous = new Dictionary<int, int>();
        private int observer;
        private int absent;

        internal SettlementNavigation(SettlementMap map)
        {
            Map = map;
            Visible = (kind, target) => CanInteract(observer, kind, target, 22);
        }

        internal SettlementMap Map { get; }
        internal long PathRequests { get; private set; }
        internal long BlockedMoves { get; private set; }
        internal long RecoveredMoves { get; private set; }
        internal Func<WorldEntityKind, int, bool> Visible { get; }
        internal IEnumerable<KeyValuePair<int, Resident>> Residents => residents.OrderBy(pair => pair.Key);

        internal void Add(int id, SurfacePose pose, int home)
        {
            var resident = new Resident { Pose = pose, Home = home };
            residents.Add(id, resident);
            Observe(resident);
        }

        internal Resident Get(int id) => residents[id];
        internal SurfacePose GetAnchor(WorldEntityKind kind, int id) => anchors[(kind, id)];
        internal void SetAbsent(int id) => absent = id;
        internal bool CanReturn(int id) => !Occupied(id, Get(id).Pose.Point);
        internal void Anchor(WorldEntityKind kind, int id, SurfacePose pose) => anchors.Add((kind, id), pose);

        internal void BeginObservation(int actor)
        {
            observer = actor;
            Observe(Get(actor));
        }

        internal bool CanInteract(int actor, WorldEntityKind kind, int target, double range)
        {
            if (kind == WorldEntityKind.Rest && target < 100 && Get(actor).Home != target)
                return false;
            SurfacePose to;
            if (kind == WorldEntityKind.Peer)
            {
                if (target == absent || !residents.TryGetValue(target, out var peer))
                    return false;
                to = peer.Pose;
            }
            else if (!anchors.TryGetValue((kind, target), out to))
                return false;
            return Map.CanReachDirectly(Get(actor).Pose, to, (float)range);
        }

        internal void Advance(int id, bool player, AgentIntent intent, float step, long tick)
        {
            var actor = Get(id);
            if (!player && tick < actor.RetryAt)
                return;
            var current = actor.Pose;
            var wish = intent.DesiredPosition;
            int portal = -1;
            int goalSurface = !player && intent.Action == AgentActionType.SeekRest && intent.TargetEntityId == actor.Home
                ? GetAnchor(WorldEntityKind.Rest, actor.Home).Surface : -1;
            if (wish.Equals(current.Plan) && (goalSurface < 0 || goalSurface == current.Surface))
                return;
            if (!player)
            {
                if (intent.Decision.HasTargetPosition)
                    wish = intent.Decision.TargetPosition;
                wish = Plan(actor, wish, goalSurface, intent.Action == AgentActionType.Explore, out portal);
            }

            var direction = new Vector2((float)wish.X - current.Point.X, (float)wish.Y - current.Point.Z);
            if (portal >= 0 && TryAccept(actor, id, Map.MoveThrough(current, portal, step)))
            {
                actor.FailedSteps = 0;
                actor.AvoidPortal = -1;
                return;
            }
            if (direction.LengthSquared() <= 0.000001f)
                return;
            float length = direction.Length();
            direction *= Math.Min(length, step) / length;
            if (player)
            {
                // Keep the physical checks at the former walking resolution when running.
                int segments = Math.Max(1, (int)Math.Ceiling(direction.Length() / 0.141f));
                var segment = direction / segments;
                for (int i = 0; i < segments; ++i)
                {
                    if (TryMove(actor, id, segment))
                        continue;
                    BlockedMoves++;
                    if (TryMove(actor, id, new Vector2(segment.X, 0)) ||
                        TryMove(actor, id, new Vector2(0, segment.Y)))
                        RecoveredMoves++;
                    else
                        break;
                }
                return;
            }
            if (portal < 0 && TryMove(actor, id, direction))
            {
                actor.FailedSteps = 0;
                actor.AvoidPortal = -1;
                return;
            }

            BlockedMoves++;
            float side = (id & 1) == 0 ? 0.8660254f : -0.8660254f;
            bool recovered = TryMove(actor, id, new Vector2(direction.X * 0.5f - side * direction.Y,
                side * direction.X + direction.Y * 0.5f)) ||
                TryMove(actor, id, new Vector2(direction.X * 0.5f + side * direction.Y,
                    -side * direction.X + direction.Y * 0.5f));
            if (recovered)
            {
                RecoveredMoves++;
                actor.FailedSteps = 0;
            }
            else if (++actor.FailedSteps == 3)
            {
                actor.FailedSteps = 0;
                actor.AvoidPortal = portal;
                actor.RetryAt = tick + 4 + id % 5;
            }
        }

        internal void AdvanceResearch(int id, AgentIntent intent, float step, long tick, ResearchResident research)
        {
            var actor = Get(id);
            var recovery = research.Recovery;
            recovery.Select(intent.Action, intent.TargetEntityId, tick);
            if (!ResearchResident.IsMovement(intent.Action))
                return;

            var start = actor.Pose;
            var wish = intent.Decision.HasTargetPosition ? intent.Decision.TargetPosition : intent.DesiredPosition;
            int goalSurface = anchors.TryGetValue((ResearchResident.Entity(intent.Action), intent.TargetEntityId), out var anchor)
                ? anchor.Surface : -1;
            var waypoint = PlanResearch(actor, recovery, wish, goalSurface, out int portal);
            var delta = new Vector2((float)waypoint.X - start.Point.X, (float)waypoint.Y - start.Point.Z);
            float distance = delta.Length();
            float fraction = recovery.Stalled switch
            {
                < 4 => 0.5f,
                < 9 => (id & 1) == 0 ? 0.2f : 0.8f,
                _ => (id & 1) == 0 ? 0.8f : 0.2f
            };
            var target = portal >= 0 ? Map.Crossing(start.Surface, portal, fraction) :
                new Vector3((float)waypoint.X, start.Point.Y, (float)waypoint.Y);
            bool changedLeg = recovery.Surface != start.Surface || recovery.Portal != portal;
            if (changedLeg)
            {
                recovery.Surface = start.Surface;
                recovery.Portal = portal;
                recovery.BestDistance = distance;
            }
            research.MovementAttempted = true;
            var next = portal >= 0 ? Map.MoveThrough(start, portal, step, fraction) :
                Map.Move(start, distance > step ? new WorldPosition(start.Point.X + delta.X * step / distance,
                    start.Point.Z + delta.Y * step / distance) : waypoint, actor.Known);
            bool moved = TryAccept(actor, id, next);
            bool occupied = Occupied(id, next.Point) && (next.Surface != start.Surface || next.Point != start.Point);
            if (!moved)
            {
                ++BlockedMoves;
                if (portal < 0 && distance > 0.001f && recovery.Stalled >= 3)
                {
                    var direction = delta * (Math.Min(step, distance) / distance);
                    float side = fraction < 0.5f ? -0.8660254f : 0.8660254f;
                    // A sidestep is still resolved by the mesh and resident separation.
                    moved = TryMove(actor, id, new Vector2(direction.X * 0.5f - side * direction.Y,
                        side * direction.X + direction.Y * 0.5f));
                    if (moved) ++RecoveredMoves;
                }
            }

            bool crossed = actor.Pose.Surface != start.Surface;
            float after = Vector2.Distance(new Vector2(actor.Pose.Point.X, actor.Pose.Point.Z),
                new Vector2(target.X, target.Z));
            bool advanced = crossed ? actor.Pose.Surface != recovery.CameFrom :
                moved && fraction == 0.5f && after + 0.045f < recovery.BestDistance;
            if (crossed) recovery.CameFrom = start.Surface;
            if (advanced)
            {
                if (recovery.Stalled >= 4)
                    research.MovementEvidence = "Route progress recovered";
                recovery.Stalled = 0;
                recovery.BestDistance = after;
                return;
            }

            ++recovery.Stalled;
            research.RetryWaiting = occupied && !moved && recovery.Stalled <= 3;
            if (recovery.Stalled == 1)
                research.MovementEvidence = occupied ? "Resident obstructs the attempted step" :
                    moved ? "Movement did not advance the current route leg" :
                    "No legal advance toward the current waypoint";
            else if (recovery.Stalled == 4)
                research.MovementEvidence = portal >= 0 ? "Retrying with an alternate crossing point" :
                    "Replanning from the stalled waypoint";
            else if (recovery.Stalled >= RouteRecovery.Timeout)
                research.MovementEvidence = recovery.Fail(tick);
        }

        private WorldPosition PlanResearch(Resident actor, RouteRecovery recovery, WorldPosition wish,
            int goalSurface, out int portal)
        {
            portal = -1;
            var current = actor.Pose;
            var direct = Map.Move(current, wish, actor.Known);
            if (recovery.Stalled < 4 && recovery.SearchSurface < 0 && (goalSurface < 0 || direct.Surface == goalSurface) &&
                PerceptionSystem.DistanceSquared(direct.Plan, wish) < 0.0004)
                return wish;

            ++PathRequests;
            previous.Clear();
            queue.Clear();
            queue.Enqueue(current.Surface);
            previous.Add(current.Surface, -1);
            int best = current.Surface;
            var bestPoint = Map.ClosestPoint(best, wish);
            double bestCost = best == goalSurface ? -1 : PerceptionSystem.DistanceSquared(bestPoint, wish);
            int frontier = -1;
            double frontierCost = double.PositiveInfinity;
            // Search only surfaces already learned by this resident.
            while (queue.Count > 0)
            {
                int here = queue.Dequeue();
                foreach (int next in Map.Connections(here))
                {
                    if (!actor.Known.Contains(next) || !previous.TryAdd(next, here))
                        continue;
                    var point = Map.ClosestPoint(next, wish);
                    double cost = next == goalSurface ? -1 : PerceptionSystem.DistanceSquared(point, wish);
                    if (cost + 0.0004 < bestCost)
                    {
                        best = next;
                        bestPoint = point;
                        bestCost = cost;
                    }
                    if (!actor.Visited.Contains(next) && cost < frontierCost)
                    {
                        frontier = next;
                        frontierCost = cost;
                    }
                    queue.Enqueue(next);
                }
            }
            if (recovery.SearchSurface == current.Surface || !previous.ContainsKey(recovery.SearchSurface))
                recovery.SearchSurface = -1;
            if (bestCost < 0)
                recovery.SearchSurface = -1;
            else if (recovery.SearchSurface < 0 && recovery.Stalled >= 4 && frontier >= 0)
                recovery.SearchSurface = frontier;
            if (recovery.SearchSurface >= 0)
                best = recovery.SearchSurface;
            if (best == current.Surface)
                return recovery.Stalled >= 4
                    ? new WorldPosition(Map.Center(best).X, Map.Center(best).Z)
                    : bestPoint;
            while (previous[best] != current.Surface)
                best = previous[best];
            portal = best;
            var crossing = Map.Crossing(current.Surface, portal);
            return new WorldPosition(crossing.X, crossing.Z);
        }

        private bool TryMove(Resident actor, int id, Vector2 displacement)
        {
            var point = actor.Pose.Point;
            var candidate = Map.Move(actor.Pose, new WorldPosition(point.X + displacement.X, point.Z + displacement.Y));
            return TryAccept(actor, id, candidate);
        }

        private bool TryAccept(Resident actor, int id, SurfacePose candidate)
        {
            if ((candidate.Surface == actor.Pose.Surface &&
                Vector3.DistanceSquared(candidate.Point, actor.Pose.Point) < 0.000001f) || Occupied(id, candidate.Point))
                return false;
            actor.Pose = candidate;
            return true;
        }

        private bool Occupied(int id, Vector3 point)
        {
            foreach (var other in residents)
            {
                if (other.Key == id || other.Key == absent)
                    continue;
                var delta = other.Value.Pose.Point - point;
                if (Math.Abs(delta.Y) < 1.4f && delta.X * delta.X + delta.Z * delta.Z < Separation * Separation)
                    return true;
            }
            return false;
        }

        private void Observe(Resident actor)
        {
            int current = actor.Pose.Surface;
            if (current == actor.LastSurface)
                return;
            actor.LastSurface = current;
            Learn(actor, current);
            actor.Visited.Add(current);
            foreach (int other in Map.Connections(current))
                Learn(actor, other);
        }

        internal void LearnHomeRoute(int id)
        {
            var actor = Get(id);
            var home = GetAnchor(WorldEntityKind.Rest, actor.Home);
            int origin = actor.Pose.Surface;
            queue.Clear();
            previous.Clear();
            queue.Enqueue(origin);
            previous.Add(origin, -1);
            while (queue.Count > 0 && !previous.ContainsKey(home.Surface))
            {
                int here = queue.Dequeue();
                foreach (int other in Map.Connections(here))
                {
                    var portal = Map.Crossing(here, other);
                    if (Vector3.DistanceSquared(portal, home.Point) <= 14 * 14 && previous.TryAdd(other, here))
                        queue.Enqueue(other);
                }
            }
            if (previous.ContainsKey(home.Surface))
                for (int here = home.Surface; here != origin; here = previous[here])
                    Learn(actor, here);
        }

        private static void Learn(Resident actor, int surface)
        {
            if (!actor.Known.Add(surface))
                return;
            actor.SeenOrder.Enqueue(surface);
            if (actor.SeenOrder.Count <= KnowledgeCapacity)
                return;
            int removed = actor.SeenOrder.Dequeue();
            actor.Known.Remove(removed);
            actor.Visited.Remove(removed);
        }

        private WorldPosition Plan(Resident actor, WorldPosition wish, int goalSurface, bool exploring, out int portal)
        {
            portal = -1;
            var current = actor.Pose;
            var direct = Map.Move(current, wish, actor.Known);
            if ((goalSurface < 0 || direct.Surface == goalSurface) && actor.Known.Contains(direct.Surface) &&
                PerceptionSystem.DistanceSquared(direct.Plan, wish) < 0.0004)
                return wish;

            PathRequests++;
            previous.Clear();
            queue.Clear();
            queue.Enqueue(current.Surface);
            previous.Add(current.Surface, -1);
            int best = current.Surface;
            bool bestFrontier = false;
            double bestScore = double.PositiveInfinity;
            while (queue.Count > 0)
            {
                int surface = queue.Dequeue();
                var center = Map.Center(surface);
                bool frontier = !actor.Visited.Contains(surface);
                double score = surface == goalSurface ? -1 :
                    PerceptionSystem.DistanceSquared(new WorldPosition(center.X, center.Z), wish) +
                    (frontier ? 0 : 6);
                bool preferredFrontier = exploring && frontier;
                if (surface != current.Surface &&
                    ((preferredFrontier && !bestFrontier) || (preferredFrontier == bestFrontier &&
                        (score < bestScore || (score == bestScore && surface < best)))))
                {
                    best = surface;
                    bestScore = score;
                    bestFrontier = preferredFrontier;
                }
                foreach (int other in Map.Connections(surface))
                    if ((surface != current.Surface || other != actor.AvoidPortal) &&
                        actor.Known.Contains(other) && previous.TryAdd(other, surface))
                        queue.Enqueue(other);
            }
            if (best == current.Surface)
            {
                actor.AvoidPortal = -1;
                return direct.Plan;
            }
            while (previous[best] != current.Surface)
                best = previous[best];
            portal = best;
            var crossing = Map.Crossing(current.Surface, best);
            return new WorldPosition(crossing.X, crossing.Z);
        }
    }
}
