using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Simulation.Unity
{
    /// <summary>Meter-space survey for the V1.1 presentation. Coordinates are X east and Z north.</summary>
    public static class V11Layout
    {
        public const float Extent = 2000f;
        public const int HeightResolution = 1025;
        public const float TerrainHeight = 180f;
        public const float RoadWidth = 5f;
        public const float BridgeHalfSpan = 16.5f;
        public const float CrossingZ = 700f;
        public const float EyeHeight = 1.65f;
        public const float WalkSpeed = 1.4f;
        public const float PortalAimHeight = 1.9f;
        public static readonly Rect Region = new Rect(0, 0, Extent, Extent);
        public static readonly Rect Square = Rect.MinMaxRect(482, 682, 518, 718);
        public static readonly Rect MainBuilt = Rect.MinMaxRect(335, 525, 665, 875);
        public static readonly Rect MainLiving = Rect.MinMaxRect(150, 350, 850, 1050);
        public static readonly Rect NeighborBuilt = Rect.MinMaxRect(1650, 900, 1850, 1100);
        public static readonly Vector2 NeighborCenter = new Vector2(1750, 1000);
        public static readonly Vector2 Portal = new Vector2(650, 1320);
        public static float BridgeX => RiverX(CrossingZ);
        public static float BridgeY => WaterY(CrossingZ) + 2.55f;

        public static readonly IReadOnlyList<Vector2> Dungeon = Route(
            (500, 875), (520, 1000), (570, 1110), (600, 1220), (650, 1320));
        public static readonly IReadOnlyList<Vector2> Trade = Route(
            (665, 700), (850, 650), (1050, 560), (1200, 780), (1400, 800), (1550, 1000), (1650, 1000));
        public static readonly IReadOnlyList<Vector2> NorthRoad = Route((500, 718), (500, 875));
        public static readonly IReadOnlyList<IReadOnlyList<Vector2>> Roads = Array.AsReadOnly(new[]
        {
            NorthRoad,
            Route((518, 700), (665, 700)),
            Route((500, 682), (500, 525)),
            Route((482, 700), (335, 700), (150, 700), (110, 680)),
            Dungeon,
            Trade,
            Route((1650, 1000), (1750, 1000)),
        });

        // Broad, overlapping landforms give the western shoulder, central spur and higher northern skyline.
        // The two negative forms open a saddle and a small entrance bench. The ascent keeps its natural
        // longitudinal grade while a narrow 5 m corridor softens crossfall. No vertical terrain cuts.
        private static readonly Landform[] Landforms =
        {
            new Landform(2.8f, 550, 425, 260, 126),
            new Landform(8, 865, 340, 220, 130),
            new Landform(13, 1300, 395, 235, 160),
            new Landform(9, 1050, 920, 190, 250),
            new Landform(13, 1530, 1330, 255, 175),
            new Landform(9, 1890, 710, 160, 165),
            new Landform(20, 375, 1180, 160, 210),
            new Landform(66, 790, 1430, 220, 175),
            new Landform(48, 1000, 1530, 255, 170),
            new Landform(25, 1140, 1720, 255, 110),
            new Landform(25, 485, 1730, 165, 175),
            new Landform(30, 655, 1105, 71, 95),
            new Landform(11, 660, 1270, 29, 37),
            new Landform(-11, 573, 1295, 63, 105),
            new Landform(-21, 645, 1320, 45, 38),
        };

        // Secondary crests and gullies break up the distant skyline beyond the entrance bench.
        private static readonly Landform[] HighRidge =
        {
            new Landform(14, 734, 1480, 39, 122),
            new Landform(-15, 794, 1435, 29, 108),
            new Landform(18, 852, 1515, 48, 94),
            new Landform(-13, 917, 1450, 31, 96),
            new Landform(16, 976, 1510, 56, 111),
            new Landform(-13, 1027, 1438, 30, 101),
            new Landform(11, 1092, 1570, 44, 120),
        };

        private static readonly float CrossingCenterX = BridgeX;
        private static readonly float CrossingDeckY = BridgeY;

        // The thalweg falls 5.5 m/km southward. Rounded banks rise 4.65 m from bed to flood bench.
        // The crossing has a level deck and matches into the bank on both ends of the road corridor.
        public static float RiverX(float z) => 250f + 19f * Mathf.Sin(z * 0.008f - 0.9f) +
            9f * Mathf.Sin(z * 0.015f + 0.6f);

        public static float WaterY(float z) => 4.7f + 0.0055f * z;

        public static float NaturalHeight(float x, float z)
        {
            float upland = 17f + 0.0035f * (z - 700f) + 0.001f * (x - 500f);
            foreach (var landform in Landforms)
                upland += landform.HeightAt(x, z);
            if (z > 1340f)
            {
                float crestBlend = Smooth(1340f, 1460f, z);
                foreach (var crest in HighRidge)
                    upland += crest.HeightAt(x, z) * crestBlend;
            }

            float riverDistance = Mathf.Abs(x - RiverX(z));
            float floodBench = WaterY(z) + 2.5f;
            if (riverDistance >= 150f)
                return upland;
            if (riverDistance >= 16f)
                return Mathf.Lerp(floodBench, upland, Smooth(16f, 150f, riverDistance));
            return Mathf.Lerp(floodBench - 4.65f, floodBench, Smooth(3f, 16f, riverDistance));
        }

        public static float GroundHeight(float x, float z)
        {
            float natural = NaturalHeight(x, z);
            var position = new Vector2(x, z);
            float squareBlend = 1f - Smooth(0f, 11f, SquareDistance(position));
            if (squareBlend > 0f)
                natural = Mathf.Lerp(natural, NaturalHeight(500, 700), squareBlend);

            var road = NearestRoad(position);
            if (road.Distance >= 8f)
                return natural;

            float distanceFromCrossing = Mathf.Abs(road.Center.x - CrossingCenterX);
            if (road.Center.y == CrossingZ && distanceFromCrossing < 13.5f)
                return natural;

            float centerHeight = NaturalHeight(road.Center.x, road.Center.y);
            if (road.Center.y == CrossingZ && distanceFromCrossing < 45f)
            {
                centerHeight = Mathf.Lerp(CrossingDeckY - 0.03f, centerHeight,
                    Smooth(18f, 45f, distanceFromCrossing));
            }

            centerHeight = Mathf.Lerp(centerHeight, NaturalHeight(500, 700), squareBlend);
            return Mathf.Lerp(natural, centerHeight, 1f - Smooth(2.7f, 8f, road.Distance));
        }

        public static float RoadDistance(Vector2 point) => NearestRoad(point).Distance;

        public static float SquareDistance(Vector2 point)
        {
            var closest = new Vector2(Mathf.Clamp(point.x, Square.xMin, Square.xMax),
                Mathf.Clamp(point.y, Square.yMin, Square.yMax));
            return Vector2.Distance(closest, point);
        }

        public static float HorizontalLength(IReadOnlyList<Vector2> route)
        {
            float length = 0f;
            for (int i = 1; i < route.Count; ++i)
                length += Vector2.Distance(route[i - 1], route[i]);
            return length;
        }

        public static Vector2 BeforePortal(float distance) =>
            Portal + (Dungeon[Dungeon.Count - 2] - Portal).normalized * distance;

        public static Vector3 At(Vector2 point, float y) => new Vector3(point.x, y, point.y);

        public static float Smooth(float lo, float hi, float value)
        {
            float t = Mathf.InverseLerp(lo, hi, value);
            return t * t * (3f - 2f * t);
        }

        private static (float Distance, Vector2 Center) NearestRoad(Vector2 point)
        {
            float best = float.PositiveInfinity;
            Vector2 center = default;
            foreach (var line in Roads)
            {
                for (int i = 1; i < line.Count; ++i)
                {
                    Vector2 start = line[i - 1];
                    Vector2 span = line[i] - start;
                    float u = Mathf.Clamp01(Vector2.Dot(point - start, span) / span.sqrMagnitude);
                    Vector2 near = start + span * u;
                    float distanceSquared = (point - near).sqrMagnitude;
                    if (distanceSquared >= best)
                        continue;
                    best = distanceSquared;
                    center = near;
                }
            }
            return (Mathf.Sqrt(best), center);
        }

        private static IReadOnlyList<Vector2> Route(params (int X, int Z)[] anchors)
        {
            var points = new Vector2[anchors.Length];
            for (int i = 0; i < points.Length; ++i)
                points[i] = new Vector2(anchors[i].X, anchors[i].Z);
            return Array.AsReadOnly(points);
        }

        private readonly struct Landform
        {
            private readonly float amplitude;
            private readonly float x;
            private readonly float z;
            private readonly float xFalloff;
            private readonly float zFalloff;

            public Landform(float amplitude, float x, float z, float radiusX, float radiusZ)
            {
                this.amplitude = amplitude;
                this.x = x;
                this.z = z;
                xFalloff = 0.5f / (radiusX * radiusX);
                zFalloff = 0.5f / (radiusZ * radiusZ);
            }

            public float HeightAt(float east, float north)
            {
                float dx = east - x;
                float dz = north - z;
                return amplitude * Mathf.Exp(-dx * dx * xFalloff - dz * dz * zFalloff);
            }
        }
    }
}
