using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Game.Simulation.Core
{
    public sealed partial class SimulationWorld
    {
        public const float SettlementPlayerSpeedLimit = 6f;
        private SettlementScenario settlementScenario;
        private SettlementNavigation settlement;

        public bool IsSettlement => settlement != null;
        public long SettlementPathRequests => settlement?.PathRequests ?? 0;
        public long SettlementBlockedMoves => settlement?.BlockedMoves ?? 0;
        public long SettlementRecoveredMoves => settlement?.RecoveredMoves ?? 0;
        public SurfacePose GetSettlementPose(int id) => settlement.Get(id).Pose;
        public SurfacePose GetSettlementAnchor(WorldEntityKind kind, int id) => settlement.GetAnchor(kind, id);
        public IReadOnlyList<int> GetKnownSettlementSurfaces(int id) => settlement.Get(id).SeenOrder.ToArray();
        public int GetSettlementHome(int id) => settlement.Get(id).Home;

        public static SimulationWorld CreateSettlement(SettlementScenario scenario, int seed = 42)
        {
            if (scenario == null)
                throw new ArgumentNullException(nameof(scenario));
            var world = new SimulationWorld(seed, new UtilityCognitionPolicy(enableResourceCirculation: true),
                population: 0, width: 2000, height: 2000, populateDefaultWorld: false,
                enableResourceCirculation: true, renewal: new RenewalSettings(24, 16, 18_000, 36_000));
            world.settlementScenario = scenario;
            world.HumanPlayerId = SettlementScenario.TravelerId;
            world.SocialEnabled = world.SocialInfluence = true;
            world.InitializeSettlement();
            return world;
        }

        private void InitializeSettlement()
        {
            var scenario = settlementScenario;
            settlement = new SettlementNavigation(scenario.Map.Fork());
            var rests = new List<RestLocationState>();
            var publicStocks = scenario.Sites.Where(site => site.Kind != WorldEntityKind.Rest)
                .OrderBy(site => site.Kind).ThenBy(site => site.Id).ToArray();
            uint rng = unchecked((uint)Seed) ^ 0xb7793c0du;
            int id = 0;
            for (int home = 0; home < scenario.Homes.Length; ++home)
            {
                var candidates = scenario.Homes[home];
                int assigned = home < 14 ? 3 : 2;
                int homeId = home + 1;
                settlement.Anchor(WorldEntityKind.Rest, homeId, candidates[0]);
                rests.Add(new RestLocationState(homeId, candidates[0].Plan, 2.0));
                for (int member = 0; member < assigned; ++member)
                {
                    var pose = member == assigned - 1 ? candidates[candidates.Length - 1] : candidates[member];
                    // A few residents begin a demonstration while visiting shared sites.
                    if (member == 0 && home >= 14)
                        pose = publicStocks[home - 14].Pose;
                    double hunger = 0.18 + NextFraction(ref rng) * 0.66;
                    double fatigue = 0.12 + NextFraction(ref rng) * 0.69;
                    var weights = new AgentWeights(0.8 + NextFraction(ref rng) * 0.6,
                        0.8 + NextFraction(ref rng) * 0.6, 1, 0.30 + NextFraction(ref rng) * 0.55, 0.5);
                    var stock = new AgentInventory(id % 3, (id + id / 4) % 3);
                    if (member == 0 && home >= 14)
                    {
                        hunger = 0.72 + (home - 14) * 0.01;
                        fatigue = 0.24 + (home - 14) * 0.04;
                        bool nearFood = publicStocks[home - 14].Kind == WorldEntityKind.Food;
                        stock = nearFood ? new AgentInventory(0, 2) : new AgentInventory(2, 0);
                    }
                    RegisterAgent(++id, pose.Plan, new AgentNeeds(hunger, fatigue, 1), weights, 22,
                        stock, AgentSkills.Default);
                    settlement.Add(id, pose, homeId);
                    settlement.LearnHomeRoute(id);
                    memories[FindAgentIndex(id)].Upsert(new MemoryEntry(WorldEntityKind.Rest, homeId,
                        candidates[0].Plan, 0, 1, 2));
                    var agent = agents[FindAgentIndex(id)];
                    agents[FindAgentIndex(id)] = new AgentState(agent.Id, agent.Position, agent.Needs, agent.Weights,
                        agent.CurrentAction, agent.PerceptionRadius, agent.Decision, 1, agent.Inventory, agent.Skills,
                        agent.ActiveOffer, agent.LastTradeReason, agent.TradeCooldownTicks);
                }
            }

            var food = new List<FoodSourceState>();
            var fuel = new List<FuelSourceState>();
            foreach (var (kind, siteId, pose) in scenario.Sites)
            {
                settlement.Anchor(kind, siteId, pose);
                if (kind == WorldEntityKind.Food)
                    food.Add(new FoodSourceState(siteId, pose.Plan, 24, 24));
                else if (kind == WorldEntityKind.Fuel)
                    fuel.Add(new FuelSourceState(siteId, pose.Plan, 16, 16));
                else
                    rests.Add(new RestLocationState(siteId, pose.Plan, 2.5));
            }
            SetFoodSources(food.ToArray());
            SetFuelSources(fuel.ToArray());
            SetRestLocations(rests.ToArray());
            if (!scenario.Map.TryProject(new Vector3(500, 18.5f, 700), 1, out var player))
                throw new InvalidOperationException("The settlement square has no valid traveler spawn.");
            ResetPlayer(player.Plan);
            settlement.Add(HumanPlayerId, player, 0);
        }

        public bool CanInteractInSettlement(int actor, WorldEntityKind kind, int target, double range) =>
            settlement == null || settlement.CanInteract(actor, kind, target, range);

        private bool PeerReachable(int actor, int target) =>
            CanInteractInSettlement(actor, WorldEntityKind.Peer, target, AuthoritativeBarterRange);

        private void MoveSettlementActors(int count, long tick)
        {
            if (researchResidents != null && researchMovedScratch.Length < count)
                researchMovedScratch = new bool[count];
            for (int order = 0; order < count; ++order)
            {
                int i = (int)((order + tick % count) % count);
                var agent = agents[i];
                bool player = agent.Id == HumanPlayerId;
                double speed = player ? SettlementPlayerSpeedLimit : 1.24 + agent.Weights.Curiosity * 0.32;
                if (intentScratch[i].Action == AgentActionType.Flee)
                    speed = 2.05;
                var research = FindResearchResident(agent.Id);
                var resident = research == null ? null : settlement.Get(agent.Id);
                var before = resident?.Pose.Point;
                var blocked = settlement.BlockedMoves;
                if (research != null)
                    research.RetryWaiting = tick < resident.RetryAt;
                if (research?.Adaptive == true)
                {
                    settlement.AdvanceResearch(agent.Id, intentScratch[i], (float)(speed / TicksPerSecond), tick, research);
                    researchMovedScratch[i] = before != resident.Pose.Point;
                    continue;
                }
                settlement.Advance(agent.Id, player, intentScratch[i], (float)(speed / TicksPerSecond), tick);
                if (research != null)
                {
                    researchMovedScratch[i] = before != resident.Pose.Point;
                    bool requestedStep = !intentScratch[i].DesiredPosition.Equals(agent.Position);
                    research.MovementAttempted = !research.RetryWaiting &&
                        (requestedStep || researchMovedScratch[i] || settlement.BlockedMoves != blocked);
                    bool noRouteProgress = requestedStep && !researchMovedScratch[i] && settlement.BlockedMoves == blocked;
                    research.RouteStalled = !research.RetryWaiting && (resident.RetryAt > tick || noRouteProgress);
                }
            }
        }
    }
}
