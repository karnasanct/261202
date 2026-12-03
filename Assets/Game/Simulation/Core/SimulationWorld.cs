using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Simulation.Core
{
    public sealed partial class SimulationWorld
    {
        public const double Width = 100;
        public const double Height = 100;
        public const int InitialAgentCount = 8;

        public const double DefaultFoodMaxQuantity = 60.0d;
        public const int DefaultR3FoodMaxQuantity = 40;
        public const int DefaultFuelMaxQuantity = 40;
        public const double DefaultRestRadius = 5.5d;
        public const double DefaultDangerRadius = 16.0d;
        public const double DefaultDangerIntensity = 0.9d;

        public const double EatAmountPerTick = 1.5d;
        public const double HungerRecoveryPerEat = 0.085d;
        public const double InventoryFoodHungerRecovery = 0.38d;
        public const double HungerDriftPerTick = 0.0045d;
        public const double FatigueRecoveryPerTick = 0.032d;
        public const double FuelEnhancedFatigueRecovery = 0.28d;
        public const double GatherFatigueCostPerTick = 0.012d;
        public const double ActiveFatigueDriftPerTick = 0.0032d;
        public const double IdleFatigueDriftPerTick = 0.0012d;
        public const double AuthoritativeInteractionRange = 3.25d;
        public const double AuthoritativeBarterRange = 6.25d;
        public const double AuthoritativeMaxMoveSpeedPerTick = 2.0d;
        public const int DefaultOfferLifetimeTicks = 30;
        public const int DefaultTradeCooldownTicks = 8;
        public const int RecentTradeCapacity = 16;

        private readonly WorldClock clock;
        private readonly IAgentDecisionPolicy legacyPolicy;
        private readonly ICognitionPolicy cognitionPolicy;
        private readonly bool populateDefaultWorld;
        private readonly bool resourceCirculationEnabled;

        private AgentState[] agents;
        private AgentState[] nextAgentBuffer = Array.Empty<AgentState>();
        private AgentMemory[] memories;
        private bool[] hasExploreTarget;
        private WorldPosition[] exploreTargets;
        private long[] lastRefusedOfferId;

        private FoodSourceState[] foodSources;
        private FuelSourceState[] fuelSources;
        private RestLocationState[] restLocations;
        private DangerSourceState[] dangerSources;

        // Per-resource exact conservation ledger.
        private double initialWorldFood;
        private int initialInventoryFood;
        private double naturalFoodRegrowth;
        private double debugFoodInjections;
        private double debugFoodRemovals;
        private double foodHarvested;
        private double foodConsumed;
        private int foodTraded;

        private int initialWorldFuel;
        private int initialInventoryFuel;
        private int naturalFuelRegrowth;
        private int debugFuelInjections;
        private int debugFuelRemovals;
        private int fuelHarvested;
        private int fuelConsumed;
        private int fuelTraded;

        private int completedTrades;
        private int refusedTrades;
        private long nextOfferId;
        private readonly Queue<TradeRecord> recentTrades = new Queue<TradeRecord>(RecentTradeCapacity);

        // Reusable per-tick scratch buffers to avoid per-tick GC allocations in Step().
        private readonly LocalSpatialGrid spatialGrid = new LocalSpatialGrid();
        private readonly AgentObservationBuffer observationBuffer = new AgentObservationBuffer();
        private AgentIntent[] intentScratch = Array.Empty<AgentIntent>();
        private AgentNeeds[] observedNeedsScratch = Array.Empty<AgentNeeds>();
        private double[] consumedFractionScratch = Array.Empty<double>();
        private AgentInventory[] workingInventoriesScratch = Array.Empty<AgentInventory>();
        private TradeOffer[] workingOffersScratch = Array.Empty<TradeOffer>();
        private TradeOutcomeReason[] lastTradeReasonsScratch = Array.Empty<TradeOutcomeReason>();
        private int[] workingCooldownsScratch = Array.Empty<int>();
        private bool[] tradedThisTickScratch = Array.Empty<bool>();
        private bool[] gatheredThisTickScratch = Array.Empty<bool>();
        private readonly List<ResourceClaim> resourceClaimsScratch = new List<ResourceClaim>(16);
        private readonly List<TradeClaim> tradeClaimsScratch = new List<TradeClaim>(16);

        private readonly struct ResourceClaim
        {
            public ResourceClaim(int agentIndex, int agentId, int sourceIndex, int sourceId, double distanceSquared, int desiredAmount)
            {
                AgentIndex = agentIndex;
                AgentId = agentId;
                SourceIndex = sourceIndex;
                SourceId = sourceId;
                DistanceSquared = distanceSquared;
                DesiredAmount = desiredAmount;
            }

            public int AgentIndex { get; }
            public int AgentId { get; }
            public int SourceIndex { get; }
            public int SourceId { get; }
            public double DistanceSquared { get; }
            public int DesiredAmount { get; }
        }

        private sealed class ResourceClaimComparer : IComparer<ResourceClaim>
        {
            public static readonly ResourceClaimComparer Instance = new ResourceClaimComparer();

            public int Compare(ResourceClaim x, ResourceClaim y)
            {
                int srcCmp = x.SourceId.CompareTo(y.SourceId);
                if (srcCmp != 0) return srcCmp;

                int distCmp = x.DistanceSquared.CompareTo(y.DistanceSquared);
                if (distCmp != 0) return distCmp;

                return x.AgentId.CompareTo(y.AgentId);
            }
        }

        private readonly struct TradeClaim
        {
            public TradeClaim(int responderIndex, int responderId, int proposerIndex, int proposerId, long offerId, double distanceSquared)
            {
                ResponderIndex = responderIndex;
                ResponderId = responderId;
                ProposerIndex = proposerIndex;
                ProposerId = proposerId;
                OfferId = offerId;
                DistanceSquared = distanceSquared;
            }

            public int ResponderIndex { get; }
            public int ResponderId { get; }
            public int ProposerIndex { get; }
            public int ProposerId { get; }
            public long OfferId { get; }
            public double DistanceSquared { get; }
        }

        private sealed class TradeClaimComparer : IComparer<TradeClaim>
        {
            public static readonly TradeClaimComparer Instance = new TradeClaimComparer();

            public int Compare(TradeClaim x, TradeClaim y)
            {
                int offerCmp = x.OfferId.CompareTo(y.OfferId);
                if (offerCmp != 0) return offerCmp;

                int distCmp = x.DistanceSquared.CompareTo(y.DistanceSquared);
                if (distCmp != 0) return distCmp;

                return x.ResponderId.CompareTo(y.ResponderId);
            }
        }

        public SimulationWorld(int seed = 0, IAgentDecisionPolicy policy = null,
            int ticksPerSecond = WorldClock.DefaultTicksPerSecond, int population = InitialAgentCount,
            double width = Width, double height = Height)
            : this(seed, policy ?? new PlaceholderDecisionPolicy(), null, ticksPerSecond, population, width, height, false, false)
        {
        }

        public SimulationWorld(int seed, ICognitionPolicy cognitionPolicy,
            int ticksPerSecond = WorldClock.DefaultTicksPerSecond, int population = InitialAgentCount,
            double width = Width, double height = Height, bool populateDefaultWorld = true,
            bool enableResourceCirculation = false, RenewalSettings renewal = null)
            : this(seed, null, cognitionPolicy ?? throw new ArgumentNullException(nameof(cognitionPolicy)),
                ticksPerSecond, population, width, height, populateDefaultWorld, enableResourceCirculation, renewal)
        {
        }

        public static SimulationWorld CreateAutonomous(
            int seed = 42,
            int population = InitialAgentCount,
            double width = Width,
            double height = Height,
            int ticksPerSecond = WorldClock.DefaultTicksPerSecond,
            ICognitionPolicy cognitionPolicy = null,
            bool populateDefaultWorld = true)
        {
            return new SimulationWorld(
                seed,
                cognitionPolicy ?? new UtilityCognitionPolicy(enableResourceCirculation: false),
                ticksPerSecond,
                population,
                width,
                height,
                populateDefaultWorld,
                enableResourceCirculation: false);
        }

        public static SimulationWorld CreateResourceCirculation(
            int seed = 42,
            int population = InitialAgentCount,
            double width = Width,
            double height = Height,
            int ticksPerSecond = WorldClock.DefaultTicksPerSecond,
            ICognitionPolicy cognitionPolicy = null,
            bool populateDefaultWorld = true)
        {
            return new SimulationWorld(
                seed,
                cognitionPolicy ?? new UtilityCognitionPolicy(enableResourceCirculation: true),
                ticksPerSecond,
                population,
                width,
                height,
                populateDefaultWorld,
                enableResourceCirculation: true);
        }

        private SimulationWorld(
            int seed,
            IAgentDecisionPolicy legacyPolicy,
            ICognitionPolicy cognitionPolicy,
            int ticksPerSecond,
            int population,
            double width,
            double height,
            bool populateDefaultWorld,
            bool enableResourceCirculation, RenewalSettings renewal = null)
        {
            if (population < 0)
                throw new ArgumentOutOfRangeException(nameof(population));
            if (!double.IsFinite(width) || width <= 0)
                throw new ArgumentOutOfRangeException(nameof(width));
            if (!double.IsFinite(height) || height <= 0)
                throw new ArgumentOutOfRangeException(nameof(height));

            Seed = seed;
            PopulationAtReset = population;
            WorldWidth = width;
            WorldHeight = height;
            this.populateDefaultWorld = populateDefaultWorld;
            this.resourceCirculationEnabled = enableResourceCirculation;
            this.renewal = renewal;
            clock = new WorldClock(ticksPerSecond);
            this.legacyPolicy = legacyPolicy;
            this.cognitionPolicy = cognitionPolicy;

            InitializeWorldState();
        }

        public int Seed { get; }
        public int PopulationAtReset { get; }
        public double WorldWidth { get; }
        public double WorldHeight { get; }
        public long Tick => clock.Tick;
        public int TicksPerSecond => clock.TicksPerSecond;
        public double ElapsedSeconds => clock.ElapsedSeconds;
        public bool IsCognitionEnabled => cognitionPolicy != null;
        public bool IsResourceCirculationEnabled => resourceCirculationEnabled;

        public ResourceLedgerSnapshot GetLedgerSnapshot()
        {
            return new ResourceLedgerSnapshot(
                initialWorldFood,
                initialInventoryFood,
                naturalFoodRegrowth,
                debugFoodInjections,
                debugFoodRemovals,
                foodHarvested,
                foodConsumed,
                foodTraded,
                initialWorldFuel,
                initialInventoryFuel,
                naturalFuelRegrowth,
                debugFuelInjections,
                debugFuelRemovals,
                fuelHarvested,
                fuelConsumed,
                fuelTraded,
                completedTrades,
                refusedTrades);
        }

        public WorldSnapshot GetSnapshot() => CaptureSnapshot(true, null);

        internal WorldSnapshot GetPresentationSnapshot(int? inspectedAgentId) =>
            CaptureSnapshot(false, inspectedAgentId);

        private WorldSnapshot CaptureSnapshot(bool includeAllMemories, int? inspectedAgentId)
        {
            MemoryEntry[][] memoryCopies = null;
            MemoryEntry[] inspectedMemory = null;
            if (cognitionPolicy != null && includeAllMemories && memories.Length > 0)
            {
                memoryCopies = new MemoryEntry[memories.Length][];
                for (int i = 0; i < memories.Length; i++)
                    memoryCopies[i] = memories[i].CopyEntries();
            }
            else if (cognitionPolicy != null && inspectedAgentId.HasValue)
            {
                int index = FindAgentIndex(inspectedAgentId.Value);
                if (index >= 0)
                    inspectedMemory = memories[index].CopyEntries();
            }

            return new WorldSnapshot(
                Seed,
                Tick,
                WorldWidth,
                WorldHeight,
                (AgentState[])agents.Clone(),
                foodSources.Length == 0 ? Array.Empty<FoodSourceState>() : (FoodSourceState[])foodSources.Clone(),
                fuelSources.Length == 0 ? Array.Empty<FuelSourceState>() : (FuelSourceState[])fuelSources.Clone(),
                restLocations.Length == 0 ? Array.Empty<RestLocationState>() : (RestLocationState[])restLocations.Clone(),
                dangerSources.Length == 0 ? Array.Empty<DangerSourceState>() : (DangerSourceState[])dangerSources.Clone(),
                memoryCopies,
                GetLedgerSnapshot(),
                recentTrades.Count == 0 ? Array.Empty<TradeRecord>() : recentTrades.ToArray(),
                GetSourceOperations(), inspectedAgentId, inspectedMemory, absentTraveler);
        }

        public IReadOnlyList<MemoryEntry> GetAgentMemory(int agentId)
        {
            for (int i = 0; i < agents.Length; i++)
            {
                if (agents[i].Id == agentId)
                    return memories[i].CopyEntries();
            }

            return Array.Empty<MemoryEntry>();
        }

        public void RegisterAgent(int id, WorldPosition position)
        {
            RegisterAgent(id, position, AgentNeeds.Default, AgentWeights.Default,
                PerceptionSystem.DefaultPerceptionRadius, AgentInventory.Empty(), AgentSkills.Default);
        }

        public void RegisterAgent(int id, WorldPosition position, AgentNeeds needs, AgentWeights weights,
            double perceptionRadius = PerceptionSystem.DefaultPerceptionRadius)
        {
            RegisterAgent(id, position, needs, weights, perceptionRadius, AgentInventory.Empty(), AgentSkills.Default);
        }

        public void RegisterAgent(int id, WorldPosition position, AgentNeeds needs, AgentWeights weights,
            double perceptionRadius, AgentInventory inventory, AgentSkills skills)
        {
            if (id <= 0 || absentTraveler?.Id == id)
                throw new ArgumentOutOfRangeException(nameof(id));
            if (position.X < 0 || position.X > WorldWidth || position.Y < 0 || position.Y > WorldHeight)
                throw new ArgumentOutOfRangeException(nameof(position), "Position must be within the world.");
            if (!double.IsFinite(perceptionRadius) || perceptionRadius <= 0d)
                throw new ArgumentOutOfRangeException(nameof(perceptionRadius));

            foreach (var agent in agents)
            {
                if (agent.Id == id)
                    throw new ArgumentException("An agent with this ID is already registered.", nameof(id));
            }

            int nextLength = agents.Length + 1;
            Array.Resize(ref agents, nextLength);
            Array.Resize(ref memories, nextLength);
            Array.Resize(ref hasExploreTarget, nextLength);
            Array.Resize(ref exploreTargets, nextLength);
            Array.Resize(ref lastRefusedOfferId, nextLength);

            agents[nextLength - 1] = new AgentState(
                id, position, needs, weights, AgentActionType.Idle, perceptionRadius,
                AgentDecisionSummary.Empty, 0, inventory, skills, TradeOffer.None, TradeOutcomeReason.None, 0);
            memories[nextLength - 1] = new AgentMemory();
            hasExploreTarget[nextLength - 1] = false;
            exploreTargets[nextLength - 1] = default;
            lastRefusedOfferId[nextLength - 1] = 0;

            initialInventoryFood += inventory.Food;
            initialInventoryFuel += inventory.Fuel;
        }

        public void SetFoodSources(params FoodSourceState[] sources)
        {
            if (sources == null)
                throw new ArgumentNullException(nameof(sources));

            double oldTotal = SumFoodSources(foodSources);
            var copy = new FoodSourceState[sources.Length];
            var bounds = new WorldBounds(WorldWidth, WorldHeight);
            for (int i = 0; i < sources.Length; i++)
            {
                var s = sources[i];
                copy[i] = new FoodSourceState(s.Id, bounds.Clamp(s.Position), s.Quantity, s.MaxQuantity);
            }

            foodSources = copy;
            SyncRenewalClocks(ResourceKind.Food, copy.Select(source => source.Id));
            double newTotal = SumFoodSources(foodSources);
            // Before interventions, tick-zero replacement configures the initial scenario.
            // Once stock has been adjusted explicitly, preserve that baseline and log the delta.
            if (Tick == 0 && debugFoodInjections == 0 && debugFoodRemovals == 0)
            {
                initialWorldFood = newTotal;
            }
            else if (newTotal >= oldTotal)
            {
                debugFoodInjections += (newTotal - oldTotal);
            }
            else
            {
                debugFoodRemovals += (oldTotal - newTotal);
            }
        }

        public void SetFuelSources(params FuelSourceState[] sources)
        {
            if (sources == null)
                throw new ArgumentNullException(nameof(sources));

            int oldTotal = SumFuelSources(fuelSources);
            var copy = new FuelSourceState[sources.Length];
            var bounds = new WorldBounds(WorldWidth, WorldHeight);
            for (int i = 0; i < sources.Length; i++)
            {
                var s = sources[i];
                copy[i] = new FuelSourceState(s.Id, bounds.Clamp(s.Position), s.Quantity, s.MaxQuantity);
            }

            fuelSources = copy;
            SyncRenewalClocks(ResourceKind.Fuel, copy.Select(source => source.Id));
            int newTotal = SumFuelSources(fuelSources);
            if (Tick == 0 && debugFuelInjections == 0 && debugFuelRemovals == 0)
            {
                initialWorldFuel = newTotal;
            }
            else if (newTotal >= oldTotal)
            {
                debugFuelInjections += (newTotal - oldTotal);
            }
            else
            {
                debugFuelRemovals += (oldTotal - newTotal);
            }
        }

        public void SetRestLocations(params RestLocationState[] locations)
        {
            if (locations == null)
                throw new ArgumentNullException(nameof(locations));

            var copy = new RestLocationState[locations.Length];
            var bounds = new WorldBounds(WorldWidth, WorldHeight);
            for (int i = 0; i < locations.Length; i++)
            {
                var loc = locations[i];
                copy[i] = new RestLocationState(loc.Id, bounds.Clamp(loc.Position), loc.Radius);
            }

            restLocations = copy;
        }

        public bool MoveFoodSource(int foodId, WorldPosition newPosition)
        {
            var clamped = new WorldBounds(WorldWidth, WorldHeight).Clamp(newPosition);
            for (int i = 0; i < foodSources.Length; i++)
            {
                if (foodSources[i].Id == foodId)
                {
                    var next = (FoodSourceState[])foodSources.Clone();
                    var existing = next[i];
                    next[i] = new FoodSourceState(existing.Id, clamped, existing.Quantity, existing.MaxQuantity);
                    foodSources = next;
                    return true;
                }
            }

            return false;
        }

        public bool RemoveFoodSource(int foodId)
        {
            int index = -1;
            for (int i = 0; i < foodSources.Length; i++)
            {
                if (foodSources[i].Id == foodId)
                {
                    index = i;
                    break;
                }
            }

            if (index < 0)
                return false;

            debugFoodRemovals += foodSources[index].Quantity;
            ForgetRenewalClock(ResourceKind.Food, foodId);

            var next = new FoodSourceState[foodSources.Length - 1];
            if (index > 0)
                Array.Copy(foodSources, 0, next, 0, index);
            if (index < foodSources.Length - 1)
                Array.Copy(foodSources, index + 1, next, index, foodSources.Length - index - 1);

            foodSources = next;
            return true;
        }

        public bool DepleteFuelSource(int fuelId)
        {
            for (int i = 0; i < fuelSources.Length; i++)
            {
                if (fuelSources[i].Id == fuelId)
                {
                    var existing = fuelSources[i];
                    if (existing.Quantity == 0)
                        return false;

                    debugFuelRemovals += existing.Quantity;
                    var next = (FuelSourceState[])fuelSources.Clone();
                    next[i] = new FuelSourceState(existing.Id, existing.Position, 0, existing.MaxQuantity);
                    fuelSources = next;
                    return true;
                }
            }

            return false;
        }

        public bool ReplenishFoodSource(int foodId, double amount)
        {
            if (!double.IsFinite(amount) || amount < 0d)
                throw new ArgumentOutOfRangeException(nameof(amount));

            for (int i = 0; i < foodSources.Length; i++)
            {
                if (foodSources[i].Id == foodId)
                {
                    var next = (FoodSourceState[])foodSources.Clone();
                    var existing = next[i];
                    double updated = Math.Min(existing.MaxQuantity, existing.Quantity + amount);
                    debugFoodInjections += (updated - existing.Quantity);
                    next[i] = new FoodSourceState(existing.Id, existing.Position, updated, existing.MaxQuantity);
                    foodSources = next;
                    return true;
                }
            }

            return false;
        }

        public bool ReplenishFuelSource(int fuelId, int amount)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount));

            for (int i = 0; i < fuelSources.Length; i++)
            {
                if (fuelSources[i].Id == fuelId)
                {
                    var next = (FuelSourceState[])fuelSources.Clone();
                    var existing = next[i];
                    int updated = Math.Min(existing.MaxQuantity, existing.Quantity + amount);
                    debugFuelInjections += (updated - existing.Quantity);
                    next[i] = new FuelSourceState(existing.Id, existing.Position, updated, existing.MaxQuantity);
                    fuelSources = next;
                    return true;
                }
            }

            return false;
        }

        public void ReplenishAllFoodSources()
        {
            if (foodSources.Length == 0 && populateDefaultWorld)
            {
                foodSources = CreateInitialFoodSources();
                SyncRenewalClocks(ResourceKind.Food, foodSources.Select(source => source.Id));
                debugFoodInjections += SumFoodSources(foodSources);
            }
            else
            {
                var next = new FoodSourceState[foodSources.Length];
                for (int i = 0; i < foodSources.Length; i++)
                {
                    var existing = foodSources[i];
                    debugFoodInjections += (existing.MaxQuantity - existing.Quantity);
                    next[i] = new FoodSourceState(existing.Id, existing.Position, existing.MaxQuantity, existing.MaxQuantity);
                }

                foodSources = next;
            }

            if (resourceCirculationEnabled)
            {
                var nextFuel = new FuelSourceState[fuelSources.Length];
                for (int i = 0; i < fuelSources.Length; i++)
                {
                    var existing = fuelSources[i];
                    debugFuelInjections += (existing.MaxQuantity - existing.Quantity);
                    nextFuel[i] = new FuelSourceState(existing.Id, existing.Position, existing.MaxQuantity, existing.MaxQuantity);
                }

                fuelSources = nextFuel;

            }
        }

        public void AddOrMoveDanger(int dangerId, WorldPosition position,
            double radius = DefaultDangerRadius, double intensity = DefaultDangerIntensity)
        {
            var clamped = new WorldBounds(WorldWidth, WorldHeight).Clamp(position);
            var danger = new DangerSourceState(dangerId, clamped, radius, intensity);

            for (int i = 0; i < dangerSources.Length; i++)
            {
                if (dangerSources[i].Id == dangerId)
                {
                    var next = (DangerSourceState[])dangerSources.Clone();
                    next[i] = danger;
                    dangerSources = next;
                    return;
                }
            }

            var expanded = new DangerSourceState[dangerSources.Length + 1];
            Array.Copy(dangerSources, expanded, dangerSources.Length);
            expanded[dangerSources.Length] = danger;
            dangerSources = expanded;
        }

        public bool RemoveDanger(int dangerId)
        {
            int index = -1;
            for (int i = 0; i < dangerSources.Length; i++)
            {
                if (dangerSources[i].Id == dangerId)
                {
                    index = i;
                    break;
                }
            }

            if (index < 0)
                return false;

            var next = new DangerSourceState[dangerSources.Length - 1];
            if (index > 0)
                Array.Copy(dangerSources, 0, next, 0, index);
            if (index < dangerSources.Length - 1)
                Array.Copy(dangerSources, index + 1, next, index, dangerSources.Length - index - 1);

            dangerSources = next;
            return true;
        }

        /// <summary>
        /// Publishes an explicit offer on behalf of an agent (used for deterministic barter validation tests).
        /// </summary>
        public TradeOffer PublishOffer(int proposerId, ResourceKind offeredKind, int offeredQty,
            ResourceKind requestedKind, int requestedQty, long lifetimeTicks = DefaultOfferLifetimeTicks)
        {
            if (HumanPlayerId != 0 && proposerId == HumanPlayerId)
                throw new InvalidOperationException("Submit a player proposal as a tick command.");
            int idx = FindAgentIndex(proposerId);
            if (idx < 0)
                throw new ArgumentException("Unknown proposer agent ID.", nameof(proposerId));

            var offer = new TradeOffer(++nextOfferId, proposerId, offeredKind, offeredQty,
                requestedKind, requestedQty, Tick, Tick + Math.Max(1, lifetimeTicks));

            var nextAgents = (AgentState[])agents.Clone();
            var a = nextAgents[idx];
            nextAgents[idx] = new AgentState(a.Id, a.Position, a.Needs, a.Weights, a.CurrentAction,
                a.PerceptionRadius, a.Decision, a.MemoryCount, a.Inventory, a.Skills,
                offer, a.LastTradeReason, a.TradeCooldownTicks);
            agents = nextAgents;
            tradeRefusals.Remove(proposerId);
            return offer;
        }

        /// <summary>
        /// Authoritatively validates and atomically commits (or rejects) a single barter offer.
        /// Guarantees no self-trade, no stale/duplicate execution, no out-of-range teleportation,
        /// no negative inventory, and no capacity overflow.
        /// </summary>
        public TradeOutcomeReason TryCommitOffer(int responderId, TradeOffer offer)
        {
            if (HumanPlayerId != 0 && (responderId == HumanPlayerId || offer.ProposerId == HumanPlayerId))
                return TradeOutcomeReason.RefusedConsentRequired;
            if (!offer.IsValid)
            {
                RecordTrade(new TradeRecord(Tick, offer.OfferId, offer.ProposerId, responderId,
                    offer.OfferedKind, offer.OfferedQuantity, offer.RequestedKind, offer.RequestedQuantity,
                    false, TradeOutcomeReason.RefusedExpiredOrStale));
                return TradeOutcomeReason.RefusedExpiredOrStale;
            }

            if (responderId == offer.ProposerId)
            {
                RecordTrade(new TradeRecord(Tick, offer.OfferId, offer.ProposerId, responderId,
                    offer.OfferedKind, offer.OfferedQuantity, offer.RequestedKind, offer.RequestedQuantity,
                    false, TradeOutcomeReason.RefusedSelfTrade));
                return TradeOutcomeReason.RefusedSelfTrade;
            }

            int proposerIdx = FindAgentIndex(offer.ProposerId);
            int responderIdx = FindAgentIndex(responderId);
            if (proposerIdx < 0 || responderIdx < 0)
            {
                RecordTrade(new TradeRecord(Tick, offer.OfferId, offer.ProposerId, responderId,
                    offer.OfferedKind, offer.OfferedQuantity, offer.RequestedKind, offer.RequestedQuantity,
                    false, TradeOutcomeReason.RefusedExpiredOrStale));
                return TradeOutcomeReason.RefusedExpiredOrStale;
            }

            var proposer = agents[proposerIdx];
            var responder = agents[responderIdx];

            if (!proposer.ActiveOffer.Equals(offer) || offer.IsExpiredAt(Tick))
            {
                RecordTrade(new TradeRecord(Tick, offer.OfferId, offer.ProposerId, responderId,
                    offer.OfferedKind, offer.OfferedQuantity, offer.RequestedKind, offer.RequestedQuantity,
                    false, TradeOutcomeReason.RefusedExpiredOrStale));
                return TradeOutcomeReason.RefusedExpiredOrStale;
            }

            if (PerceptionSystem.DistanceSquared(proposer.Position, responder.Position) >
                AuthoritativeBarterRange * AuthoritativeBarterRange || !PeerReachable(proposer.Id, responder.Id))
            {
                RecordTrade(new TradeRecord(Tick, offer.OfferId, offer.ProposerId, responderId,
                    offer.OfferedKind, offer.OfferedQuantity, offer.RequestedKind, offer.RequestedQuantity,
                    false, TradeOutcomeReason.RefusedOutOfRange));
                return TradeOutcomeReason.RefusedOutOfRange;
            }

            if (proposer.Inventory.GetQuantity(offer.OfferedKind) < offer.OfferedQuantity ||
                responder.Inventory.GetQuantity(offer.RequestedKind) < offer.RequestedQuantity)
            {
                RecordTrade(new TradeRecord(Tick, offer.OfferId, offer.ProposerId, responderId,
                    offer.OfferedKind, offer.OfferedQuantity, offer.RequestedKind, offer.RequestedQuantity,
                    false, TradeOutcomeReason.RefusedInsufficientStock));
                return TradeOutcomeReason.RefusedInsufficientStock;
            }

            if (!proposer.Inventory.CanSwap(offer.OfferedKind, offer.OfferedQuantity, offer.RequestedKind, offer.RequestedQuantity) ||
                !responder.Inventory.CanSwap(offer.RequestedKind, offer.RequestedQuantity, offer.OfferedKind, offer.OfferedQuantity))
            {
                RecordTrade(new TradeRecord(Tick, offer.OfferId, offer.ProposerId, responderId,
                    offer.OfferedKind, offer.OfferedQuantity, offer.RequestedKind, offer.RequestedQuantity,
                    false, TradeOutcomeReason.RefusedInsufficientCapacity));
                return TradeOutcomeReason.RefusedInsufficientCapacity;
            }

            // Atomic swap of both inventories and offer invalidation.
            var nextAgents = (AgentState[])agents.Clone();
            var nextProposerInv = proposer.Inventory.WithSwap(offer.OfferedKind, offer.OfferedQuantity, offer.RequestedKind, offer.RequestedQuantity);
            var nextResponderInv = responder.Inventory.WithSwap(offer.RequestedKind, offer.RequestedQuantity, offer.OfferedKind, offer.OfferedQuantity);

            nextAgents[proposerIdx] = new AgentState(proposer.Id, proposer.Position, proposer.Needs, proposer.Weights,
                proposer.CurrentAction, proposer.PerceptionRadius, proposer.Decision, proposer.MemoryCount,
                nextProposerInv, proposer.Skills, TradeOffer.None, TradeOutcomeReason.AcceptedAndCommitted, DefaultTradeCooldownTicks);

            nextAgents[responderIdx] = new AgentState(responder.Id, responder.Position, responder.Needs, responder.Weights,
                responder.CurrentAction, responder.PerceptionRadius, responder.Decision, responder.MemoryCount,
                nextResponderInv, responder.Skills, responder.ActiveOffer, TradeOutcomeReason.AcceptedAndCommitted, DefaultTradeCooldownTicks);

            agents = nextAgents;
            tradeRefusals.Remove(offer.ProposerId);
            AccountTradeTransfer(offer);
            RecordTrade(new TradeRecord(Tick, offer.OfferId, offer.ProposerId, responderId,
                offer.OfferedKind, offer.OfferedQuantity, offer.RequestedKind, offer.RequestedQuantity,
                true, TradeOutcomeReason.AcceptedAndCommitted));
            return TradeOutcomeReason.AcceptedAndCommitted;
        }

        public void Step()
        {
            if (cognitionPolicy == null)
            {
                StepLegacy();
                return;
            }

            StepCognition();
        }

        private void StepLegacy()
        {
            long nextTick = checked(Tick + 1);
            var nextAgents = GetNextAgentBuffer();

            for (int index = 0; index < agents.Length; index++)
            {
                var agent = agents[index];
                var desired = legacyPolicy.Decide(agent, nextTick);
                var bounded = new WorldPosition(
                    Math.Clamp(desired.X, 0, WorldWidth),
                    Math.Clamp(desired.Y, 0, WorldHeight));
                nextAgents[index] = new AgentState(agent.Id, bounded);
            }

            clock.Step();
            PublishAgents(nextAgents);
        }

        private void StepCognition()
        {
            long nextTick = checked(Tick + 1);
            int count = agents.Length;
            var bounds = new WorldBounds(WorldWidth, WorldHeight);

            EnsureScratchCapacity(count);

            if (resourceCirculationEnabled && count > 1)
                spatialGrid.Rebuild(agents, WorldWidth, WorldHeight, PerceptionSystem.DefaultPerceptionRadius);

            var visibleFood = disabledCount == 0 ? foodSources : Array.FindAll(foodSources, source => !IsDisabled(ResourceKind.Food, source.Id));
            var visibleFuel = disabledCount == 0 ? fuelSources : Array.FindAll(fuelSources, source => !IsDisabled(ResourceKind.Fuel, source.Id));
            int visibleOfferRecipient = intendedPeer;
            // Phase 1 & 2: Snapshot-consistent perception, memory update, and pure intent generation.
            for (int i = 0; i < count; i++)
            {
                var agent = agents[i];
                var memory = memories[i];
                settlement?.BeginObservation(agent.Id);

                PerceptionSystem.ObserveAndUpdateMemory(
                    resourceCirculationEnabled ? i : -1,
                    agent.Position,
                    agent.PerceptionRadius,
                    nextTick,
                    visibleFood,
                    visibleFuel,
                    restLocations,
                    dangerSources,
                    resourceCirculationEnabled ? agents : null,
                    resourceCirculationEnabled ? spatialGrid : null,
                    memory,
                    observationBuffer,
                     useTickStartPositions: true,
                     useLegacyPeerOrder: HumanPlayerId == 0,
                     hiddenOfferProposer: agent.Id == visibleOfferRecipient ? 0 : HumanPlayerId,
                     visible: settlement?.Visible);

                double perceivedSafety = PerceptionSystem.ComputePerceivedSafety(
                    agent.Position, agent.Weights, observationBuffer, memory);

                observedNeedsScratch[i] = new AgentNeeds(agent.Needs.Hunger, agent.Needs.Fatigue, perceivedSafety);

                var observedSelf = new AgentState(
                    agent.Id,
                    agent.Position,
                    observedNeedsScratch[i],
                    agent.Weights,
                    agent.CurrentAction,
                    agent.PerceptionRadius,
                    agent.Decision,
                    memory.Count,
                    agent.Inventory,
                    agent.Skills,
                    agent.ActiveOffer,
                    agent.LastTradeReason,
                    agent.TradeCooldownTicks);

                var perceptionView = new AgentPerceptionView(
                    observationBuffer.VisibleFood,
                    observationBuffer.VisibleFuel,
                    observationBuffer.VisibleRest,
                    observationBuffer.VisibleDanger,
                    observationBuffer.VisiblePeers,
                    GetLocalRelationships(agent.Id),
                    SocialEnabled ? TicksPerSecond : 0);

                var research = BeginCognitiveResearch(observedSelf, memory, nextTick);
                intentScratch[i] = research != null && cognitionPolicy is UtilityCognitionPolicy utility
                    ? utility.Decide(observedSelf, perceptionView, memory.Entries, bounds, Seed, nextTick,
                        hasExploreTarget[i], exploreTargets[i], research)
                    : agent.Id == HumanPlayerId && HumanPlayerId != 0
                    ? DecidePlayer(observedSelf, nextTick)
                    : cognitionPolicy.Decide(
                    observedSelf,
                    perceptionView,
                    memory.Entries,
                    bounds,
                    Seed,
                    nextTick,
                    hasExploreTarget[i],
                    exploreTargets[i]);
                if (research != null)
                {
                    bool waitingForFood = helpOffers.TryGetValue(agent.Id, out var pending) &&
                        pending.Kind == HelpKind.RequestFood && pending.Expires > nextTick;
                    research.Propose(intentScratch[i], perceptionView, waitingForFood);
                }
                if (SocialEnabled && SuggestHelpRequest(observedSelf, intentScratch[i], nextTick, research))
                    intentScratch[i] = HoldForHelp(observedSelf, intentScratch[i]);
            }

            // Phase 3: Authoritative validation, conflict resolution, consumption, atomic barter, and publish.
            var nextFood = foodSources.Length == 0
                ? Array.Empty<FoodSourceState>()
                : (FoodSourceState[])foodSources.Clone();
            var nextFuel = fuelSources.Length == 0
                ? Array.Empty<FuelSourceState>()
                : (FuelSourceState[])fuelSources.Clone();

            for (int i = 0; i < count; i++)
            {
                consumedFractionScratch[i] = 0d;
                workingInventoriesScratch[i] = agents[i].Inventory;
                workingOffersScratch[i] = agents[i].ActiveOffer;
                lastTradeReasonsScratch[i] = agents[i].LastTradeReason;
                workingCooldownsScratch[i] = agents[i].TradeCooldownTicks > 0 ? agents[i].TradeCooldownTicks - 1 : 0;
                tradedThisTickScratch[i] = false;
                gatheredThisTickScratch[i] = false;
            }

            double interactionRangeSq = AuthoritativeInteractionRange * AuthoritativeInteractionRange;

            // 3A. Authoritative Food Eat (R2) or Food Gather (R3) with deterministic conflict resolution.
            resourceClaimsScratch.Clear();
            for (int i = 0; i < count; i++)
            {
                var intent = intentScratch[i];
                if (intent.TargetEntityId <= 0)
                    continue;

                bool isR2Eat = !resourceCirculationEnabled && intent.Action == AgentActionType.Eat;
                bool isR3Gather = resourceCirculationEnabled && intent.Action == AgentActionType.GatherFood;
                if (!isR2Eat && !isR3Gather)
                    continue;

                int foodIdx = FindFoodIndex(nextFood, intent.TargetEntityId);
                if (foodIdx < 0 || nextFood[foodIdx].IsDepleted || IsDisabled(ResourceKind.Food, nextFood[foodIdx].Id))
                    continue;

                double distSq = PerceptionSystem.DistanceSquared(agents[i].Position, nextFood[foodIdx].Position);
                if (distSq <= interactionRangeSq &&
                    CanInteractInSettlement(agents[i].Id, WorldEntityKind.Food, nextFood[foodIdx].Id, AuthoritativeInteractionRange))
                {
                    int desired = isR3Gather
                        ? Math.Min(agents[i].Skills.FoodHarvestYield, workingInventoriesScratch[i].RemainingCapacity)
                        : 1;
                    if (desired > 0)
                    {
                        RecordResearchClaim(agents[i].Id, Math.Min(desired, (int)Math.Floor(nextFood[foodIdx].Quantity + 1e-9d)));
                        resourceClaimsScratch.Add(new ResourceClaim(i, agents[i].Id, foodIdx, nextFood[foodIdx].Id, distSq, desired));
                    }
                }
            }

            if (resourceClaimsScratch.Count > 1)
                resourceClaimsScratch.Sort(ResourceClaimComparer.Instance);

            for (int c = 0; c < resourceClaimsScratch.Count; c++)
            {
                var claim = resourceClaimsScratch[c];
                var food = nextFood[claim.SourceIndex];
                if (food.IsDepleted)
                    continue;

                if (!resourceCirculationEnabled)
                {
                    double consumed = Math.Min(EatAmountPerTick, food.Quantity);
                    double remaining = Math.Max(0d, food.Quantity - consumed);
                    nextFood[claim.SourceIndex] = new FoodSourceState(food.Id, food.Position, remaining, food.MaxQuantity);
                    consumedFractionScratch[claim.AgentIndex] = consumed / EatAmountPerTick;
                    foodConsumed += consumed;
                }
                else
                {
                    int availableWhole = (int)Math.Floor(food.Quantity + 1e-9d);
                    int capacity = workingInventoriesScratch[claim.AgentIndex].RemainingCapacity;
                    int harvested = Math.Min(claim.DesiredAmount, Math.Min(availableWhole, capacity));
                    if (harvested <= 0)
                        continue;

                    double remaining = Math.Max(0d, food.Quantity - harvested);
                    nextFood[claim.SourceIndex] = new FoodSourceState(food.Id, food.Position, remaining, food.MaxQuantity);
                    workingInventoriesScratch[claim.AgentIndex] = workingInventoriesScratch[claim.AgentIndex].WithDelta(ResourceKind.Food, harvested);
                    foodHarvested += harvested;
                    RecordResearchAmount(claim.AgentId, harvested);
                    gatheredThisTickScratch[claim.AgentIndex] = true;
                }
            }

            // 3B. Authoritative Fuel Gather (R3) with deterministic conflict resolution.
            if (resourceCirculationEnabled && nextFuel.Length > 0)
            {
                resourceClaimsScratch.Clear();
                for (int i = 0; i < count; i++)
                {
                    var intent = intentScratch[i];
                    if (intent.Action != AgentActionType.GatherFuel || intent.TargetEntityId <= 0)
                        continue;

                    int fuelIdx = FindFuelIndex(nextFuel, intent.TargetEntityId);
                    if (fuelIdx < 0 || nextFuel[fuelIdx].IsDepleted || IsDisabled(ResourceKind.Fuel, nextFuel[fuelIdx].Id))
                        continue;

                    double distSq = PerceptionSystem.DistanceSquared(agents[i].Position, nextFuel[fuelIdx].Position);
                    if (distSq <= interactionRangeSq &&
                        CanInteractInSettlement(agents[i].Id, WorldEntityKind.Fuel, nextFuel[fuelIdx].Id, AuthoritativeInteractionRange))
                    {
                        int desired = Math.Min(agents[i].Skills.FuelHarvestYield, workingInventoriesScratch[i].RemainingCapacity);
                        if (desired > 0)
                        {
                            RecordResearchClaim(agents[i].Id, Math.Min(desired, nextFuel[fuelIdx].Quantity));
                            resourceClaimsScratch.Add(new ResourceClaim(i, agents[i].Id, fuelIdx, nextFuel[fuelIdx].Id, distSq, desired));
                        }
                    }
                }

                if (resourceClaimsScratch.Count > 1)
                    resourceClaimsScratch.Sort(ResourceClaimComparer.Instance);

                for (int c = 0; c < resourceClaimsScratch.Count; c++)
                {
                    var claim = resourceClaimsScratch[c];
                    var fuel = nextFuel[claim.SourceIndex];
                    if (fuel.IsDepleted)
                        continue;

                    int capacity = workingInventoriesScratch[claim.AgentIndex].RemainingCapacity;
                    int harvested = Math.Min(claim.DesiredAmount, Math.Min(fuel.Quantity, capacity));
                    if (harvested <= 0)
                        continue;

                    nextFuel[claim.SourceIndex] = new FuelSourceState(fuel.Id, fuel.Position, fuel.Quantity - harvested, fuel.MaxQuantity);
                    workingInventoriesScratch[claim.AgentIndex] = workingInventoriesScratch[claim.AgentIndex].WithDelta(ResourceKind.Fuel, harvested);
                    fuelHarvested += harvested;
                    RecordResearchAmount(claim.AgentId, harvested);
                    gatheredThisTickScratch[claim.AgentIndex] = true;
                }
            }

            // 3C. Authoritative Consumption from Inventory (before barter to prevent eat+trade double-spend).
            var nextNeedsArray = observedNeedsScratch;
            double tickSeconds = 1d / TicksPerSecond;
            double hungerDrift = IsSettlement ? SettlementPhysiology.Hunger(tickSeconds) : HungerDriftPerTick;
            for (int i = 0; i < count; i++)
            {
                var agent = agents[i];
                var intent = intentScratch[i];
                double hunger = observedNeedsScratch[i].Hunger;
                double fatigue = observedNeedsScratch[i].Fatigue;
                double safety = observedNeedsScratch[i].PerceivedSafety;

                if (resourceCirculationEnabled && intent.Action == AgentActionType.EatFromInventory)
                {
                    if (workingInventoriesScratch[i].Food >= 1)
                    {
                        workingInventoriesScratch[i] = workingInventoriesScratch[i].WithDelta(ResourceKind.Food, -1);
                        foodConsumed += 1.0d;
                        RecordResearchAmount(agent.Id, 1);
                        hunger -= IsSettlement ? SettlementPhysiology.FoodRecovery : InventoryFoodHungerRecovery;
                    }
                    else
                    {
                        hunger += hungerDrift;
                    }
                }
                else if (consumedFractionScratch[i] > 0d)
                {
                    hunger -= HungerRecoveryPerEat * consumedFractionScratch[i];
                }
                else
                {
                    hunger += hungerDrift;
                }

                bool rested = false;
                if (intent.Action == AgentActionType.Rest && intent.TargetEntityId > 0)
                {
                    int restIdx = FindRestIndex(restLocations, intent.TargetEntityId);
                    if (restIdx >= 0)
                    {
                        var rest = restLocations[restIdx];
                        if (PerceptionSystem.DistanceSquared(agent.Position, rest.Position) <= rest.Radius * rest.Radius &&
                            CanInteractInSettlement(agent.Id, WorldEntityKind.Rest, rest.Id, rest.Radius))
                        {
                            fatigue -= IsSettlement ? SettlementPhysiology.RestRecovery(tickSeconds, fatigue)
                                : FatigueRecoveryPerTick;
                            // A player rest action can spend fuel once, on its completion tick.
                            bool canUseFuel = agent.Id != HumanPlayerId || completingAction;
                            if (!IsSettlement && canUseFuel && resourceCirculationEnabled &&
                                workingInventoriesScratch[i].Fuel >= 1 && fatigue >= 0.35d)
                            {
                                workingInventoriesScratch[i] = workingInventoriesScratch[i].WithDelta(ResourceKind.Fuel, -1);
                                fuelConsumed += 1;
                                fatigue -= FuelEnhancedFatigueRecovery;
                            }
                            rested = true;
                            var research = FindResearchResident(agent.Id);
                            if (research != null)
                                research.Rested = true;
                        }
                    }
                }

                if (!rested)
                {
                    double drift = IsSettlement
                        ? SettlementPhysiology.AwakeFatigue(tickSeconds, intent.Action != AgentActionType.Idle,
                            gatheredThisTickScratch[i])
                        : (intent.Action == AgentActionType.Idle ? IdleFatigueDriftPerTick : ActiveFatigueDriftPerTick) +
                            (gatheredThisTickScratch[i] ? GatherFatigueCostPerTick : 0);
                    fatigue += drift;
                }

                nextNeedsArray[i] = new AgentNeeds(hunger, fatigue, safety);
            }

            // 3D. Authoritative Voluntary Barter Execution (atomic revalidation after consumption).
            if (resourceCirculationEnabled)
            {
                ResolveVoluntaryBarter(count, nextTick, nextNeedsArray);
                if (SocialEnabled)
                {
                    var reply = ApplyPlayerHelpCommand(nextTick);
                    ResolveHelp(nextTick, nextNeedsArray, reply);
                }
            }

            // 3E. Build final AgentState array and publish atomically.
            if (settlement != null)
                MoveSettlementActors(count, nextTick);
            var nextAgents = GetNextAgentBuffer();
            for (int i = 0; i < count; i++)
            {
                var agent = agents[i];
                var intent = intentScratch[i];

                double movementLimit = SocialEnabled && agent.Id != HumanPlayerId
                    ? UtilityCognitionPolicy.WalkingStep(agent.Weights, intent.Action, TicksPerSecond)
                    : AuthoritativeMaxMoveSpeedPerTick;
                WorldPosition nextPos = settlement != null ? settlement.Get(agent.Id).Pose.Plan :
                    ClampMovement(agent.Position, intent.DesiredPosition, movementLimit, bounds);

                hasExploreTarget[i] = intent.HasExploreTarget;
                exploreTargets[i] = intent.ExploreTarget;

                nextAgents[i] = new AgentState(
                    agent.Id,
                    nextPos,
                    nextNeedsArray[i],
                    agent.Weights,
                    intent.Action,
                    agent.PerceptionRadius,
                    intent.Decision,
                    memories[i].Count,
                    workingInventoriesScratch[i],
                    agent.Skills,
                    workingOffersScratch[i],
                    lastTradeReasonsScratch[i],
                    workingCooldownsScratch[i]);

                var research = FindResearchResident(agent.Id);
                if (research != null)
                {
                    bool moved = settlement == null ? !nextPos.Equals(agent.Position) : researchMovedScratch[i];
                    if (settlement == null)
                        research.MovementAttempted = !intent.DesiredPosition.Equals(agent.Position);
                    research.Finish(nextAgents[i], intent, moved, CognitiveActivityRecorded);
                }
            }

            if (IsTravelerPresent)
                FinishPlayerTick(nextTick);
            clock.Step();
            foodSources = nextFood;
            fuelSources = nextFuel;
            RenewSources();
            PublishAgents(nextAgents);
        }

        private AgentState[] GetNextAgentBuffer()
        {
            if (nextAgentBuffer.Length != agents.Length)
                nextAgentBuffer = new AgentState[agents.Length];
            return nextAgentBuffer;
        }

        private void PublishAgents(AgentState[] nextAgents)
        {
            if (tradeRefusals.Count > 0)
            {
                for (int i = 0; i < agents.Length; ++i)
                    if (agents[i].ActiveOffer.OfferId != nextAgents[i].ActiveOffer.OfferId)
                        tradeRefusals.Remove(agents[i].Id);
            }
            nextAgentBuffer = agents;
            agents = nextAgents;
        }

        private void ResolveVoluntaryBarter(int count, long nextTick, AgentNeeds[] currentNeeds)
        {
            tradeClaimsScratch.Clear();
            double barterRangeSq = AuthoritativeBarterRange * AuthoritativeBarterRange;
            if (withdrawOffer)
                workingOffersScratch[FindAgentIndex(HumanPlayerId)] = TradeOffer.None;

            for (int i = 0; i < count; i++)
            {
                var intent = intentScratch[i];

                // Record voluntary refusals (deduplicated per offerId per agent to avoid log spam).
                if (intent.RefusedOfferId > 0 && intent.RefusedOfferId != lastRefusedOfferId[i])
                {
                    int peerIdx = FindAgentIndex(intent.RefusedPeerId);
                    if (peerIdx >= 0)
                    {
                        var peerOffer = workingOffersScratch[peerIdx];
                        if (peerOffer.OfferId == intent.RefusedOfferId && !peerOffer.IsExpiredAt(nextTick) &&
                            PeerReachable(agents[i].Id, agents[peerIdx].Id))
                        {
                            lastRefusedOfferId[i] = intent.RefusedOfferId;
                            lastTradeReasonsScratch[i] = TradeOutcomeReason.RefusedInsufficientUtility;
                            RecordTrade(new TradeRecord(nextTick, peerOffer.OfferId, peerOffer.ProposerId, agents[i].Id,
                                peerOffer.OfferedKind, peerOffer.OfferedQuantity, peerOffer.RequestedKind, peerOffer.RequestedQuantity,
                                false, TradeOutcomeReason.RefusedInsufficientUtility));
                        }
                    }
                }

                if (intent.Action != AgentActionType.Trade || intent.AcceptedOfferId <= 0 || intent.TargetEntityId <= 0)
                    continue;

                int proposerIdx = FindAgentIndex(intent.TargetEntityId);
                if (proposerIdx < 0)
                    continue;

                double distSq = PerceptionSystem.DistanceSquared(agents[i].Position, agents[proposerIdx].Position);
                tradeClaimsScratch.Add(new TradeClaim(i, agents[i].Id, proposerIdx, agents[proposerIdx].Id,
                    intent.AcceptedOfferId, distSq));
            }

            if (tradeClaimsScratch.Count > 1)
                tradeClaimsScratch.Sort(TradeClaimComparer.Instance);

            for (int c = 0; c < tradeClaimsScratch.Count; c++)
            {
                var claim = tradeClaimsScratch[c];
                int pIdx = claim.ProposerIndex;
                int rIdx = claim.ResponderIndex;
                var offer = workingOffersScratch[pIdx];

                TradeOutcomeReason failReason = TradeOutcomeReason.None;
                if (claim.ResponderId == claim.ProposerId)
                    failReason = TradeOutcomeReason.RefusedSelfTrade;
                else if (claim.ProposerId == HumanPlayerId && claim.ResponderId != intendedPeer)
                    failReason = TradeOutcomeReason.RefusedExpiredOrStale;
                else if (!offer.IsValid || offer.OfferId != claim.OfferId || offer.IsExpiredAt(nextTick))
                    failReason = TradeOutcomeReason.RefusedExpiredOrStale;
                else if (intentScratch[pIdx].Action == AgentActionType.Flee || intentScratch[rIdx].Action == AgentActionType.Flee)
                    failReason = TradeOutcomeReason.RefusedDangerInterrupt;
                else if (tradedThisTickScratch[pIdx] || tradedThisTickScratch[rIdx])
                    failReason = TradeOutcomeReason.RefusedDoubleSpendConflict;
                else if (claim.DistanceSquared > barterRangeSq || !PeerReachable(claim.ProposerId, claim.ResponderId))
                    failReason = TradeOutcomeReason.RefusedOutOfRange;
                else if (workingInventoriesScratch[pIdx].GetQuantity(offer.OfferedKind) < offer.OfferedQuantity ||
                         workingInventoriesScratch[rIdx].GetQuantity(offer.RequestedKind) < offer.RequestedQuantity)
                    failReason = TradeOutcomeReason.RefusedInsufficientStock;
                else if (!workingInventoriesScratch[pIdx].CanSwap(offer.OfferedKind, offer.OfferedQuantity, offer.RequestedKind, offer.RequestedQuantity) ||
                         !workingInventoriesScratch[rIdx].CanSwap(offer.RequestedKind, offer.RequestedQuantity, offer.OfferedKind, offer.OfferedQuantity))
                    failReason = TradeOutcomeReason.RefusedInsufficientCapacity;
                else
                {
                    // Re-verify proposer still consents under current post-consumption inventory & needs.
                    var proposerNow = new AgentState(agents[pIdx].Id, agents[pIdx].Position, currentNeeds[pIdx],
                        agents[pIdx].Weights, agents[pIdx].CurrentAction, agents[pIdx].PerceptionRadius,
                        agents[pIdx].Decision, agents[pIdx].MemoryCount, workingInventoriesScratch[pIdx],
                        agents[pIdx].Skills, offer, agents[pIdx].LastTradeReason, workingCooldownsScratch[pIdx]);
                    double proposerGain = claim.ProposerId == HumanPlayerId ? 1d : UtilityCognitionPolicy.EvaluateOfferNetUtility(
                        proposerNow, offer.OfferedKind, offer.OfferedQuantity, offer.RequestedKind, offer.RequestedQuantity);
                    if (proposerGain <= 0d)
                        failReason = TradeOutcomeReason.RefusedProposerWithdrew;
                }

                if (failReason != TradeOutcomeReason.None)
                {
                    lastTradeReasonsScratch[rIdx] = failReason;
                    RecordTrade(new TradeRecord(nextTick, claim.OfferId, claim.ProposerId, claim.ResponderId,
                        offer.OfferedKind, offer.OfferedQuantity, offer.RequestedKind, offer.RequestedQuantity,
                        false, failReason));
                    continue;
                }

                // Atomic commit of both sides.
                workingInventoriesScratch[pIdx] = workingInventoriesScratch[pIdx].WithSwap(
                    offer.OfferedKind, offer.OfferedQuantity, offer.RequestedKind, offer.RequestedQuantity);
                workingInventoriesScratch[rIdx] = workingInventoriesScratch[rIdx].WithSwap(
                    offer.RequestedKind, offer.RequestedQuantity, offer.OfferedKind, offer.OfferedQuantity);

                workingOffersScratch[pIdx] = TradeOffer.None;
                tradedThisTickScratch[pIdx] = true;
                tradedThisTickScratch[rIdx] = true;
                workingCooldownsScratch[pIdx] = DefaultTradeCooldownTicks;
                workingCooldownsScratch[rIdx] = DefaultTradeCooldownTicks;
                lastTradeReasonsScratch[pIdx] = TradeOutcomeReason.AcceptedAndCommitted;
                lastTradeReasonsScratch[rIdx] = TradeOutcomeReason.AcceptedAndCommitted;

                AccountTradeTransfer(offer);
                RecordTrade(new TradeRecord(nextTick, offer.OfferId, claim.ProposerId, claim.ResponderId,
                    offer.OfferedKind, offer.OfferedQuantity, offer.RequestedKind, offer.RequestedQuantity,
                    true, TradeOutcomeReason.AcceptedAndCommitted));
            }

            // Refresh / expire local advertisements for the next tick.
            for (int i = 0; i < count; i++)
            {
                var currentOffer = workingOffersScratch[i];
                var intent = intentScratch[i];
                var inv = workingInventoriesScratch[i];

                bool keepExisting = currentOffer.IsValid &&
                                    !currentOffer.IsExpiredAt(nextTick) &&
                                    !tradedThisTickScratch[i] &&
                                    workingCooldownsScratch[i] == 0 &&
                                    intent.Action != AgentActionType.Flee &&
                                    !(agents[i].Id == HumanPlayerId && intent.WantsAdvertiseOffer) &&
                                    inv.GetQuantity(currentOffer.OfferedKind) >= currentOffer.OfferedQuantity;

                if (keepExisting)
                    continue;

                if (intent.WantsAdvertiseOffer &&
                    !tradedThisTickScratch[i] &&
                    workingCooldownsScratch[i] == 0 &&
                    inv.CanSwap(intent.AdvertiseOfferKind, intent.AdvertiseOfferQuantity,
                                intent.AdvertiseRequestKind, intent.AdvertiseRequestQuantity))
                {
                    workingOffersScratch[i] = new TradeOffer(
                        ++nextOfferId,
                        agents[i].Id,
                        intent.AdvertiseOfferKind,
                        intent.AdvertiseOfferQuantity,
                        intent.AdvertiseRequestKind,
                        intent.AdvertiseRequestQuantity,
                        nextTick,
                        nextTick + DefaultOfferLifetimeTicks);
                }
                else
                {
                    workingOffersScratch[i] = TradeOffer.None;
                }
            }
        }

        private void AccountTradeTransfer(TradeOffer offer)
        {
            if (offer.OfferedKind == ResourceKind.Food) foodTraded += offer.OfferedQuantity;
            else if (offer.OfferedKind == ResourceKind.Fuel) fuelTraded += offer.OfferedQuantity;

            if (offer.RequestedKind == ResourceKind.Food) foodTraded += offer.RequestedQuantity;
            else if (offer.RequestedKind == ResourceKind.Fuel) fuelTraded += offer.RequestedQuantity;
        }

        private void RecordTrade(TradeRecord record)
        {
            ObserveResearchTrade(record);
            if (SocialEnabled)
                ObserveSocialTrade(record);
            if (HumanPlayerId != 0)
                RecordPlayerTrade(record);
            if (record.Accepted) completedTrades++;
            else refusedTrades++;

            if (recentTrades.Count == RecentTradeCapacity)
                recentTrades.Dequeue();
            recentTrades.Enqueue(record);
        }

        public void Reset()
        {
            researchResidents?.Clear();
            if (ResearchMode == CognitiveResearchMode.Assisted)
                CancelPendingReasoning();
            InitializeWorldState();
            clock.Reset();
            if (settlementScenario != null)
                InitializeSettlement();
            else if (HumanPlayerId != 0)
                ResetPlayer();
            CognitiveObservationReset?.Invoke();
        }

        private void InitializeWorldState()
        {
            ResetSocialState();
            uint randomState = unchecked((uint)Seed);
            agents = new AgentState[PopulationAtReset];
            memories = new AgentMemory[PopulationAtReset];
            hasExploreTarget = new bool[PopulationAtReset];
            exploreTargets = new WorldPosition[PopulationAtReset];
            lastRefusedOfferId = new long[PopulationAtReset];

            initialWorldFood = 0d;
            initialInventoryFood = 0;
            naturalFoodRegrowth = 0d;
            debugFoodInjections = 0d;
            debugFoodRemovals = 0d;
            foodHarvested = 0d;
            foodConsumed = 0d;
            foodTraded = 0;

            initialWorldFuel = 0;
            initialInventoryFuel = 0;
            naturalFuelRegrowth = 0;
            debugFuelInjections = 0;
            debugFuelRemovals = 0;
            fuelHarvested = 0;
            fuelConsumed = 0;
            fuelTraded = 0;

            completedTrades = 0;
            refusedTrades = 0;
            nextOfferId = 0;
            recentTrades.Clear();

            if (cognitionPolicy == null)
            {
                for (int index = 0; index < agents.Length; index++)
                {
                    double x = NextFraction(ref randomState) * WorldWidth;
                    double y = NextFraction(ref randomState) * WorldHeight;
                    agents[index] = new AgentState(index + 1, new WorldPosition(x, y));
                    memories[index] = new AgentMemory();
                }

                foodSources = Array.Empty<FoodSourceState>();
                fuelSources = Array.Empty<FuelSourceState>();
                restLocations = Array.Empty<RestLocationState>();
                dangerSources = Array.Empty<DangerSourceState>();
                return;
            }

            for (int index = 0; index < agents.Length; index++)
            {
                double x = NextFraction(ref randomState) * WorldWidth;
                double y = NextFraction(ref randomState) * WorldHeight;

                double hunger = 0.15d + NextFraction(ref randomState) * 0.55d;
                double fatigue = 0.10d + NextFraction(ref randomState) * 0.50d;

                double hungerWeight = 0.75d + NextFraction(ref randomState) * 0.60d;
                double fatigueWeight = 0.75d + NextFraction(ref randomState) * 0.60d;
                double safetyWeight = 0.70d + NextFraction(ref randomState) * 0.75d;
                double curiosity = 0.15d + NextFraction(ref randomState) * 0.70d;
                double riskTolerance = 0.15d + NextFraction(ref randomState) * 0.70d;

                AgentSkills skills = AgentSkills.Default;
                if (resourceCirculationEnabled)
                {
                    // Spatial + productivity differentiation encourages voluntary specialization without locking jobs.
                    bool westAffinity = (index % 2) == 0;
                    x = (westAffinity ? (0.14d + NextFraction(ref randomState) * 0.34d) : (0.52d + NextFraction(ref randomState) * 0.34d)) * WorldWidth;
                    y = (0.18d + NextFraction(ref randomState) * 0.64d) * WorldHeight;

                    double foodEff = westAffinity ? (1.10d + NextFraction(ref randomState) * 0.30d) : (0.65d + NextFraction(ref randomState) * 0.35d);
                    double fuelEff = westAffinity ? (0.65d + NextFraction(ref randomState) * 0.35d) : (1.10d + NextFraction(ref randomState) * 0.30d);
                    skills = new AgentSkills(foodEff, fuelEff);
                }

                agents[index] = new AgentState(
                    index + 1,
                    new WorldPosition(x, y),
                    new AgentNeeds(hunger, fatigue, 1.0d),
                    new AgentWeights(hungerWeight, fatigueWeight, safetyWeight, curiosity, riskTolerance),
                    AgentActionType.Idle,
                    PerceptionSystem.DefaultPerceptionRadius,
                    AgentDecisionSummary.Empty,
                    0,
                    AgentInventory.Empty(),
                    skills,
                    TradeOffer.None,
                    TradeOutcomeReason.None,
                    0);
                memories[index] = new AgentMemory();
            }

            if (populateDefaultWorld)
            {
                foodSources = CreateInitialFoodSources();
                fuelSources = resourceCirculationEnabled ? CreateInitialFuelSources() : Array.Empty<FuelSourceState>();
                restLocations = CreateInitialRestLocations();
            }
            else
            {
                foodSources = Array.Empty<FoodSourceState>();
                fuelSources = Array.Empty<FuelSourceState>();
                restLocations = Array.Empty<RestLocationState>();
            }

            dangerSources = Array.Empty<DangerSourceState>();
            initialWorldFood = SumFoodSources(foodSources);
            initialWorldFuel = SumFuelSources(fuelSources);
            ResetRenewal();
        }

        private FoodSourceState[] CreateInitialFoodSources()
        {
            uint state = unchecked((uint)Seed ^ 0x517CC1B7u);
            var bounds = new WorldBounds(WorldWidth, WorldHeight);

            double[] anchorX = resourceCirculationEnabled
                ? new[] { 0.22, 0.34, 0.28 }
                : new[] { 0.22, 0.78, 0.50 };
            double[] anchorY = resourceCirculationEnabled
                ? new[] { 0.26, 0.72, 0.48 }
                : new[] { 0.26, 0.74, 0.22 };
            double maxQty = renewal?.FoodCapacity ?? (resourceCirculationEnabled ? DefaultR3FoodMaxQuantity : DefaultFoodMaxQuantity);

            var list = new FoodSourceState[3];
            for (int i = 0; i < 3; i++)
            {
                double jitterX = (NextFraction(ref state) - 0.5d) * 0.10d;
                double jitterY = (NextFraction(ref state) - 0.5d) * 0.10d;
                var pos = bounds.Clamp(new WorldPosition(
                    (anchorX[i] + jitterX) * WorldWidth,
                    (anchorY[i] + jitterY) * WorldHeight));
                list[i] = new FoodSourceState(i + 1, pos, maxQty, maxQty);
            }

            return list;
        }

        private FuelSourceState[] CreateInitialFuelSources()
        {
            uint state = unchecked((uint)Seed ^ 0x7F4A7C15u);
            var bounds = new WorldBounds(WorldWidth, WorldHeight);
            double[] anchorX = { 0.78, 0.66, 0.72 };
            double[] anchorY = { 0.74, 0.28, 0.52 };

            var list = new FuelSourceState[3];
            for (int i = 0; i < 3; i++)
            {
                double jitterX = (NextFraction(ref state) - 0.5d) * 0.10d;
                double jitterY = (NextFraction(ref state) - 0.5d) * 0.10d;
                var pos = bounds.Clamp(new WorldPosition(
                    (anchorX[i] + jitterX) * WorldWidth,
                    (anchorY[i] + jitterY) * WorldHeight));
                list[i] = new FuelSourceState(i + 1, pos, renewal?.FuelCapacity ?? DefaultFuelMaxQuantity, renewal?.FuelCapacity ?? DefaultFuelMaxQuantity);
            }

            return list;
        }

        private RestLocationState[] CreateInitialRestLocations()
        {
            uint state = unchecked((uint)Seed ^ 0xA24BAED4u);
            var bounds = new WorldBounds(WorldWidth, WorldHeight);
            double[] anchorX = resourceCirculationEnabled ? new[] { 0.48, 0.52 } : new[] { 0.24, 0.76 };
            double[] anchorY = resourceCirculationEnabled ? new[] { 0.34, 0.66 } : new[] { 0.76, 0.28 };

            var list = new RestLocationState[2];
            for (int i = 0; i < 2; i++)
            {
                double jitterX = (NextFraction(ref state) - 0.5d) * 0.08d;
                double jitterY = (NextFraction(ref state) - 0.5d) * 0.08d;
                var pos = bounds.Clamp(new WorldPosition(
                    (anchorX[i] + jitterX) * WorldWidth,
                    (anchorY[i] + jitterY) * WorldHeight));
                list[i] = new RestLocationState(i + 1, pos, DefaultRestRadius);
            }

            return list;
        }

        private void EnsureScratchCapacity(int count)
        {
            if (intentScratch.Length < count) intentScratch = new AgentIntent[count];
            if (observedNeedsScratch.Length < count) observedNeedsScratch = new AgentNeeds[count];
            if (consumedFractionScratch.Length < count) consumedFractionScratch = new double[count];
            if (workingInventoriesScratch.Length < count) workingInventoriesScratch = new AgentInventory[count];
            if (workingOffersScratch.Length < count) workingOffersScratch = new TradeOffer[count];
            if (lastTradeReasonsScratch.Length < count) lastTradeReasonsScratch = new TradeOutcomeReason[count];
            if (workingCooldownsScratch.Length < count) workingCooldownsScratch = new int[count];
            if (tradedThisTickScratch.Length < count) tradedThisTickScratch = new bool[count];
            if (gatheredThisTickScratch.Length < count) gatheredThisTickScratch = new bool[count];
        }

        private int FindAgentIndex(int id)
        {
            if (id > 0 && id <= agents.Length && agents[id - 1].Id == id)
                return id - 1;

            for (int i = 0; i < agents.Length; i++)
            {
                if (agents[i].Id == id)
                    return i;
            }
            return -1;
        }

        private static int FindFoodIndex(FoodSourceState[] list, int id)
        {
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i].Id == id)
                    return i;
            }
            return -1;
        }

        private static int FindFuelIndex(FuelSourceState[] list, int id)
        {
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i].Id == id)
                    return i;
            }
            return -1;
        }

        private static int FindRestIndex(RestLocationState[] list, int id)
        {
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i].Id == id)
                    return i;
            }
            return -1;
        }

        private static double SumFoodSources(FoodSourceState[] list)
        {
            double sum = 0d;
            for (int i = 0; i < list.Length; i++) sum += list[i].Quantity;
            return sum;
        }

        private static int SumFuelSources(FuelSourceState[] list)
        {
            int sum = 0;
            for (int i = 0; i < list.Length; i++) sum += list[i].Quantity;
            return sum;
        }

        private static WorldPosition ClampMovement(
            WorldPosition from,
            WorldPosition desired,
            double maxStep,
            WorldBounds bounds)
        {
            double dx = desired.X - from.X;
            double dy = desired.Y - from.Y;
            double distSq = dx * dx + dy * dy;
            if (distSq <= maxStep * maxStep)
                return bounds.Clamp(desired);

            double dist = Math.Sqrt(distSq);
            double scale = maxStep / dist;
            return bounds.Clamp(new WorldPosition(from.X + dx * scale, from.Y + dy * scale));
        }

        private static double NextFraction(ref uint state)
        {
            state = unchecked(state * 1664525u + 1013904223u);
            return state / 4294967296d;
        }
    }

    public sealed class WorldSnapshot
    {
        private readonly MemoryEntry[][] agentMemories;
        private readonly int? inspectedAgentId;
        private readonly IReadOnlyList<MemoryEntry> inspectedMemory;

        internal WorldSnapshot(
            int seed,
            long tick,
            double width,
            double height,
            AgentState[] agents,
            FoodSourceState[] foodSources = null,
            FuelSourceState[] fuelSources = null,
            RestLocationState[] restLocations = null,
            DangerSourceState[] dangerSources = null,
            MemoryEntry[][] agentMemories = null,
            ResourceLedgerSnapshot ledger = default,
            TradeRecord[] recentTrades = null, SourceOperation[] sourceOperations = null,
            int? inspectedAgentId = null, MemoryEntry[] inspectedMemory = null, AgentState? absentTraveler = null)
        {
            Seed = seed;
            Tick = tick;
            Width = width;
            Height = height;
            Agents = Array.AsReadOnly(agents);
            FoodSources = Array.AsReadOnly(foodSources ?? Array.Empty<FoodSourceState>());
            FuelSources = Array.AsReadOnly(fuelSources ?? Array.Empty<FuelSourceState>());
            RestLocations = Array.AsReadOnly(restLocations ?? Array.Empty<RestLocationState>());
            DangerSources = Array.AsReadOnly(dangerSources ?? Array.Empty<DangerSourceState>());
            Ledger = ledger;
            RecentTrades = Array.AsReadOnly(recentTrades ?? Array.Empty<TradeRecord>());
            this.agentMemories = agentMemories;
            this.inspectedAgentId = inspectedAgentId;
            this.inspectedMemory = inspectedMemory == null ? Array.Empty<MemoryEntry>() : Array.AsReadOnly(inspectedMemory);
            SourceOperations = Array.AsReadOnly(sourceOperations ?? Array.Empty<SourceOperation>());
            AbsentTraveler = absentTraveler;
        }

        public int Seed { get; }
        public long Tick { get; }
        public double Width { get; }
        public double Height { get; }
        public IReadOnlyList<AgentState> Agents { get; }
        public IReadOnlyList<FoodSourceState> FoodSources { get; }
        public IReadOnlyList<FuelSourceState> FuelSources { get; }
        public IReadOnlyList<RestLocationState> RestLocations { get; }
        public IReadOnlyList<DangerSourceState> DangerSources { get; }
        public ResourceLedgerSnapshot Ledger { get; }
        public IReadOnlyList<SourceOperation> SourceOperations { get; }
        public IReadOnlyList<TradeRecord> RecentTrades { get; }
        public AgentState? AbsentTraveler { get; }

        public IReadOnlyList<MemoryEntry> GetAgentMemory(int agentId)
        {
            if (agentMemories == null)
                return agentId == inspectedAgentId ? inspectedMemory : Array.Empty<MemoryEntry>();

            for (int i = 0; i < Agents.Count; i++)
            {
                if (Agents[i].Id == agentId)
                    return Array.AsReadOnly(agentMemories[i]);
            }

            return Array.Empty<MemoryEntry>();
        }

        public bool VerifyConservation(out double foodDiscrepancy, out int fuelDiscrepancy)
        {
            double worldFood = 0d;
            for (int i = 0; i < FoodSources.Count; i++) worldFood += FoodSources[i].Quantity;

            int worldFuel = 0;
            for (int i = 0; i < FuelSources.Count; i++) worldFuel += FuelSources[i].Quantity;

            int invFood = AbsentTraveler?.Inventory.Food ?? 0;
            int invFuel = AbsentTraveler?.Inventory.Fuel ?? 0;
            for (int i = 0; i < Agents.Count; i++)
            {
                invFood += Agents[i].Inventory.Food;
                invFuel += Agents[i].Inventory.Fuel;
            }

            foodDiscrepancy = (worldFood + invFood) - Ledger.ExpectedTotalFood;
            fuelDiscrepancy = (worldFuel + invFuel) - Ledger.ExpectedTotalFuel;
            return Math.Abs(foodDiscrepancy) <= 1e-6d && fuelDiscrepancy == 0;
        }
    }
}
