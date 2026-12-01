using System;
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
        private static readonly Color32 Selected = new Color32(255, 199, 112, 255);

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

            float markerSize = snapshot.Agents.Count > 1000 ? 2f : 5f;
            Vector2? selectedPoint = null;
            foreach (var agent in snapshot.Agents)
            {
                Vector2 point = Project(agent.Position, plot);
                if (agent.Id == selectedId)
                    selectedPoint = point;
                else
                    AddDiamond(mesh, point, markerSize, Agent);
            }

            if (selectedPoint.HasValue)
                AddDiamond(mesh, selectedPoint.Value, 9f, Selected);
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
