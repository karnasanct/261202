using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using Game.Simulation.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Simulation.Unity
{
    [DefaultExecutionOrder(-50)]
    public sealed class R6World : MonoBehaviour
    {
        private enum MarkerKind { Agent, Food, Fuel, Rest, Danger }

        private sealed class Visual
        {
            public Transform Root;
            public Transform Stock;
            public Renderer Body;
            public Collider Pick;
            public Vector3 From;
            public Vector3 Target;
            public Vector3 Displacement;
            public bool Moved;
            public ResidentPresentation Character;
            public int Food;
        }

        public const int ScenarioSeed = 42;
        public const int ScenarioPopulation = 8;
        private const float InspectRange = 20f;
        public const float SceneScale = 0.6f;

        [SerializeField] private R6Observer observer;
        [SerializeField] private TMP_Text status;
        [SerializeField] private TMP_Text inspection;
        [SerializeField] private Material markerMaterial;
        [SerializeField] private R7Player playable;
        [SerializeField] private R8Host persistentHost;
        [SerializeField] private ResidentPresentation maleResident;
        [SerializeField] private ResidentPresentation femaleResident;

        private readonly Stopwatch clock = new Stopwatch();
        private readonly Stopwatch coreWatch = new Stopwatch();
        private readonly Stopwatch viewWatch = new Stopwatch();
        private MaterialPropertyBlock tint;
        private readonly StringBuilder details = new StringBuilder(384);
        private readonly Dictionary<(MarkerKind Kind, int Id), Visual> visuals = new Dictionary<(MarkerKind, int), Visual>();
        private readonly HashSet<(MarkerKind, int)> seen = new HashSet<(MarkerKind, int)>();
        private readonly List<(MarkerKind, int)> stale = new List<(MarkerKind, int)>();
        private (MarkerKind Kind, int Id)? selection;
        private SimulationRuntime runtime;
        private WorldSnapshot state;
        private TimeSpan previousTime;
        private double blendStart;
        private double blendDuration = 0.1;
        private double coreMs;
        private double viewMs;
        private long lastBacklog = -1;
        private Camera eyeCamera;
        private Renderer[] ownRenderers;
        private bool renderingEye;

        public int? SelectedAgentId => selection.HasValue && selection.Value.Kind == MarkerKind.Agent
            ? selection.Value.Id : (int?)null;
        public int VisualCount => visuals.Count;
        public long Tick => state.Tick;
        public int Speed => runtime.Speed;
        internal bool IsSettlement => persistentHost != null && persistentHost.Settlement;
        internal static Vector3 ToScene(SurfacePose pose) => new Vector3(pose.Point.X, pose.Point.Y, pose.Point.Z);
        public bool IsRunning => runtime.IsRunning;
        public Vector2 GroundSize => new Vector2((float)state.Width * SceneScale, (float)state.Height * SceneScale);

        public static Vector3 ToGround(WorldPosition position, float scale) =>
            new Vector3((float)(position.X * scale), 0f, (float)(position.Y * scale));

        public WorldSnapshot CaptureWorld() => runtime.GetSnapshot();

        public void BindResidentPresentation(ResidentPresentation male, ResidentPresentation female)
        {
            maleResident = male;
            femaleResident = female;
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += BeginEye;
            RenderPipelineManager.endCameraRendering += EndEye;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeginEye;
            RenderPipelineManager.endCameraRendering -= EndEye;
            ClearNpcEye();
        }

        internal bool TryGetNpcEye(int id, out Vector3 position, out Quaternion facing)
        {
            position = default;
            facing = Quaternion.identity;
            if (!visuals.TryGetValue((MarkerKind.Agent, id), out var visual))
                return false;
            eyeCamera = playable.ViewCamera;
            ownRenderers = visual.Character != null ? visual.Character.Renderers : new[] { visual.Body };
            position = visual.Root.position + Vector3.up * 1.55f;
            facing = visual.Character != null ? visual.Character.Facing : visual.Root.rotation;
            return true;
        }

        internal void ClearNpcEye()
        {
            SetEyeHidden(false);
            eyeCamera = null;
            ownRenderers = null;
        }

        private void BeginEye(ScriptableRenderContext context, Camera camera)
        {
            if (camera == eyeCamera)
                SetEyeHidden(true);
        }

        private void EndEye(ScriptableRenderContext context, Camera camera)
        {
            if (camera == eyeCamera)
                SetEyeHidden(false);
        }

        private void SetEyeHidden(bool hidden)
        {
            if (renderingEye == hidden)
                return;
            renderingEye = hidden;
            if (ownRenderers != null)
                foreach (var renderer in ownRenderers)
                    if (renderer != null)
                        renderer.forceRenderingOff = hidden;
        }

        internal bool TryGetPresentedNpc(int id, out AgentState npc, out bool moved)
        {
            moved = false;
            npc = default;
            if (!visuals.TryGetValue((MarkerKind.Agent, id), out var visual))
                return false;
            foreach (var agent in state.Agents)
            {
                if (agent.Id != id)
                    continue;
                npc = agent;
                moved = visual.Moved;
                return true;
            }
            return false;
        }

        public bool TryGetAgentVisual(int id, out Transform instance)
        {
            bool found = visuals.TryGetValue((MarkerKind.Agent, id), out var visual);
            instance = found ? visual.Root : null;
            return found;
        }

        public void Bind(R6Observer researchObserver, TMP_Text telemetry, TMP_Text selected, Material material)
        {
            observer = researchObserver;
            status = telemetry;
            inspection = selected;
            markerMaterial = material;
        }

        public void BindPlayer(R7Player player) => playable = player;
        public void BindHost(R8Host host) => persistentHost = host;

        private void Awake()
        {
            tint = new MaterialPropertyBlock();
            var world = persistentHost != null ? persistentHost.World
                : playable != null ? SimulationWorld.CreatePlayable(ScenarioSeed, ScenarioPopulation)
                : SimulationWorld.CreateRenewable(ScenarioSeed, ScenarioPopulation);
            runtime = persistentHost != null ? persistentHost.Runtime : new SimulationRuntime(world);
            if (playable != null)
            {
                playable.Initialize(this, world);
                if (persistentHost == null)
                    runtime.Run();
            }
            clock.Start();
            Publish(true);
        }

        private void Update()
        {
            if (persistentHost != null)
            {
                bool restored = runtime != persistentHost.Runtime;
                if (restored)
                {
                    runtime = persistentHost.Runtime;
                    if (playable != null)
                        playable.Initialize(this, persistentHost.World);
                }
                if (restored || state.Tick != persistentHost.World.Tick ||
                    state.AbsentTraveler.HasValue == persistentHost.World.IsTravelerPresent)
                    Publish(restored);
            }
            else if (runtime.IsRunning)
                Advance(ReadElapsed());
            else
                previousTime = clock.Elapsed;

            float progress = Mathf.Clamp01((float)((clock.Elapsed.TotalSeconds - blendStart) / blendDuration));
            foreach (var entry in visuals)
                if (entry.Key.Kind == MarkerKind.Agent && entry.Value.From != entry.Value.Target)
                    entry.Value.Root.localPosition = Vector3.LerpUnclamped(entry.Value.From, entry.Value.Target, progress);
        }

        // Explicit elapsed input lets verification drive the same scheduler as the live adapter.
        public int Advance(TimeSpan elapsed)
        {
            if (persistentHost != null)
                return 0;
            coreWatch.Restart();
            int processed = runtime.Advance(elapsed);
            coreWatch.Stop();
            if (processed > 0)
            {
                coreMs = coreWatch.Elapsed.TotalMilliseconds / processed;
                Publish(false);
            }
            else if (playable == null && lastBacklog != runtime.Backlog)
            {
                RefreshStatus();
            }
            return processed;
        }

        public void TogglePlayback()
        {
            if (playable != null)
                return;
            if (runtime.IsRunning)
            {
                runtime.Accrue(ReadElapsed());
                runtime.Pause();
            }
            else
            {
                previousTime = clock.Elapsed;
                runtime.Run();
            }
            RefreshStatus();
        }

        public void SetSpeed(int speed)
        {
            if (playable != null)
                return;
            runtime.Accrue(ReadElapsed());
            runtime.SetSpeed(speed);
            RefreshStatus();
        }

        public bool Step()
        {
            coreWatch.Restart();
            bool stepped = runtime.StepOnce();
            coreWatch.Stop();
            if (!stepped)
                return false;
            coreMs = coreWatch.Elapsed.TotalMilliseconds;
            Publish(false);
            return true;
        }

        public void ResetWorld()
        {
            if (playable != null)
                return;
            runtime.Reset();
            selection = null;
            observer.ResetPose();
            previousTime = clock.Elapsed;
            coreMs = 0;
            Publish(true);
        }

        public bool Inspect(Ray ray)
        {
            if (playable != null)
                return false;
            selection = null;
            Physics.SyncTransforms();
            if (Physics.Raycast(ray, out var hit, InspectRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
            {
                foreach (var entry in visuals)
                {
                    if (entry.Value.Pick != hit.collider)
                        continue;
                    selection = entry.Key;
                    break;
                }
            }
            state = runtime.GetPresentationSnapshot(SelectedAgentId);
            RefreshInspection();
            return selection.HasValue;
        }

        internal (WorldEntityKind Kind, int Id) AimAt(Ray ray)
        {
            Physics.SyncTransforms();
            if (!Physics.Raycast(ray, out var hit, InspectRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide))
                return default;
            foreach (var entry in visuals)
            {
                if (entry.Value.Pick != hit.collider)
                    continue;
                var kind = entry.Key.Kind switch
                {
                    MarkerKind.Agent => WorldEntityKind.Peer,
                    MarkerKind.Food => WorldEntityKind.Food,
                    MarkerKind.Fuel => WorldEntityKind.Fuel,
                    MarkerKind.Rest => WorldEntityKind.Rest,
                    _ => WorldEntityKind.None
                };
                var range = kind == WorldEntityKind.Peer ? SimulationWorld.AuthoritativeBarterRange
                    : kind == WorldEntityKind.Rest ? SimulationWorld.DefaultRestRadius
                    : SimulationWorld.AuthoritativeInteractionRange;
                if (IsSettlement)
                {
                    if (kind == WorldEntityKind.Rest)
                        range = 2.5;
                    return persistentHost.World.CanInteractInSettlement(playable.State.Id, kind, entry.Key.Id, range)
                        ? (kind, entry.Key.Id) : default;
                }
                var offset = entry.Value.Target - ToGround(playable.State.Position, SceneScale);
                return offset.sqrMagnitude <= range * range * SceneScale * SceneScale ? (kind, entry.Key.Id) : default;
            }
            return default;
        }

        public bool ToggleInspectedRenewal() => Intervene(false);

        public bool DepleteInspectedSite() => Intervene(true);

        private bool Intervene(bool deplete)
        {
            if (playable != null || !selection.HasValue || !visuals.TryGetValue(selection.Value, out var visual) ||
                (visual.Root.position - observer.ViewCamera.transform.position).sqrMagnitude > InspectRange * InspectRange)
                return false;
            var key = selection.Value;
            ResourceKind kind;
            if (key.Kind == MarkerKind.Food) kind = ResourceKind.Food;
            else if (key.Kind == MarkerKind.Fuel) kind = ResourceKind.Fuel;
            else return false;

            foreach (var site in state.SourceOperations)
            {
                if (site.Kind != kind || site.Id != key.Id)
                    continue;
                bool changed = deplete ? runtime.DepleteSource(kind, key.Id)
                    : runtime.SetRenewalSuspended(kind, key.Id, !site.Suspended);
                if (!changed)
                    return false;
                Publish(false);
                return true;
            }
            return false;
        }

        private TimeSpan ReadElapsed()
        {
            var now = clock.Elapsed;
            var delta = now - previousTime;
            previousTime = now;
            return delta;
        }

        private void Publish(bool snap)
        {
            viewWatch.Restart();
            var previous = state;
            state = runtime.GetPresentationSnapshot(SelectedAgentId);
            SynchronizeVisuals(snap, previous);
            if (playable != null)
            {
                playable.Present(snap, state);
                return;
            }
            if (selection.HasValue && !visuals.ContainsKey(selection.Value))
                selection = null;
            RefreshInspection();
            viewWatch.Stop();
            viewMs = viewWatch.Elapsed.TotalMilliseconds;
            RefreshStatus();
        }

        private void SynchronizeVisuals(bool snap, WorldSnapshot previous)
        {
            seen.Clear();
            foreach (var agent in state.Agents)
            {
                if (playable != null && agent.Id == playable.State.Id)
                    continue;
                Color color = agent.CurrentAction switch
                {
                    AgentActionType.Flee => new Color(1f, 0.32f, 0.31f),
                    AgentActionType.Trade or AgentActionType.ApproachPeer => new Color(1f, 0.74f, 0.28f),
                    AgentActionType.Rest => new Color(0.46f, 0.63f, 1f),
                    AgentActionType.GatherFood or AgentActionType.GatherFuel => new Color(0.59f, 0.91f, 0.40f),
                    AgentActionType.EatFromInventory => new Color(0.91f, 0.63f, 0.96f),
                    _ => new Color(0.23f, 0.77f, 0.72f)
                };
                Present(MarkerKind.Agent, agent.Id, agent.Position, color, snap);
                if (IsSettlement && visuals.TryGetValue((MarkerKind.Agent, agent.Id), out var visual))
                {
                    bool gathered = !snap && previous != null && state.Tick == previous.Tick + 1 &&
                        agent.CurrentAction == AgentActionType.GatherFood && agent.Inventory.Food > visual.Food &&
                        state.Ledger.FoodHarvested > previous.Ledger.FoodHarvested &&
                        state.Ledger.CompletedTrades == previous.Ledger.CompletedTrades;
                    visual.Food = agent.Inventory.Food;
                    if (visual.Character != null)
                    {
                        float seconds = snap || previous == null ? 0 :
                            (state.Tick - previous.Tick) / (float)persistentHost.World.TicksPerSecond;
                        visual.Character.Present(visual.Displacement, seconds, gathered, snap);
                    }
                }
            }

            foreach (var site in state.FoodSources)
                Present(MarkerKind.Food, site.Id, site.Position, new Color(0.36f, 0.76f, 0.38f),
                    true, (float)(site.Quantity / site.MaxQuantity));
            foreach (var site in state.FuelSources)
                Present(MarkerKind.Fuel, site.Id, site.Position, new Color(0.92f, 0.55f, 0.22f),
                    true, (float)site.Quantity / site.MaxQuantity);
            foreach (var site in state.RestLocations)
                if (!IsSettlement || site.Id >= 100)
                    Present(MarkerKind.Rest, site.Id, site.Position, new Color(0.31f, 0.55f, 0.91f), true);
            foreach (var site in state.DangerSources)
                Present(MarkerKind.Danger, site.Id, site.Position, new Color(0.91f, 0.24f, 0.25f), true);

            stale.Clear();
            foreach (var entry in visuals)
                if (!seen.Contains(entry.Key))
                    stale.Add(entry.Key);
            foreach (var key in stale)
            {
                var root = visuals[key].Root.gameObject;
                root.SetActive(false);
                Destroy(root);
                visuals.Remove(key);
            }
            blendStart = clock.Elapsed.TotalSeconds;
            blendDuration = 0.1 / runtime.Speed;
        }

        private void Present(MarkerKind kind, int id, WorldPosition position, Color color, bool snap, float stock = 1f)
        {
            var key = (kind, id);
            var target = IsSettlement ? kind == MarkerKind.Agent
                ? ToScene(persistentHost.World.GetSettlementPose(id))
                : ToScene(persistentHost.World.GetSettlementAnchor(ToEntity(kind), id))
                : ToGround(position, SceneScale);
            seen.Add(key);
            if (!visuals.TryGetValue(key, out var visual))
            {
                visual = CreateVisual(kind, id);
                visuals.Add(key, visual);
                snap = true;
            }
            if (snap)
                visual.Root.localPosition = target;
            visual.Moved = !snap && (target - visual.Target).sqrMagnitude > 0.000001f;
            visual.Displacement = snap ? Vector3.zero : target - visual.Target;
            if (kind == MarkerKind.Agent && visual.Character == null && IsSettlement)
            {
                var horizontal = Vector3.ProjectOnPlane(visual.Displacement, Vector3.up);
                if (horizontal.sqrMagnitude > 0.000001f)
                    visual.Root.rotation = Quaternion.LookRotation(horizontal);
            }
            visual.From = visual.Root.localPosition;
            visual.Target = target;

            if (kind == MarkerKind.Food || kind == MarkerKind.Fuel)
            {
                var resource = kind == MarkerKind.Food ? ResourceKind.Food : ResourceKind.Fuel;
                foreach (var operation in state.SourceOperations)
                    if (operation.Kind == resource && operation.Id == id && (operation.Suspended || operation.Disabled))
                        color *= 0.48f;
                float width = IsSettlement ? 0.42f : 0.85f;
                float height = IsSettlement ? 0.55f : 1.75f;
                visual.Stock.localScale = new Vector3(width, Mathf.Max(0.03f, stock * height), width);
                visual.Stock.localPosition = Vector3.up * ((IsSettlement ? 0.10f : 0.18f) + visual.Stock.localScale.y * 0.5f);
            }

            tint.SetColor("_BaseColor", color);
            visual.Body.SetPropertyBlock(tint);
        }

        private Visual CreateVisual(MarkerKind kind, int id)
        {
            var root = new GameObject($"{kind} {id}").transform;
            root.SetParent(transform, false);
            bool agent = kind == MarkerKind.Agent;
            bool source = kind == MarkerKind.Food || kind == MarkerKind.Fuel;
            var body = GameObject.CreatePrimitive(agent ? PrimitiveType.Capsule : PrimitiveType.Cube);
            body.transform.SetParent(root, false);
            float residentWidth = IsSettlement ? 0.47f : 0.65f;
            float markerWidth = IsSettlement ? 0.75f : 1.8f;
            body.transform.localScale = agent ? new Vector3(residentWidth, 0.85f, residentWidth)
                : source ? Vector3.one : new Vector3(markerWidth, kind == MarkerKind.Rest ? 0.48f : 1.5f, markerWidth);
            body.transform.localPosition = Vector3.up * (agent ? 0.85f : body.transform.localScale.y * 0.5f);
            var renderer = body.GetComponent<Renderer>();
            renderer.sharedMaterial = markerMaterial;
            var collider = body.GetComponent<Collider>();
            collider.isTrigger = true;
            if (source)
            {
                // The pedestal stays pickable when renewable stock is empty.
                var pedestal = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pedestal.transform.SetParent(root, false);
                pedestal.transform.localPosition = Vector3.up * (IsSettlement ? 0.05f : 0.1f);
                pedestal.transform.localScale = IsSettlement ? new Vector3(0.65f, 0.1f, 0.65f)
                    : new Vector3(1.35f, 0.2f, 1.35f);
                pedestal.GetComponent<Renderer>().sharedMaterial = markerMaterial;
                collider.enabled = false;
                collider = root.gameObject.AddComponent<BoxCollider>();
                ((BoxCollider)collider).center = new Vector3(0, IsSettlement ? 0.35f : 0.65f, 0);
                ((BoxCollider)collider).size = IsSettlement ? new Vector3(0.76f, 0.7f, 0.76f)
                    : new Vector3(1.45f, 1.3f, 1.45f);
                collider.isTrigger = true;
                pedestal.GetComponent<Collider>().enabled = false;
            }
            var visual = new Visual { Root = root, Body = renderer, Pick = collider, Stock = source ? body.transform : null };
            if (agent && IsSettlement)
            {
                var prefab = (id & 1) == 0 ? femaleResident : maleResident;
                if (prefab != null)
                {
                    visual.Character = Instantiate(prefab, root, false);
                    renderer.enabled = false;
                }
            }
            return visual;
        }

        private static WorldEntityKind ToEntity(MarkerKind kind) => kind switch
        {
            MarkerKind.Food => WorldEntityKind.Food,
            MarkerKind.Fuel => WorldEntityKind.Fuel,
            MarkerKind.Rest => WorldEntityKind.Rest,
            _ => WorldEntityKind.Danger
        };

        private void RefreshStatus()
        {
            var l = state.Ledger;
            lastBacklog = runtime.Backlog;
            status.text = FormattableString.Invariant(
                $"RENEWABLE RESEARCH  /  SEED {state.Seed}\n{(runtime.IsRunning ? "RUNNING" : "PAUSED")}   {runtime.Speed}x   TICK {state.Tick}   POP {state.Agents.Count}   BACKLOG {lastBacklog}\nCORE {coreMs:F2} ms/tick   VIEW SYNC {viewMs:F2} ms/update\nRenewed F/W {l.NaturalFoodRegrowth}/{l.NaturalFuelRegrowth}   Used {l.FoodConsumed}/{l.FuelConsumed}\nTrade OK/refused {l.CompletedTrades}/{l.RefusedTrades}   Ledger F/W {(state.VerifyConservation(out double f, out int w) ? $"{f:G}/{w}" : "CHECK")}");
        }

        private void RefreshInspection()
        {
            if (!selection.HasValue)
            {
                inspection.text = "INSPECT\nAim at an agent or site and press E (or click with cursor free).\nResearch commands never enter NPC perception.";
                return;
            }
            var key = selection.Value;
            if (key.Kind == MarkerKind.Agent)
            {
                var agent = state.Agents.First(item => item.Id == key.Id);
                details.Clear();
                details.Append(FormattableString.Invariant(
                    $"AGENT {agent.Id:00}  /  {agent.CurrentAction}\nWorld truth: X {agent.Position.X:F1}  Y {agent.Position.Y:F1}\nHunger {agent.Needs.Hunger:F2}  Fatigue {agent.Needs.Fatigue:F2}\nInventory: F {agent.Inventory.Food}  W {agent.Inventory.Fuel}\nBeliefs: {agent.MemoryCount} remembered | Safety {agent.Needs.PerceivedSafety:F2}\n{agent.Decision.Reason}"));
                foreach (var belief in state.GetAgentMemory(agent.Id).Take(3))
                    details.Append(FormattableString.Invariant($"\n  {belief.Kind} {belief.EntityId} @ {belief.LastSeenPosition.X:F0},{belief.LastSeenPosition.Y:F0} (t{belief.LastObservedTick})"));
                inspection.text = details.ToString();
                return;
            }

            foreach (var site in state.SourceOperations)
            {
                if (site.Id != key.Id ||
                    !(key.Kind == MarkerKind.Food && site.Kind == ResourceKind.Food ||
                      key.Kind == MarkerKind.Fuel && site.Kind == ResourceKind.Fuel))
                    continue;
                bool food = site.Kind == ResourceKind.Food;
                double stock = food ? state.FoodSources.First(item => item.Id == key.Id).Quantity
                    : state.FuelSources.First(item => item.Id == key.Id).Quantity;
                double capacity = food ? state.FoodSources.First(item => item.Id == key.Id).MaxQuantity
                    : state.FuelSources.First(item => item.Id == key.Id).MaxQuantity;
                string condition = site.Disabled ? "Access disabled" : site.Suspended ? "Renewal suspended" : "Renewal active";
                inspection.text = FormattableString.Invariant(
                    $"WORLD TRUTH / {site.Kind} {site.Id}\nStock {stock:G}/{capacity:G}   {condition}\n+1 per {site.Interval} eligible ticks\nResearch debug (nearby only)\nX  Toggle renewal    Z  Deplete stock");
                return;
            }
            inspection.text = $"WORLD TRUTH / {key.Kind} {key.Id}";
        }
    }
}
