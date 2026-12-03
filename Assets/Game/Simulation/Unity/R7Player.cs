using Game.Simulation.Core;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game.Simulation.Unity
{
    // The host advances first, then R6World updates visible markers, then input aims at that frame.
    [DefaultExecutionOrder(-40)]
    public sealed class R7Player : MonoBehaviour
    {
        [SerializeField] private Camera viewCamera;
        [SerializeField] private TMP_Text status;
        [SerializeField] private TMP_Text context;
        [SerializeField] private R8Host host;
        [SerializeField] private GameObject travelerControls;
        [SerializeField] private CognitiveResearchInspector cognitiveInspector;
        [SerializeField, Range(0.1f, SimulationWorld.SettlementPlayerSpeedLimit)]
        private float settlementWalkMetresPerSecond = 2.5f;
        [SerializeField, Range(0.1f, SimulationWorld.SettlementPlayerSpeedLimit)]
        private float settlementRunMetresPerSecond = 4.5f;
        private SimulationWorld world;
        private R6World view;
        private bool inventoryOpen;
        private bool foodSelected = true;
        private float pitch;
        private float blendStart;
        private Vector3 from;
        private Vector3 destination;
        private (WorldEntityKind Kind, int Id) target;
        private TradeOffer shownOffer;
        private bool observing;
        private Quaternion travelRotation;
        private string lifecycleFeedback = "";
        private int ownerIndex;
        private int peerIndex = 1;
        private HelpOffer shownHelp;
        private bool showLocalNpcResearch;
        private int experiencedNpc;
        private Vector3 travelerCameraOffset;
        private Quaternion experienceFacing;
        public int ExperiencedNpc => experiencedNpc;

        public AgentState State => world.Player;
        public bool InventoryOpen => inventoryOpen;
        public Camera ViewCamera => viewCamera;

        public void Bind(Camera camera, TMP_Text telemetry, TMP_Text interaction)
        {
            viewCamera = camera;
            status = telemetry;
            context = interaction;
        }

        public void BindLifecycle(R8Host persistentHost) => host = persistentHost;
        public void BindTravelerControls(GameObject controls) => travelerControls = controls;

        internal void Initialize(R6World presenter, SimulationWorld simulation)
        {
            EndNpcExperience();
            view = presenter;
            world = simulation;
            travelerCameraOffset = viewCamera.transform.localPosition;
        }

        internal void Present(bool snap, WorldSnapshot snapshot)
        {
            var state = State;
            if (host != null && !world.IsTravelerPresent)
            {
                if (!observing)
                {
                    travelRotation = transform.rotation;
                    observing = true;
                    inventoryOpen = false;
                    SetCursor(false);
                }
                destination = world.IsSettlement ? new Vector3(500, 96, 650) : new Vector3(30, 45, 6);
                from = transform.position = destination;
                transform.rotation = Quaternion.identity;
                viewCamera.transform.localRotation = Quaternion.Euler(57, 0, 0);
                status.text = $"RESEARCH OBSERVATION   TICK {world.Tick}   1x\n" +
                    $"NPCs {snapshot.Agents.Count}   Site food {snapshot.FoodSources.Sum(s => s.Quantity):F0}" +
                    $"   Fuel {snapshot.FuelSources.Sum(s => s.Quantity)}\n" +
                    $"Trades {snapshot.Ledger.CompletedTrades}   K  Return";
                context.text = $"TRAVELER {state.Id:00} ABSENT\n" +
                    $"Frozen position {state.Position.X:F1}, {state.Position.Y:F1}\n" +
                    $"Hunger {state.Needs.Hunger:P0}   Fatigue {state.Needs.Fatigue:P0}\n" +
                    $"Pack: food {state.Inventory.Food}, fuel {state.Inventory.Fuel}\n" +
                    (string.IsNullOrEmpty(lifecycleFeedback) ? host.Feedback : lifecycleFeedback);
                if (host.Social)
                    ShowSocialResearch(snapshot);
                if (world.IsSettlement)
                    status.text += "\nF3 NPC Experience";
                return;
            }
            if (observing)
            {
                observing = false;
                transform.rotation = travelRotation;
                viewCamera.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
                snap = true;
            }
            destination = world.IsSettlement ? R6World.ToScene(world.GetSettlementPose(state.Id))
                : R6World.ToGround(state.Position, R6World.SceneScale);
            if (snap)
                transform.position = destination;
            from = transform.position;
            blendStart = Time.unscaledTime;
            status.text = $"PLAYER {state.Id:00}   TICK {world.Tick}   1x\n" +
                $"Hunger {state.Needs.Hunger:P0}    Fatigue {state.Needs.Fatigue:P0}\n" +
                (world.PlayerSettlementResting ? "Resting   X or move to stop"
                    : world.PlayerActionTicksRemaining > 0
                    ? $"Working... {world.PlayerActionTicksRemaining / (float)world.TicksPerSecond:F1}s remaining"
                    : world.PlayerFeedback) +
                (host != null ? "\n" + (string.IsNullOrEmpty(lifecycleFeedback) ? host.Feedback : lifecycleFeedback) : "");
            if (host != null && host.Social && world.SocialFeedback.Length > 0)
                status.text += "\n" + world.SocialFeedback;
            if (world.IsSettlement)
                status.text += "\nF3 NPC Experience";
        }

        private void Update()
        {
            if (world == null)
                return;
            transform.position = Vector3.Lerp(from, destination,
                (Time.unscaledTime - blendStart) * world.TicksPerSecond);
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (world.IsSettlement && keyboard != null && keyboard.f3Key.wasPressedThisFrame)
            {
                if (experiencedNpc != 0)
                    EndNpcExperience();
                else
                    BeginNpcExperience(target.Kind == WorldEntityKind.Peer ? target.Id : 0);
                return;
            }
            if (experiencedNpc != 0)
            {
                if (keyboard != null && keyboard.pageUpKey.wasPressedThisFrame)
                    SelectNpc(1);
                else if (keyboard != null && keyboard.pageDownKey.wasPressedThisFrame)
                    SelectNpc(-1);
                if (cognitiveInspector != null)
                    cognitiveInspector.ReadInput(keyboard, mouse, host);
                PresentNpcExperience();
                return;
            }
            if (keyboard == null)
            {
                world.SetPlayerMovement(default);
                if (world.IsTravelerPresent)
                    UpdateContext();
                return;
            }

            if (host != null)
            {
                if (keyboard.f5Key.wasPressedThisFrame)
                {
                    host.Save();
                    lifecycleFeedback = "";
                }
                else if (keyboard.f9Key.wasPressedThisFrame)
                {
                    host.Load();
                    lifecycleFeedback = "";
                    return;
                }
                else if (host.Social && !host.Settlement && keyboard.f10Key.wasPressedThisFrame)
                {
                    host.ImportR8();
                    lifecycleFeedback = "";
                    return;
                }
                if (!world.IsTravelerPresent)
                {
                    if (keyboard.kKey.wasPressedThisFrame)
                        world.TryReturn(out lifecycleFeedback);
                    if (host.Social)
                    {
                        if (keyboard.leftArrowKey.wasPressedThisFrame) ownerIndex++;
                        if (keyboard.rightArrowKey.wasPressedThisFrame) peerIndex++;
                    }
                    return;
                }
            }

            if (keyboard.escapeKey.wasPressedThisFrame)
                SetCursor(false);
            else if (keyboard.tabKey.wasPressedThisFrame)
                SetCursor(Cursor.lockState != CursorLockMode.Locked);
            if (keyboard.iKey.wasPressedThisFrame)
                ToggleInventory();
            if (world.IsSettlement && keyboard.f2Key.wasPressedThisFrame)
                showLocalNpcResearch = !showLocalNpcResearch;

            bool locked = Cursor.lockState == CursorLockMode.Locked;
            Vector3 motion = Vector3.zero;
            if (locked && !inventoryOpen)
            {
                if (mouse != null)
                {
                    Vector2 look = mouse.delta.ReadValue() * 0.12f;
                    transform.Rotate(0, look.x, 0);
                    pitch = Mathf.Clamp(pitch - look.y, -85, 85);
                    viewCamera.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
                }

                var local = new Vector3(Axis(keyboard.dKey.isPressed, keyboard.aKey.isPressed), 0,
                    Axis(keyboard.wKey.isPressed, keyboard.sKey.isPressed));
                motion = transform.TransformDirection(local.normalized);
            }
            bool running = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
            double step = world.IsSettlement
                ? Mathf.Clamp(running ? settlementRunMetresPerSecond : settlementWalkMetresPerSecond,
                    0.1f, SimulationWorld.SettlementPlayerSpeedLimit) / world.TicksPerSecond
                : 0.65;
            world.SetPlayerMovement(new WorldPosition(motion.x * step, motion.z * step));
            if (host != null && keyboard.lKey.wasPressedThisFrame)
            {
                world.TryDepart(out lifecycleFeedback);
                return;
            }

            UpdateContext();

            if (keyboard.xKey.wasPressedThisFrame)
                world.QueuePlayerCommand(PlayerCommand.Cancel);
            else if (inventoryOpen)
            {
                if (keyboard.digit1Key.wasPressedThisFrame) foodSelected = true;
                if (keyboard.digit2Key.wasPressedThisFrame) foodSelected = false;
                if (foodSelected && keyboard.fKey.wasPressedThisFrame)
                    EatSelected();
                if (keyboard.digit1Key.wasPressedThisFrame || keyboard.digit2Key.wasPressedThisFrame)
                    UpdateContext();
            }
            else if (locked)
            {
                if (keyboard.eKey.wasPressedThisFrame)
                {
                    var command = target.Kind switch
                    {
                        WorldEntityKind.Food => PlayerCommand.GatherFood,
                        WorldEntityKind.Fuel => PlayerCommand.GatherFuel,
                        WorldEntityKind.Rest => PlayerCommand.Rest,
                        _ => PlayerCommand.None
                    };
                    world.QueuePlayerCommand(command, target.Id);
                }
                else if (target.Kind == WorldEntityKind.Peer)
                {
                    if (keyboard.qKey.wasPressedThisFrame) world.QueuePlayerCommand(PlayerCommand.ProposeFood, target.Id);
                    else if (keyboard.gKey.wasPressedThisFrame) world.QueuePlayerCommand(PlayerCommand.ProposeFuel, target.Id);
                    else if (shownOffer.IsValid && keyboard.yKey.wasPressedThisFrame)
                        world.QueuePlayerCommand(PlayerCommand.Accept, target.Id, shownOffer.OfferId);
                    else if (shownOffer.IsValid && keyboard.nKey.wasPressedThisFrame)
                        world.QueuePlayerCommand(PlayerCommand.Refuse, target.Id, shownOffer.OfferId);
                    else if (host != null && host.Social)
                    {
                        if (keyboard.bKey.wasPressedThisFrame) world.CommunicateHelp(HelpKind.RequestFood, target.Id);
                        else if (keyboard.vKey.wasPressedThisFrame) world.CommunicateHelp(HelpKind.OfferFood, target.Id);
                        else if (shownHelp.Id > 0 && keyboard.hKey.wasPressedThisFrame)
                            world.ReplyToHelp(target.Id, shownHelp.Id, true);
                        else if (shownHelp.Id > 0 && keyboard.jKey.wasPressedThisFrame)
                            world.ReplyToHelp(target.Id, shownHelp.Id, false);
                    }
                }
            }
        }

        private void BeginNpcExperience(int id)
        {
            world.SetPlayerMovement(default);
            inventoryOpen = false;
            SetCursor(false);
            experiencedNpc = id;
            if (experiencedNpc == 0)
                SelectNpc(1);
            if (travelerControls != null)
                travelerControls.SetActive(experiencedNpc == 0);
            experienceFacing = Quaternion.identity;
            PresentNpcExperience();
        }

        private void SelectNpc(int direction)
        {
            int count = SettlementScenario.ResidentCount;
            int next = experiencedNpc;
            for (int i = 0; i < count; ++i)
            {
                next = (next - 1 + direction + count) % count + 1;
                if (view.TryGetAgentVisual(next, out _))
                {
                    experiencedNpc = next;
                    return;
                }
            }
            EndNpcExperience();
        }

        private void PresentNpcExperience()
        {
            if (!view.TryGetNpcEye(experiencedNpc, out var eye, out var facing) ||
                !view.TryGetPresentedNpc(experiencedNpc, out var npc, out _))
            {
                EndNpcExperience();
                return;
            }
            experienceFacing = Quaternion.RotateTowards(experienceFacing, facing, 540f * Time.unscaledDeltaTime);
            viewCamera.transform.SetPositionAndRotation(eye, experienceFacing);
            status.text = $"NPC EXPERIENCE  {npc.Id:00}   TICK {world.Tick}\nRead-only    F3 Return    Page Up / Down Resident";
            if (cognitiveInspector != null && world.ResearchMode != CognitiveResearchMode.Off)
            {
                context.text = "";
                status.text = $"NPC {npc.Id:00}   t{world.Tick}\nF3 Return   Page Up / Down Resident";
                cognitiveInspector.Present(world, npc, host);
                return;
            }
            var observed = world.GetAgentMemory(npc.Id).Where(entry => entry.LastObservedTick == world.Tick)
                .Select(entry => $"{entry.Kind} {entry.EntityId}");
            context.text = $"{npc.CurrentAction}   Hunger {npc.Needs.Hunger:P0}   Fatigue {npc.Needs.Fatigue:P0}\n" +
                "Recorded this tick (Core): " + string.Join(", ", observed) +
                "\nCamera view uses realized facing.";
        }

        private void EndNpcExperience()
        {
            if (experiencedNpc == 0)
                return;
            experiencedNpc = 0;
            if (cognitiveInspector != null)
                cognitiveInspector.Hide();
            if (travelerControls != null)
                travelerControls.SetActive(true);
            view.ClearNpcEye();
            viewCamera.transform.localPosition = travelerCameraOffset;
            viewCamera.transform.localRotation = Quaternion.Euler(observing ? 57f : pitch, 0, 0);
            SetCursor(false);
        }

        public void ToggleInventory()
        {
            if (!world.IsTravelerPresent)
                return;
            inventoryOpen = !inventoryOpen;
            UpdateContext();
        }

        public bool EatSelected() => inventoryOpen && foodSelected && world.QueuePlayerCommand(PlayerCommand.Eat);

        private void UpdateContext()
        {
            if (inventoryOpen)
            {
                var inventory = State.Inventory;
                context.text = $"YOUR PACK   {inventory.Total}/{inventory.Capacity}\n" +
                    $"{(foodSelected ? ">" : " ")} 1  Food ×{inventory.Food}\n" +
                    $"{(!foodSelected ? ">" : " ")} 2  Fuel ×{inventory.Fuel}\n" +
                    (foodSelected ? "F  Eat selected food" : world.IsSettlement ? "Fuel can be traded."
                        : "Fuel is used when resting if sufficiently tired.") +
                    "\nI  Close pack";
                return;
            }

            target = view.AimAt(viewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f)));
            shownOffer = target.Kind == WorldEntityKind.Peer ? world.GetNearbyOffer(target.Id) : TradeOffer.None;
            shownHelp = target.Kind == WorldEntityKind.Peer ? world.GetIncomingHelp(target.Id) : default;
            context.text = target.Kind switch
            {
                WorldEntityKind.Food => $"FOOD SITE {target.Id}\nE  Gather food",
                WorldEntityKind.Fuel => $"FUEL SITE {target.Id}\nE  Gather fuel",
                WorldEntityKind.Rest => $"REST SITE {target.Id}\nE  Rest",
                WorldEntityKind.Peer => $"NPC {target.Id:00}\nQ  Offer 1 food for 1 fuel\nG  Offer 1 fuel for 1 food" +
                    (shownOffer.IsValid
                        ? $"\nOffers {shownOffer.OfferedQuantity} {shownOffer.OfferedKind} for " +
                          $"{shownOffer.RequestedQuantity} {shownOffer.RequestedKind}\nY  Accept   N  Decline"
                        : "\nNo current offer"),
                _ => "Approach and aim at a site or NPC."
            };
            if (target.Kind == WorldEntityKind.Peer && host != null && host.Social)
                context.text += "\nB  Ask for food   V  Offer food" + (shownHelp.Id > 0
                    ? shownHelp.Kind == HelpKind.RequestFood
                        ? "\nNPC asks for 1 food   H / J"
                        : "\nNPC offers 1 food   H / J"
                    : "");
            if (showLocalNpcResearch && target.Kind == WorldEntityKind.Peer &&
                view.TryGetPresentedNpc(target.Id, out var npc, out bool moved))
            {
                var action = !moved && npc.CurrentAction is AgentActionType.Explore or AgentActionType.Flee
                    or AgentActionType.SeekFood or AgentActionType.SeekRest or AgentActionType.SeekFuel
                    or AgentActionType.ApproachPeer ? "Stationary" : npc.CurrentAction.ToString();
                context.text += $"\nResearch · NPC {npc.Id:00} · {action}";
            }
        }

        private void ShowSocialResearch(WorldSnapshot snapshot)
        {
            status.text += $"\nDirected ties {world.DirectedRelationshipCount}" +
                (world.IsSettlement ? "" : "   F10 admin import R8");
            if (snapshot.Agents.Count == 0)
                return;
            var owner = snapshot.Agents[ownerIndex % snapshot.Agents.Count];
            int peer = peerIndex % (snapshot.Agents.Count + 1);
            int peerId = peer == snapshot.Agents.Count ? State.Id : snapshot.Agents[peer].Id;
            if (world.IsSettlement)
            {
                var pose = world.GetSettlementPose(owner.Id);
                var known = world.GetKnownSettlementSurfaces(owner.Id);
                context.text += $"\nNPC {owner.Id:00}   Home {world.GetSettlementHome(owner.Id):00}" +
                    $"\nSurface {pose.Surface}   Y {pose.Point.Y:F2} m   Known {known.Count}" +
                    $"\n{owner.CurrentAction}   Hunger {owner.Needs.Hunger:P0}   Fatigue {owner.Needs.Fatigue:P0}";
                if (owner.Decision.HasTargetPosition)
                    context.text += $"\nIntent target {owner.Decision.TargetPosition.X:F1}, {owner.Decision.TargetPosition.Y:F1}";
            }
            var opinion = world.GetRelationship(owner.Id, peerId);
            context.text += $"\nResearch: {owner.Id:00} to {peerId:00}   Left / Right";
            if (opinion == null)
                context.text += "\nNeutral / no evidence";
            else
            {
                var latest = opinion.RecentEvidence.Last();
                context.text += $"\nFamiliarity {opinion.Familiarity} Trust {opinion.Trust} Affinity {opinion.Affinity}" +
                    $"\n{latest.Outcome} at tick {latest.Tick}   Choice: {owner.Decision.Reason}";
            }
        }

        private void OnDisable() => SetCursor(false);

        private static int Axis(bool positive, bool negative) => (positive ? 1 : 0) - (negative ? 1 : 0);

        private static void SetCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}

