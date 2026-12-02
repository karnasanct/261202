using System;
using System.Collections.Generic;

namespace Game.Simulation.Core
{
    public sealed class SimulationWorld
    {
        public const double Width = 100;
        public const double Height = 100;
        public const int InitialAgentCount = 8;

        public const double DefaultFoodMaxQuantity = 60.0d;
        public const double DefaultRestRadius = 5.5d;
        public const double DefaultDangerRadius = 16.0d;
        public const double DefaultDangerIntensity = 0.9d;

        public const double EatAmountPerTick = 1.5d;
        public const double HungerRecoveryPerEat = 0.085d;
        public const double HungerDriftPerTick = 0.0045d;
        public const double FatigueRecoveryPerTick = 0.032d;
        public const double ActiveFatigueDriftPerTick = 0.0032d;
        public const double IdleFatigueDriftPerTick = 0.0012d;
        public const double AuthoritativeInteractionRange = 3.25d;
        public const double AuthoritativeMaxMoveSpeedPerTick = 2.0d;

        private readonly WorldClock clock;
        private readonly IAgentDecisionPolicy legacyPolicy;
        private readonly ICognitionPolicy cognitionPolicy;
        private readonly bool populateDefaultWorld;

        private AgentState[] agents;
        private AgentMemory[] memories;
        private bool[] hasExploreTarget;
        private WorldPosition[] exploreTargets;

        private FoodSourceState[] foodSources;
        private RestLocationState[] restLocations;
        private DangerSourceState[] dangerSources;

        // Reusable per-tick scratch buffers to avoid per-tick GC allocations in Step().
        private readonly AgentObservationBuffer observationBuffer = new AgentObservationBuffer();
        private AgentIntent[] intentScratch = Array.Empty<AgentIntent>();
        private AgentNeeds[] observedNeedsScratch = Array.Empty<AgentNeeds>();
        private double[] consumedFractionScratch = Array.Empty<double>();
        private readonly List<EatClaim> eatClaimsScratch = new List<EatClaim>(16);

        private readonly struct EatClaim
        {
            public EatClaim(int agentIndex, int agentId, int foodIndex, int foodId, double distanceSquared)
            {
                AgentIndex = agentIndex;
                AgentId = agentId;
                FoodIndex = foodIndex;
                FoodId = foodId;
                DistanceSquared = distanceSquared;
            }

            public int AgentIndex { get; }
            public int AgentId { get; }
            public int FoodIndex { get; }
            public int FoodId { get; }
            public double DistanceSquared { get; }
        }

        private sealed class EatClaimComparer : IComparer<EatClaim>
        {
            public static readonly EatClaimComparer Instance = new EatClaimComparer();

            public int Compare(EatClaim x, EatClaim y)
            {
                int foodCmp = x.FoodId.CompareTo(y.FoodId);
                if (foodCmp != 0) return foodCmp;

                // Deterministic finite-food conflict resolution:
                // closest valid claimant eats first; exact distance ties break by lowest AgentId.
                int distCmp = x.DistanceSquared.CompareTo(y.DistanceSquared);
                if (distCmp != 0) return distCmp;

                return x.AgentId.CompareTo(y.AgentId);
            }
        }

        public SimulationWorld(int seed = 0, IAgentDecisionPolicy policy = null,
            int ticksPerSecond = WorldClock.DefaultTicksPerSecond, int population = InitialAgentCount,
            double width = Width, double height = Height)
            : this(seed, policy ?? new PlaceholderDecisionPolicy(), null, ticksPerSecond, population, width, height, false)
        {
        }

        public SimulationWorld(int seed, ICognitionPolicy cognitionPolicy,
            int ticksPerSecond = WorldClock.DefaultTicksPerSecond, int population = InitialAgentCount,
            double width = Width, double height = Height, bool populateDefaultWorld = true)
            : this(seed, null, cognitionPolicy ?? throw new ArgumentNullException(nameof(cognitionPolicy)),
                ticksPerSecond, population, width, height, populateDefaultWorld)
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
                cognitionPolicy ?? new UtilityCognitionPolicy(),
                ticksPerSecond,
                population,
                width,
                height,
                populateDefaultWorld);
        }

        private SimulationWorld(
            int seed,
            IAgentDecisionPolicy legacyPolicy,
            ICognitionPolicy cognitionPolicy,
            int ticksPerSecond,
            int population,
            double width,
            double height,
            bool populateDefaultWorld)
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

        public WorldSnapshot GetSnapshot()
        {
            MemoryEntry[][] memoryCopies = null;
            if (cognitionPolicy != null && memories.Length > 0)
            {
                memoryCopies = new MemoryEntry[memories.Length][];
                for (int i = 0; i < memories.Length; i++)
                    memoryCopies[i] = memories[i].CopyEntries();
            }

            return new WorldSnapshot(
                Seed,
                Tick,
                WorldWidth,
                WorldHeight,
                agents,
                foodSources.Length == 0 ? Array.Empty<FoodSourceState>() : (FoodSourceState[])foodSources.Clone(),
                restLocations.Length == 0 ? Array.Empty<RestLocationState>() : (RestLocationState[])restLocations.Clone(),
                dangerSources.Length == 0 ? Array.Empty<DangerSourceState>() : (DangerSourceState[])dangerSources.Clone(),
                memoryCopies);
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
            RegisterAgent(id, position, AgentNeeds.Default, AgentWeights.Default, PerceptionSystem.DefaultPerceptionRadius);
        }

        public void RegisterAgent(int id, WorldPosition position, AgentNeeds needs, AgentWeights weights,
            double perceptionRadius = PerceptionSystem.DefaultPerceptionRadius)
        {
            if (id <= 0)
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

            agents[nextLength - 1] = new AgentState(
                id, position, needs, weights, AgentActionType.Idle, perceptionRadius, AgentDecisionSummary.Empty, 0);
            memories[nextLength - 1] = new AgentMemory();
            hasExploreTarget[nextLength - 1] = false;
            exploreTargets[nextLength - 1] = default;
        }

        public void SetFoodSources(params FoodSourceState[] sources)
        {
            if (sources == null)
                throw new ArgumentNullException(nameof(sources));

            var copy = new FoodSourceState[sources.Length];
            var bounds = new WorldBounds(WorldWidth, WorldHeight);
            for (int i = 0; i < sources.Length; i++)
            {
                var s = sources[i];
                copy[i] = new FoodSourceState(s.Id, bounds.Clamp(s.Position), s.Quantity, s.MaxQuantity);
            }

            foodSources = copy;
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

            var next = new FoodSourceState[foodSources.Length - 1];
            if (index > 0)
                Array.Copy(foodSources, 0, next, 0, index);
            if (index < foodSources.Length - 1)
                Array.Copy(foodSources, index + 1, next, index, foodSources.Length - index - 1);

            foodSources = next;
            return true;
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
                    next[i] = new FoodSourceState(existing.Id, existing.Position, updated, existing.MaxQuantity);
                    foodSources = next;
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
                return;
            }

            var next = new FoodSourceState[foodSources.Length];
            for (int i = 0; i < foodSources.Length; i++)
            {
                var existing = foodSources[i];
                next[i] = new FoodSourceState(existing.Id, existing.Position, existing.MaxQuantity, existing.MaxQuantity);
            }

            foodSources = next;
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
            var nextAgents = new AgentState[agents.Length];

            for (int index = 0; index < agents.Length; index++)
            {
                var agent = agents[index];
                var desired = legacyPolicy.Decide(agent, nextTick);
                var bounded = new WorldPosition(
                    Math.Clamp(desired.X, 0, WorldWidth),
                    Math.Clamp(desired.Y, 0, WorldHeight));
                nextAgents[index] = new AgentState(agent.Id, bounded);
            }

            // Publish the next tick only after every decision succeeds.
            clock.Step();
            agents = nextAgents;
        }

        private void StepCognition()
        {
            long nextTick = checked(Tick + 1);
            int count = agents.Length;
            var bounds = new WorldBounds(WorldWidth, WorldHeight);

            if (intentScratch.Length < count)
                intentScratch = new AgentIntent[count];
            if (observedNeedsScratch.Length < count)
                observedNeedsScratch = new AgentNeeds[count];
            if (consumedFractionScratch.Length < count)
                consumedFractionScratch = new double[count];

            var observedNeeds = observedNeedsScratch;

            // Phase 1 & 2: Snapshot-consistent perception, memory update, and pure intent generation.
            // Every agent observes the same tick-start world state before any action mutates the world.
            for (int i = 0; i < count; i++)
            {
                var agent = agents[i];
                var memory = memories[i];

                PerceptionSystem.ObserveAndUpdateMemory(
                    agent.Position,
                    agent.PerceptionRadius,
                    nextTick,
                    foodSources,
                    restLocations,
                    dangerSources,
                    memory,
                    observationBuffer);

                double perceivedSafety = PerceptionSystem.ComputePerceivedSafety(
                    agent.Position, agent.Weights, observationBuffer, memory);

                observedNeeds[i] = new AgentNeeds(agent.Needs.Hunger, agent.Needs.Fatigue, perceivedSafety);

                var observedSelf = new AgentState(
                    agent.Id,
                    agent.Position,
                    observedNeeds[i],
                    agent.Weights,
                    agent.CurrentAction,
                    agent.PerceptionRadius,
                    agent.Decision,
                    memory.Count);

                var perceptionView = new AgentPerceptionView(
                    observationBuffer.VisibleFood,
                    observationBuffer.VisibleRest,
                    observationBuffer.VisibleDanger);

                intentScratch[i] = cognitionPolicy.Decide(
                    observedSelf,
                    perceptionView,
                    memory.Entries,
                    bounds,
                    Seed,
                    nextTick,
                    hasExploreTarget[i],
                    exploreTargets[i]);
            }

            // Phase 3: Authoritative validation, conflict resolution, and state application.
            var nextFood = foodSources.Length == 0
                ? Array.Empty<FoodSourceState>()
                : (FoodSourceState[])foodSources.Clone();

            eatClaimsScratch.Clear();
            double interactionRangeSq = AuthoritativeInteractionRange * AuthoritativeInteractionRange;

            for (int i = 0; i < count; i++)
            {
                consumedFractionScratch[i] = 0d;
                var intent = intentScratch[i];
                if (intent.Action != AgentActionType.Eat || intent.TargetEntityId <= 0)
                    continue;

                int foodIdx = FindFoodIndex(nextFood, intent.TargetEntityId);
                if (foodIdx < 0 || nextFood[foodIdx].IsDepleted)
                    continue;

                double distSq = PerceptionSystem.DistanceSquared(agents[i].Position, nextFood[foodIdx].Position);
                if (distSq <= interactionRangeSq)
                {
                    eatClaimsScratch.Add(new EatClaim(i, agents[i].Id, foodIdx, nextFood[foodIdx].Id, distSq));
                }
            }

            if (eatClaimsScratch.Count > 1)
                eatClaimsScratch.Sort(EatClaimComparer.Instance);

            for (int c = 0; c < eatClaimsScratch.Count; c++)
            {
                var claim = eatClaimsScratch[c];
                var food = nextFood[claim.FoodIndex];
                if (food.IsDepleted)
                    continue;

                double consumed = Math.Min(EatAmountPerTick, food.Quantity);
                double remaining = Math.Max(0d, food.Quantity - consumed);
                nextFood[claim.FoodIndex] = new FoodSourceState(food.Id, food.Position, remaining, food.MaxQuantity);
                consumedFractionScratch[claim.AgentIndex] = consumed / EatAmountPerTick;
            }

            var nextAgents = new AgentState[count];
            for (int i = 0; i < count; i++)
            {
                var agent = agents[i];
                var intent = intentScratch[i];

                // Clamp movement to authoritative max speed per tick (no teleportation) and world bounds.
                WorldPosition nextPos = ClampMovement(agent.Position, intent.DesiredPosition,
                    AuthoritativeMaxMoveSpeedPerTick, bounds);

                double hunger = observedNeeds[i].Hunger;
                double fatigue = observedNeeds[i].Fatigue;
                double safety = observedNeeds[i].PerceivedSafety;

                double consumedFraction = consumedFractionScratch[i];
                if (consumedFraction > 0d)
                {
                    hunger -= HungerRecoveryPerEat * consumedFraction;
                }
                else
                {
                    hunger += HungerDriftPerTick;
                }

                bool rested = false;
                if (intent.Action == AgentActionType.Rest && intent.TargetEntityId > 0)
                {
                    int restIdx = FindRestIndex(restLocations, intent.TargetEntityId);
                    if (restIdx >= 0)
                    {
                        var rest = restLocations[restIdx];
                        if (PerceptionSystem.DistanceSquared(agent.Position, rest.Position) <= rest.Radius * rest.Radius)
                        {
                            fatigue -= FatigueRecoveryPerTick;
                            rested = true;
                        }
                    }
                }

                if (!rested)
                {
                    fatigue += intent.Action == AgentActionType.Idle
                        ? IdleFatigueDriftPerTick
                        : ActiveFatigueDriftPerTick;
                }

                var nextNeeds = new AgentNeeds(hunger, fatigue, safety);
                hasExploreTarget[i] = intent.HasExploreTarget;
                exploreTargets[i] = intent.ExploreTarget;

                nextAgents[i] = new AgentState(
                    agent.Id,
                    nextPos,
                    nextNeeds,
                    agent.Weights,
                    intent.Action,
                    agent.PerceptionRadius,
                    intent.Decision,
                    memories[i].Count);
            }

            // Publish atomically after all phases succeed.
            clock.Step();
            foodSources = nextFood;
            agents = nextAgents;
        }

        public void Reset()
        {
            InitializeWorldState();
            clock.Reset();
        }

        private void InitializeWorldState()
        {
            uint randomState = unchecked((uint)Seed);
            agents = new AgentState[PopulationAtReset];
            memories = new AgentMemory[PopulationAtReset];
            hasExploreTarget = new bool[PopulationAtReset];
            exploreTargets = new WorldPosition[PopulationAtReset];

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

                agents[index] = new AgentState(
                    index + 1,
                    new WorldPosition(x, y),
                    new AgentNeeds(hunger, fatigue, 1.0d),
                    new AgentWeights(hungerWeight, fatigueWeight, safetyWeight, curiosity, riskTolerance),
                    AgentActionType.Idle,
                    PerceptionSystem.DefaultPerceptionRadius,
                    AgentDecisionSummary.Empty,
                    0);
                memories[index] = new AgentMemory();
            }

            if (populateDefaultWorld)
            {
                foodSources = CreateInitialFoodSources();
                restLocations = CreateInitialRestLocations();
            }
            else
            {
                foodSources = Array.Empty<FoodSourceState>();
                restLocations = Array.Empty<RestLocationState>();
            }

            dangerSources = Array.Empty<DangerSourceState>();
        }

        private FoodSourceState[] CreateInitialFoodSources()
        {
            uint state = unchecked((uint)Seed ^ 0x517CC1B7u);
            var bounds = new WorldBounds(WorldWidth, WorldHeight);
            double[] anchorX = { 0.22, 0.78, 0.50 };
            double[] anchorY = { 0.26, 0.74, 0.22 };

            var list = new FoodSourceState[3];
            for (int i = 0; i < 3; i++)
            {
                double jitterX = (NextFraction(ref state) - 0.5d) * 0.14d;
                double jitterY = (NextFraction(ref state) - 0.5d) * 0.14d;
                var pos = bounds.Clamp(new WorldPosition(
                    (anchorX[i] + jitterX) * WorldWidth,
                    (anchorY[i] + jitterY) * WorldHeight));
                list[i] = new FoodSourceState(i + 1, pos, DefaultFoodMaxQuantity, DefaultFoodMaxQuantity);
            }

            return list;
        }

        private RestLocationState[] CreateInitialRestLocations()
        {
            uint state = unchecked((uint)Seed ^ 0xA24BAED4u);
            var bounds = new WorldBounds(WorldWidth, WorldHeight);
            double[] anchorX = { 0.24, 0.76 };
            double[] anchorY = { 0.76, 0.28 };

            var list = new RestLocationState[2];
            for (int i = 0; i < 2; i++)
            {
                double jitterX = (NextFraction(ref state) - 0.5d) * 0.12d;
                double jitterY = (NextFraction(ref state) - 0.5d) * 0.12d;
                var pos = bounds.Clamp(new WorldPosition(
                    (anchorX[i] + jitterX) * WorldWidth,
                    (anchorY[i] + jitterY) * WorldHeight));
                list[i] = new RestLocationState(i + 1, pos, DefaultRestRadius);
            }

            return list;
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

        private static int FindRestIndex(RestLocationState[] list, int id)
        {
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i].Id == id)
                    return i;
            }

            return -1;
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
            // Fixed 32-bit LCG keeps initialization stable across runtime versions.
            state = unchecked(state * 1664525u + 1013904223u);
            return state / 4294967296d;
        }
    }

    public sealed class WorldSnapshot
    {
        private readonly MemoryEntry[][] agentMemories;

        internal WorldSnapshot(
            int seed,
            long tick,
            double width,
            double height,
            AgentState[] agents,
            FoodSourceState[] foodSources = null,
            RestLocationState[] restLocations = null,
            DangerSourceState[] dangerSources = null,
            MemoryEntry[][] agentMemories = null)
        {
            Seed = seed;
            Tick = tick;
            Width = width;
            Height = height;
            // The simulation replaces the agent array when publishing changes.
            Agents = Array.AsReadOnly(agents);
            FoodSources = Array.AsReadOnly(foodSources ?? Array.Empty<FoodSourceState>());
            RestLocations = Array.AsReadOnly(restLocations ?? Array.Empty<RestLocationState>());
            DangerSources = Array.AsReadOnly(dangerSources ?? Array.Empty<DangerSourceState>());
            this.agentMemories = agentMemories;
        }

        public int Seed { get; }
        public long Tick { get; }
        public double Width { get; }
        public double Height { get; }
        public IReadOnlyList<AgentState> Agents { get; }
        public IReadOnlyList<FoodSourceState> FoodSources { get; }
        public IReadOnlyList<RestLocationState> RestLocations { get; }
        public IReadOnlyList<DangerSourceState> DangerSources { get; }

        public IReadOnlyList<MemoryEntry> GetAgentMemory(int agentId)
        {
            if (agentMemories == null)
                return Array.Empty<MemoryEntry>();

            for (int i = 0; i < Agents.Count; i++)
            {
                if (Agents[i].Id == agentId)
                    return Array.AsReadOnly(agentMemories[i]);
            }

            return Array.Empty<MemoryEntry>();
        }
    }
}
