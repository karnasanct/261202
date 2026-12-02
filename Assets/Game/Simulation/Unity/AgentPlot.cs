using System;
using System.Collections.Generic;
using Game.Simulation.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.Simulation.Unity
{
    [ExecuteAlways]
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class AgentPlot : MaskableGraphic, IPointerClickHandler
    {
        private static readonly Color32 Field = new Color32(12, 24, 35, 255);
        private static readonly Color32 Grid = new Color32(27, 45, 57, 255);
        private static readonly Color32 Border = new Color32(69, 100, 113, 255);
        private static readonly Color32 Agent = new Color32(102, 220, 198, 255);
        private static readonly Color32 AgentFlee = new Color32(255, 118, 108, 255);
        private static readonly Color32 Selected = new Color32(255, 199, 112, 255);
        private static readonly Color32 FoodFill = new Color32(118, 214, 114, 255);
        private static readonly Color32 FoodEmpty = new Color32(62, 92, 68, 255);
        private static readonly Color32 FuelFill = new Color32(236, 152, 74, 255);
        private static readonly Color32 FuelEmpty = new Color32(102, 72, 46, 255);
        private static readonly Color32 OfferBadge = new Color32(255, 240, 170, 220);
        private static readonly Color32 RestColor = new Color32(98, 178, 238, 255);
        private static readonly Color32 RestRing = new Color32(98, 178, 238, 90);
        private static readonly Color32 DangerColor = new Color32(238, 92, 88, 255);
        private static readonly Color32 DangerRing = new Color32(238, 92, 88, 95);
        private static readonly Color32 PerceptionRing = new Color32(255, 199, 112, 110);
        private static readonly Color32 MemoryMarker = new Color32(255, 214, 130, 220);

        private WorldSnapshot snapshot;
        private int? selectedId;

        public event Action<int?> AgentClicked;

        public void Present(WorldSnapshot state, int? selection)
        {
            snapshot = state;
            selectedId = selection;
            SetVerticesDirty();
        }

        public Vector2 GetAgentLocalPosition(WorldPosition position)
        {
            return Project(position, GetPlotRect());
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (snapshot == null || eventData.button != PointerEventData.InputButton.Left ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    rectTransform, eventData.position, eventData.pressEventCamera, out var point))
                return;

            Rect plot = GetPlotRect();
            int? nearest = null;
            float bestDistanceSquared = 14f * 14f;
            foreach (var agent in snapshot.Agents)
            {
                float distanceSquared = (Project(agent.Position, plot) - point).sqrMagnitude;
                if (distanceSquared < bestDistanceSquared)
                {
                    bestDistanceSquared = distanceSquared;
                    nearest = agent.Id;
                }
            }

            AgentClicked?.Invoke(nearest);
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect plot = GetPlotRect();
            AddRect(mesh, plot.xMin, plot.yMin, plot.width, plot.height, Field);
            for (int index = 1; index < 10; index++)
            {
                float fraction = index / 10f;
                AddRect(mesh, plot.xMin + fraction * plot.width, plot.yMin, 1, plot.height, Grid);
                AddRect(mesh, plot.xMin, plot.yMin + fraction * plot.height, plot.width, 1, Grid);
            }
            AddRect(mesh, plot.xMin, plot.yMin, plot.width, 2, Border);
            AddRect(mesh, plot.xMin, plot.yMax - 2, plot.width, 2, Border);
            AddRect(mesh, plot.xMin, plot.yMin, 2, plot.height, Border);
            AddRect(mesh, plot.xMax - 2, plot.yMin, 2, plot.height, Border);

            if (snapshot == null)
                return;

            float scaleX = plot.width / (float)snapshot.Width;
            float scaleY = plot.height / (float)snapshot.Height;

            // 1. Draw rest locations (actual world state)
            var restLocations = snapshot.RestLocations;
            for (int i = 0; i < restLocations.Count; i++)
            {
                var rest = restLocations[i];
                Vector2 center = Project(rest.Position, plot);
                AddEllipseRing(mesh, center, (float)rest.Radius * scaleX, (float)rest.Radius * scaleY, 20, 1.5f, RestRing, plot);
                AddRect(mesh, center.x - 5f, center.y - 5f, 10f, 10f, RestColor);
            }

            // 2. Draw food sources (actual world state)
            var foodSources = snapshot.FoodSources;
            for (int i = 0; i < foodSources.Count; i++)
            {
                var food = foodSources[i];
                Vector2 center = Project(food.Position, plot);
                AddRect(mesh, center.x - 7f, center.y - 7f, 14f, 14f, FoodEmpty);
                float ratio = food.MaxQuantity > 0 ? Mathf.Clamp01((float)(food.Quantity / food.MaxQuantity)) : 0f;
                if (ratio > 0.01f)
                {
                    float fillHeight = Mathf.Max(2f, 10f * ratio);
                    AddRect(mesh, center.x - 5f, center.y - 5f, 10f, fillHeight, FoodFill);
                }
            }

            // 2B. Draw fuel sources (actual world state)
            var fuelSources = snapshot.FuelSources;
            for (int i = 0; i < fuelSources.Count; i++)
            {
                var fuel = fuelSources[i];
                Vector2 center = Project(fuel.Position, plot);
                AddRect(mesh, center.x - 7f, center.y - 7f, 14f, 14f, FuelEmpty);
                float ratio = fuel.MaxQuantity > 0 ? Mathf.Clamp01((float)fuel.Quantity / fuel.MaxQuantity) : 0f;
                if (ratio > 0.01f)
                {
                    float fillHeight = Mathf.Max(2f, 10f * ratio);
                    AddRect(mesh, center.x - 5f, center.y - 5f, 10f, fillHeight, FuelFill);
                }
            }

            // 3. Draw danger sources (actual world state)
            var dangerSources = snapshot.DangerSources;
            for (int i = 0; i < dangerSources.Count; i++)
            {
                var danger = dangerSources[i];
                Vector2 center = Project(danger.Position, plot);
                AddEllipseRing(mesh, center, (float)danger.Radius * scaleX, (float)danger.Radius * scaleY, 24, 2f, DangerRing, plot);
                AddTriangle(mesh, center, 8f, DangerColor);
            }

            // 4. Draw agents
            float markerSize = snapshot.Agents.Count > 1000 ? 2f : 5.5f;
            AgentState? selectedAgent = null;
            Vector2 selectedPoint = default;
            foreach (var agent in snapshot.Agents)
            {
                Vector2 point = Project(agent.Position, plot);
                if (agent.Id == selectedId)
                {
                    selectedAgent = agent;
                    selectedPoint = point;
                }
                else
                {
                    Color32 tint = agent.CurrentAction == AgentActionType.Flee
                        ? AgentFlee
                        : (agent.CurrentAction == AgentActionType.Trade ? OfferBadge : Agent);
                    AddDiamond(mesh, point, markerSize, tint);
                    if (agent.ActiveOffer.IsValid && snapshot.Agents.Count <= 1000)
                        AddRect(mesh, point.x - 2f, point.y + markerSize + 2f, 4f, 4f, OfferBadge);
                }
            }

            // 5. Draw selected agent overlay: perception radius + remembered targets (agent knowledge)
            if (selectedAgent.HasValue)
            {
                var sel = selectedAgent.Value;
                AddEllipseRing(mesh, selectedPoint,
                    (float)sel.PerceptionRadius * scaleX,
                    (float)sel.PerceptionRadius * scaleY,
                    32, 1.5f, PerceptionRing, plot);

                IReadOnlyList<MemoryEntry> memories = snapshot.GetAgentMemory(sel.Id);
                for (int i = 0; i < memories.Count; i++)
                {
                    var mem = memories[i];
                    Vector2 memPoint = Project(mem.LastSeenPosition, plot);
                    AddCrosshair(mesh, memPoint, 7f, 1.8f, MemoryMarker);
                }

                AddDiamond(mesh, selectedPoint, 9f, Selected);
            }
        }

        private Rect GetPlotRect()
        {
            var area = rectTransform.rect;
            float availableWidth = Mathf.Max(0, area.width - 24);
            float availableHeight = Mathf.Max(0, area.height - 24);
            double aspect = snapshot == null ? 1 : snapshot.Width / snapshot.Height;
            float width = (float)Math.Min(availableWidth, availableHeight * aspect);
            float height = (float)Math.Min(availableHeight, availableWidth / aspect);
            return new Rect(area.center.x - width / 2, area.center.y - height / 2, width, height);
        }

        private Vector2 Project(WorldPosition position, Rect plot)
        {
            return new Vector2(
                plot.xMin + (float)(position.X / snapshot.Width) * plot.width,
                plot.yMin + (float)(position.Y / snapshot.Height) * plot.height);
        }

        private static void AddRect(VertexHelper mesh, float x, float y, float width, float height, Color32 tint)
        {
            AddQuad(mesh, new Vector2(x, y), new Vector2(x, y + height),
                new Vector2(x + width, y + height), new Vector2(x + width, y), tint);
        }

        private static void AddDiamond(VertexHelper mesh, Vector2 point, float size, Color32 tint)
        {
            AddQuad(mesh, point + Vector2.left * size, point + Vector2.up * size,
                point + Vector2.right * size, point + Vector2.down * size, tint);
        }

        private static void AddTriangle(VertexHelper mesh, Vector2 center, float size, Color32 tint)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(center + new Vector2(0f, size), tint, Vector2.zero);
            mesh.AddVert(center + new Vector2(size * 0.88f, -size * 0.7f), tint, Vector2.zero);
            mesh.AddVert(center + new Vector2(-size * 0.88f, -size * 0.7f), tint, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
        }

        private static void AddCrosshair(VertexHelper mesh, Vector2 center, float arm, float thickness, Color32 tint)
        {
            float half = thickness * 0.5f;
            AddRect(mesh, center.x - arm, center.y - half, arm * 2f, thickness, tint);
            AddRect(mesh, center.x - half, center.y - arm, thickness, arm * 2f, tint);
        }

        private static void AddEllipseRing(VertexHelper mesh, Vector2 center, float rx, float ry,
            int segments, float thickness, Color32 tint, Rect clip)
        {
            if (rx < 1f || ry < 1f)
                return;

            float half = thickness * 0.5f;
            float innerRx = Mathf.Max(0.5f, rx - half);
            float innerRy = Mathf.Max(0.5f, ry - half);
            float outerRx = rx + half;
            float outerRy = ry + half;

            for (int i = 0; i < segments; i++)
            {
                float a0 = (i / (float)segments) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)segments) * Mathf.PI * 2f;
                float c0 = Mathf.Cos(a0);
                float s0 = Mathf.Sin(a0);
                float c1 = Mathf.Cos(a1);
                float s1 = Mathf.Sin(a1);

                Vector2 p0 = ClampToRect(new Vector2(center.x + c0 * innerRx, center.y + s0 * innerRy), clip);
                Vector2 p1 = ClampToRect(new Vector2(center.x + c0 * outerRx, center.y + s0 * outerRy), clip);
                Vector2 p2 = ClampToRect(new Vector2(center.x + c1 * outerRx, center.y + s1 * outerRy), clip);
                Vector2 p3 = ClampToRect(new Vector2(center.x + c1 * innerRx, center.y + s1 * innerRy), clip);
                AddQuad(mesh, p0, p1, p2, p3, tint);
            }
        }

        private static Vector2 ClampToRect(Vector2 p, Rect clip)
        {
            return new Vector2(
                Mathf.Clamp(p.x, clip.xMin, clip.xMax),
                Mathf.Clamp(p.y, clip.yMin, clip.yMax));
        }

        private static void AddQuad(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color32 tint)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(a, tint, Vector2.zero);
            mesh.AddVert(b, tint, Vector2.zero);
            mesh.AddVert(c, tint, Vector2.zero);
            mesh.AddVert(d, tint, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
