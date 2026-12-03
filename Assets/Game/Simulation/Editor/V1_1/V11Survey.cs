using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Game.Simulation.Unity;
using UnityEngine;

namespace Game.Simulation.Editor
{
    public static class V11Survey
    {
        public const string EvidenceFolder = "Logs/V1.1";

        public readonly struct RouteMeasurement
        {
            public readonly float Horizontal;
            public readonly float Walking;
            public readonly float TypicalGrade;
            public readonly float MaximumGrade;
            public readonly float MaximumCrossfall;
            public readonly float MaximumEdgeGrade;

            public RouteMeasurement(float horizontal, float walking, float typical, float maximum,
                float crossfall, float edgeGrade)
            {
                Horizontal = horizontal;
                Walking = walking;
                TypicalGrade = typical;
                MaximumGrade = maximum;
                MaximumCrossfall = crossfall;
                MaximumEdgeGrade = edgeGrade;
            }
        }

        public static RouteMeasurement Measure(Terrain terrain, IReadOnlyList<Vector2> route)
        {
            float horizontal = 0f;
            float walking = 0f;
            float crossfall = 0f;
            float edgeGrade = 0f;
            var grades = new List<float>();
            for (int i = 1; i < route.Count; ++i)
            {
                Vector2 start = route[i - 1];
                Vector2 end = route[i];
                float length = Vector2.Distance(start, end);
                horizontal += length;
                int intervals = Mathf.CeilToInt(length);
                float interval = length / intervals;
                Vector2 direction = (end - start).normalized;
                Vector2 offset = new Vector2(direction.y, -direction.x) * 2f;
                float previous = SurfaceY(terrain, start);
                float previousLeft = SurfaceY(terrain, start - offset);
                float previousRight = SurfaceY(terrain, start + offset);
                for (int j = 1; j <= intervals; ++j)
                {
                    Vector2 point = Vector2.Lerp(start, end, (float)j / intervals);
                    float height = SurfaceY(terrain, point);
                    float left = SurfaceY(terrain, point - offset);
                    float right = SurfaceY(terrain, point + offset);
                    float delta = height - previous;
                    walking += Mathf.Sqrt(interval * interval + delta * delta);
                    grades.Add(100f * Mathf.Abs(delta) / interval);
                    crossfall = Mathf.Max(crossfall, 100f * Mathf.Abs(right - left) / 4f);
                    edgeGrade = Mathf.Max(edgeGrade, 100f *
                        Mathf.Max(Mathf.Abs(left - previousLeft), Mathf.Abs(right - previousRight)) / interval);
                    previous = height;
                    previousLeft = left;
                    previousRight = right;
                }
            }
            grades.Sort();
            return new RouteMeasurement(horizontal, walking, grades[Mathf.FloorToInt((grades.Count - 1) * 0.9f)],
                grades.Last(), crossfall, edgeGrade);
        }

        public static float SurfaceY(Terrain terrain, Vector2 point) =>
            terrain.transform.position.y + terrain.SampleHeight(V11Layout.At(point, 0));

        public static Vector3 Eye(Terrain terrain, Vector2 point) =>
            V11Layout.At(point, SurfaceY(terrain, point) + V11Layout.EyeHeight);

        public static bool IsTerrainOccluded(Terrain terrain, Vector2 from, float markerHeight,
            out RaycastHit hit)
        {
            Vector3 origin = Eye(terrain, from);
            Vector3 target = V11Layout.At(V11Layout.Portal, SurfaceY(terrain, V11Layout.Portal) + markerHeight);
            Vector3 travel = target - origin;
            return terrain.GetComponent<TerrainCollider>().Raycast(new Ray(origin, travel.normalized),
                out hit, travel.magnitude);
        }

        public static float CrossingSurfaceY(float x)
        {
            if (!Physics.Raycast(new Vector3(x, 140f, V11Layout.CrossingZ), Vector3.down, out var hit, 150f))
                throw new InvalidOperationException($"No walking surface at the west crossing X{x:F2}.");
            return hit.point.y;
        }

        public static float MaxCrossingStep()
        {
            float maximum = 0f;
            float previous = CrossingSurfaceY(V11Layout.BridgeX - 24f);
            for (int i = 1; i <= 192; ++i)
            {
                float height = CrossingSurfaceY(V11Layout.BridgeX - 24f + i * 0.25f);
                maximum = Mathf.Max(maximum, Mathf.Abs(height - previous));
                previous = height;
            }
            return maximum;
        }

        public static void WriteEvidence(Terrain terrain)
        {
            Physics.SyncTransforms();
            float lowest = float.PositiveInfinity;
            float highest = float.NegativeInfinity;
            float[,] heights = terrain.terrainData.GetHeights(0, 0, V11Layout.HeightResolution,
                V11Layout.HeightResolution);
            foreach (float height in heights)
            {
                lowest = Mathf.Min(lowest, height);
                highest = Mathf.Max(highest, height);
            }
            float minimumCover = float.PositiveInfinity;
            float minimumBank = float.PositiveInfinity;
            for (int z = 0; z <= 2000; z += 4)
            {
                float center = V11Layout.RiverX(z);
                float water = V11Layout.WaterY(z);
                minimumCover = Mathf.Min(minimumCover, water - SurfaceY(terrain, new Vector2(center, z)));
                minimumBank = Mathf.Min(minimumBank,
                    SurfaceY(terrain, new Vector2(center - 13f, z)) - water,
                    SurfaceY(terrain, new Vector2(center + 13f, z)) - water);
            }

            float portalHeight = SurfaceY(terrain, V11Layout.Portal);
            float northExitHeight = SurfaceY(terrain, V11Layout.Dungeon[0]);
            var lines = new List<string>
            {
                "# V1.1 Unity spatial survey",
                "",
                FormattableString.Invariant($"- Survey grid 2000 × 2000 m, {V11Layout.HeightResolution}² height samples. Terrain elevation {lowest * V11Layout.TerrainHeight:F2}–{highest * V11Layout.TerrainHeight:F2} m."),
                FormattableString.Invariant($"- North exit Y {northExitHeight:F2} m. Entrance ground Y {portalHeight:F2} m, {portalHeight - northExitHeight:+0.00;-0.00} m relative to north exit."),
                "- Main square 36 × 36 m. Main built envelope 330 × 350 m, living envelope 700 × 700 m. Neighbor built envelope 200 × 200 m.",
                FormattableString.Invariant($"- River water surface Y {V11Layout.WaterY(2000):F2} m north → {V11Layout.WaterY(0):F2} m south. Heightmap measurements every 4 m found at least {minimumCover:F2} m between water and center bed, and at least {minimumBank:F2} m between the ribbon edges and adjacent terrain."),
                FormattableString.Invariant($"- Bridge center X {V11Layout.BridgeX:F2} m, Z 700 m. Deck length 33.00 m, parapet clearance 5.00 m, deck-to-water at center {V11Layout.BridgeY - V11Layout.WaterY(700):F2} m. Maximum surface change over a 0.25 m sample at either seam or approach {MaxCrossingStep():F2} m."),
                "",
                "| Route | Horizontal | Ground-following 3D | P90 grade | Max center grade | Max grade 2 m either side | Max crossfall |",
                "| --- | ---: | ---: | ---: | ---: | ---: | ---: |",
                FormatRoute("Dungeon exit to entrance", Measure(terrain, V11Layout.Dungeon)),
                FormatRoute("Trade edge to edge", Measure(terrain, V11Layout.Trade)),
                FormatRoute("Square north arm", Measure(terrain, V11Layout.NorthRoad)),
                "",
                "Grade and crossfall are percentages. Longitudinal samples are at most 1 m apart.",
                "",
                "## Terrain collider sightlines from eye height (1.65 m)",
                "",
                "| Viewpoint (X, Z) | Lintel top 2.43 m | Opening center 1.90 m | Threshold 0.20 m |",
                "| --- | --- | --- | --- |",
                FormatSight(terrain, "Main square", V11Layout.Square.center),
                FormatSight(terrain, "North exit", V11Layout.Dungeon[0]),
                FormatSight(terrain, "Upper path", V11Layout.BeforePortal(105)),
                FormatSight(terrain, "Approach 95 m", V11Layout.BeforePortal(95)),
                FormatSight(terrain, "Approach 85 m", V11Layout.BeforePortal(85)),
                FormatSight(terrain, "Approach 75 m", V11Layout.BeforePortal(75)),
                FormatSight(terrain, "Approach 60 m", V11Layout.BeforePortal(60)),
                FormatSight(terrain, "Near entrance 28 m", V11Layout.BeforePortal(28)),
                "",
                "The opening center and threshold are sight targets on the entrance plane. The rock skyline is shown in the square capture.",
            };
            Directory.CreateDirectory(EvidenceFolder);
            File.WriteAllLines(Path.Combine(EvidenceFolder, "spatial-survey.md"), lines);
        }

        private static string FormatRoute(string label, RouteMeasurement result) =>
            FormattableString.Invariant($"| {label} | {result.Horizontal:F3} m | {result.Walking:F3} m | {result.TypicalGrade:F1}% | {result.MaximumGrade:F1}% | {result.MaximumEdgeGrade:F1}% | {result.MaximumCrossfall:F1}% |");

        private static string FormatSight(Terrain terrain, string label, Vector2 from) =>
            FormattableString.Invariant($"| {label} ({from.x:F1}, {from.y:F1}) | {SightText(terrain, from, 2.43f)} | {SightText(terrain, from, V11Layout.PortalAimHeight)} | {SightText(terrain, from, 0.2f)} |");

        private static string SightText(Terrain terrain, Vector2 from, float height)
        {
            if (!IsTerrainOccluded(terrain, from, height, out RaycastHit hit))
                return "Clear";
            return "Terrain at " + hit.distance.ToString("F1", CultureInfo.InvariantCulture) + " m";
        }
    }
}

