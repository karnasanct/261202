using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Game.Simulation.Core
{
    public readonly struct SurfacePose
    {
        public SurfacePose(int surface, Vector3 point)
        {
            Surface = surface;
            Point = point;
        }

        public int Surface { get; }
        public Vector3 Point { get; }
        public WorldPosition Plan => new WorldPosition(Point.X, Point.Z);
    }

    // A skin-radius walkable mesh baked from the settlement geometry. Multiple surfaces may
    // share a projected position. Only shared three-dimensional edges connect them.
    public sealed class SettlementMap
    {
        private const float Epsilon = 0.000003f;
        private readonly Vector3[] vertices;
        private readonly int[] indices;
        private readonly List<Portal>[] portals;
        private readonly HashSet<(int A, int B)> blocked = new HashSet<(int, int)>();

        private readonly struct Portal
        {
            internal Portal(int other, int edge, Vector3 a, Vector3 b)
            {
                Other = other;
                Edge = edge;
                A = a;
                B = b;
            }
            internal int Other { get; }
            internal int Edge { get; }
            internal Vector3 A { get; }
            internal Vector3 B { get; }
        }

        public SettlementMap(Vector3[] vertices, int[] indices)
        {
            this.vertices = (Vector3[])vertices.Clone();
            this.indices = (int[])indices.Clone();
            if (indices.Length == 0 || indices.Length % 3 != 0 ||
                indices.Any(index => index < 0 || index >= vertices.Length) ||
                vertices.Any(point => !float.IsFinite(point.X) || !float.IsFinite(point.Y) || !float.IsFinite(point.Z)))
                throw new ArgumentException("Invalid walkable mesh.");

            portals = new List<Portal>[Count];
            var edges = new Dictionary<(Vector3, Vector3), (int Surface, int Edge)>();
            for (int surface = 0; surface < Count; ++surface)
            {
                portals[surface] = new List<Portal>(3);
                for (int edge = 0; edge < 3; ++edge)
                {
                    var a = Vertex(surface, edge);
                    var b = Vertex(surface, (edge + 1) % 3);
                    if (edges.TryGetValue((b, a), out var previous) || edges.TryGetValue((a, b), out previous))
                    {
                        Join((surface, edge), previous, a, b);
                        edges.Remove((b, a));
                        edges.Remove((a, b));
                    }
                    else
                    {
                        edges.Add((a, b), (surface, edge));
                    }
                }
            }

            // A native bake can subdivide one side of a tile seam more finely than the other.
            // Join only overlapping co-linear open edges on opposite sides, with the same height.
            var unpaired = edges.Values.ToArray();
            for (int i = 0; i < unpaired.Length; ++i)
            for (int j = i + 1; j < unpaired.Length; ++j)
                if (TryOverlap(unpaired[i], unpaired[j], out var a, out var b))
                    Join(unpaired[i], unpaired[j], a, b);
        }

        public int Count => indices.Length / 3;
        public int Version { get; private set; }
        internal IEnumerable<(int A, int B)> BlockedConnections => blocked.OrderBy(key => key.A).ThenBy(key => key.B);

        private SettlementMap(SettlementMap source)
        {
            vertices = source.vertices;
            indices = source.indices;
            portals = source.portals;
        }

        internal SettlementMap Fork() => new SettlementMap(this);
        public Vector3 Center(int surface) => (Vertex(surface, 0) + Vertex(surface, 1) + Vertex(surface, 2)) / 3;

        internal WorldPosition ClosestPoint(int surface, WorldPosition goal)
        {
            var point = new Vector2((float)goal.X, (float)goal.Y);
            if (TryOnSurface(surface, point.X, point.Y, out _))
                return goal;
            var best = default(Vector2);
            float bestDistance = float.PositiveInfinity;
            for (int edge = 0; edge < 3; ++edge)
            {
                var start = Plan(Vertex(surface, edge));
                var span = Plan(Vertex(surface, (edge + 1) % 3)) - start;
                float length = span.LengthSquared();
                var candidate = length == 0 ? start : start + span *
                    Math.Clamp(Vector2.Dot(point - start, span) / length, 0, 1);
                float distance = Vector2.DistanceSquared(candidate, point);
                if (distance < bestDistance) { best = candidate; bestDistance = distance; }
            }
            return new WorldPosition(best.X, best.Y);
        }

        public bool TryProject(Vector3 point, float heightTolerance, out SurfacePose pose)
        {
            pose = default;
            float best = heightTolerance;
            bool found = false;
            for (int surface = 0; surface < Count; ++surface)
            {
                if (!TryOnSurface(surface, point.X, point.Z, out var candidate))
                    continue;
                float difference = Math.Abs(point.Y - candidate.Point.Y);
                if (difference > best || (found && difference == best))
                    continue;
                best = difference;
                pose = candidate;
                found = true;
            }
            return found;
        }

        public bool TryOnSurface(int surface, float x, float z, out SurfacePose pose)
            => TryOnSurface(surface, x, z, 0.0006f, out pose);

        private bool TryOnSurface(int surface, float x, float z, float margin, out SurfacePose pose)
        {
            pose = default;
            if (surface < 0 || surface >= Count ||
                !Weights(surface, x, z, out var weights))
                return false;
            if (weights.X < 0 || weights.Y < 0 || weights.Z < 0)
            {
                var a = Plan(Vertex(surface, 0));
                var b = Plan(Vertex(surface, 1));
                var c = Plan(Vertex(surface, 2));
                float area = Math.Abs(Cross(b - a, c - a));
                if (weights.X * area < -margin * (c - b).Length() ||
                    weights.Y * area < -margin * (c - a).Length() ||
                    weights.Z * area < -margin * (b - a).Length())
                    return false;
            }
            pose = new SurfacePose(surface, new Vector3(x,
                weights.X * Vertex(surface, 0).Y + weights.Y * Vertex(surface, 1).Y +
                weights.Z * Vertex(surface, 2).Y, z));
            return true;
        }

        public IEnumerable<int> Connections(int surface)
        {
            foreach (var portal in portals[surface])
                if (!blocked.Contains(Connection(surface, portal.Other)))
                    yield return portal.Other;
        }

        public bool SetConnectionBlocked(int first, int second, bool value)
        {
            if (first < 0 || first >= Count || !portals[first].Any(portal => portal.Other == second))
                return false;
            var key = Connection(first, second);
            bool changed = value ? blocked.Add(key) : blocked.Remove(key);
            if (changed)
                Version++;
            return changed;
        }

        // Triangles are convex. Crossing a projected edge is legal only through its connected
        // three-dimensional neighbor. The last legal point is retained if the line hits a boundary.
        public SurfacePose Move(SurfacePose start, WorldPosition target) => Move(start, target, null);

        internal SurfacePose Move(SurfacePose start, WorldPosition target, HashSet<int> known)
        {
            var current = start;
            float x = (float)target.X;
            float z = (float)target.Y;
            for (int step = 0; step < Count; ++step)
            {
                if (TryOnSurface(current.Surface, x, z, out var end))
                    return end;
                if (!Weights(current.Surface, x, z, out var destination) ||
                    !Weights(current.Surface, current.Point.X, current.Point.Z, out var origin))
                    return current;

                float fraction = 1f;
                int exit = -1;
                for (int edge = 0; edge < 3; ++edge)
                {
                    int opposite = (edge + 2) % 3;
                    float from = Math.Max(0f, Weight(origin, opposite));
                    float to = Weight(destination, opposite);
                    if (to >= -Epsilon)
                        continue;
                    float crossing = from / (from - to);
                    if (crossing < fraction)
                    {
                        fraction = crossing;
                        exit = edge;
                    }
                }
                if (exit < 0)
                    return current;
                var intersection = Vector3.Lerp(current.Point, new Vector3(x, current.Point.Y, z), fraction);
                int other = FindNeighbor(current.Surface, exit, intersection, known);
                if (other < 0 || !TryOnSurface(other, intersection.X, intersection.Z, 0.003f, out var entered))
                    return TryOnSurface(current.Surface, intersection.X, intersection.Z, 0.003f, out var edgePose)
                        ? edgePose : current;
                current = entered;
            }
            return current;
        }

        public bool CanReachDirectly(SurfacePose from, SurfacePose to, float range)
        {
            if (Vector3.DistanceSquared(from.Point, to.Point) > range * range)
                return false;
            var arrived = Move(from, to.Plan);
            return Vector3.DistanceSquared(arrived.Point, to.Point) <= 0.0004f &&
                (arrived.Surface == to.Surface || Connections(arrived.Surface).Contains(to.Surface));
        }

        public Vector3 Crossing(int from, int to) => Crossing(from, to, 0.5f);

        internal Vector3 Crossing(int from, int to, float fraction)
        {
            foreach (var portal in portals[from])
                if (portal.Other == to && !blocked.Contains(Connection(from, to)))
                    return fraction == 0.5f ? (portal.A + portal.B) * 0.5f : Vector3.Lerp(portal.A, portal.B, fraction);
            throw new ArgumentException("Surfaces do not share an open edge.");
        }

        public Vector3 EntryPoint(int from, int to) => EntryPoint(from, to, 0.5f);

        private Vector3 EntryPoint(int from, int to, float fraction)
        {
            foreach (var portal in portals[from])
            {
                if (portal.Other != to || blocked.Contains(Connection(from, to)))
                    continue;
                var middle = fraction == 0.5f ? (portal.A + portal.B) * 0.5f : Vector3.Lerp(portal.A, portal.B, fraction);
                var along = Vector2.Normalize(Plan(portal.B - portal.A));
                var normal = new Vector2(-along.Y, along.X);
                var center = Center(to);
                float depth = Vector2.Dot(Plan(center - middle), normal);
                var inward = normal * Math.Clamp(depth * 0.5f, -0.04f, 0.04f);
                if (TryOnSurface(to, middle.X + inward.X, middle.Z + inward.Y, out var pose))
                    return pose.Point;
                return Vector3.Lerp(middle, center, 0.35f);
            }
            throw new ArgumentException("Surfaces do not share an open edge.");
        }

        public SurfacePose MoveThrough(SurfacePose start, int other, float distance) => MoveThrough(start, other, distance, 0.5f);

        internal SurfacePose MoveThrough(SurfacePose start, int other, float distance, float fraction)
        {
            var middle = Crossing(start.Surface, other, fraction);
            var offset = Plan(middle - start.Point);
            float length = offset.Length();
            if (length > distance)
            {
                var approach = Plan(start.Point) + offset * (distance / length);
                return TryOnSurface(start.Surface, approach.X, approach.Y, 0.003f, out var point) ? point : start;
            }
            if (!TryOnSurface(other, middle.X, middle.Z, 0.003f, out var entered))
                return start;
            var inward = Plan(EntryPoint(start.Surface, other, fraction) - entered.Point);
            float inwardLength = inward.Length();
            if (inwardLength <= 0.00001f || distance <= length)
                return entered;
            var target = Plan(entered.Point) + inward * (Math.Min(inwardLength, distance - length) / inwardLength);
            return TryOnSurface(other, target.X, target.Y, 0.003f, out var inside) ? inside : entered;
        }

        private int FindNeighbor(int surface, int edge, Vector3 intersection, HashSet<int> known)
        {
            foreach (var portal in portals[surface])
            {
                if (portal.Edge != edge || blocked.Contains(Connection(surface, portal.Other)) ||
                    (known != null && !known.Contains(portal.Other)))
                    continue;
                var span = Plan(portal.B - portal.A);
                var offset = Plan(intersection - portal.A);
                float along = Vector2.Dot(span, offset);
                if (along >= -Epsilon && along <= span.LengthSquared() + Epsilon)
                    return portal.Other;
            }
            return -1;
        }

        private void Join((int Surface, int Edge) one, (int Surface, int Edge) two, Vector3 a, Vector3 b)
        {
            portals[one.Surface].Add(new Portal(two.Surface, one.Edge, a, b));
            portals[two.Surface].Add(new Portal(one.Surface, two.Edge, a, b));
        }

        private bool TryOverlap((int Surface, int Edge) first, (int Surface, int Edge) second,
            out Vector3 start, out Vector3 end)
        {
            start = end = default;
            var a = Vertex(first.Surface, first.Edge);
            var b = Vertex(first.Surface, (first.Edge + 1) % 3);
            var c = Vertex(second.Surface, second.Edge);
            var d = Vertex(second.Surface, (second.Edge + 1) % 3);
            if (Math.Max(a.X, b.X) + 0.002f < Math.Min(c.X, d.X) ||
                Math.Min(a.X, b.X) - 0.002f > Math.Max(c.X, d.X) ||
                Math.Max(a.Z, b.Z) + 0.002f < Math.Min(c.Z, d.Z) ||
                Math.Min(a.Z, b.Z) - 0.002f > Math.Max(c.Z, d.Z))
                return false;
            var ab = Plan(b - a);
            var cd = Plan(d - c);
            float length = ab.Length();
            if (length < 0.005f || cd.LengthSquared() < 0.000025f)
                return false;
            var axis = ab / length;
            if (Math.Abs(Cross(axis, Plan(c - a))) > 0.002f || Math.Abs(Cross(axis, Plan(d - a))) > 0.002f ||
                Cross(axis, Plan(Center(first.Surface) - a)) * Cross(axis, Plan(Center(second.Surface) - a)) >= 0)
                return false;
            float u = Vector2.Dot(axis, Plan(c - a));
            float v = Vector2.Dot(axis, Plan(d - a));
            float left = Math.Max(0, Math.Min(u, v));
            float right = Math.Min(length, Math.Max(u, v));
            if (right - left < 0.015f)
                return false;
            start = Vector3.Lerp(a, b, left / length);
            end = Vector3.Lerp(a, b, right / length);
            float leftY = c.Y + (d.Y - c.Y) * ((left - u) / (v - u));
            float rightY = c.Y + (d.Y - c.Y) * ((right - u) / (v - u));
            return Math.Abs(start.Y - leftY) <= 0.25f && Math.Abs(end.Y - rightY) <= 0.25f;
        }

        private static Vector2 Plan(Vector3 point) => new Vector2(point.X, point.Z);
        private static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

        private static (int, int) Connection(int a, int b) => a < b ? (a, b) : (b, a);
        private Vector3 Vertex(int surface, int corner) => vertices[indices[surface * 3 + corner]];
        private static float Weight(Vector3 weight, int index) => index == 0 ? weight.X : index == 1 ? weight.Y : weight.Z;

        private bool Weights(int surface, float x, float z, out Vector3 weights)
        {
            var a = Vertex(surface, 0);
            var b = Vertex(surface, 1) - a;
            var c = Vertex(surface, 2) - a;
            float area = b.X * c.Z - c.X * b.Z;
            if (Math.Abs(area) < 0.000001f)
            {
                weights = default;
                return false;
            }
            float bx = ((x - a.X) * c.Z - c.X * (z - a.Z)) / area;
            float cx = (b.X * (z - a.Z) - (x - a.X) * b.Z) / area;
            weights = new Vector3(1f - bx - cx, bx, cx);
            return true;
        }
    }
}
