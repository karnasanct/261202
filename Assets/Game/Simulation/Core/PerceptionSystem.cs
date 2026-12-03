using System;
using System.Collections.Generic;

namespace Game.Simulation.Core
{
    public sealed class AgentMemory
    {
        public const int DefaultCapacity = 16;
        public const long DefaultMaxAgeTicks = 240;

        private readonly List<MemoryEntry> entries;
        private readonly int capacity;
        private readonly long maxAgeTicks;

        public AgentMemory(int capacity = DefaultCapacity, long maxAgeTicks = DefaultMaxAgeTicks)
        {
            if (capacity <= 0)
                throw new ArgumentOutOfRangeException(nameof(capacity));
            if (maxAgeTicks <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxAgeTicks));

            this.capacity = capacity;
            this.maxAgeTicks = maxAgeTicks;
            entries = new List<MemoryEntry>(capacity);
        }

        public int Capacity => capacity;
        public long MaxAgeTicks => maxAgeTicks;
        public int Count => entries.Count;
        public IReadOnlyList<MemoryEntry> Entries => entries;

        public void Clear() => entries.Clear();

        public MemoryEntry[] CopyEntries()
        {
            return entries.Count == 0 ? Array.Empty<MemoryEntry>() : entries.ToArray();
        }

        public void DecayAndExpire(long currentTick)
        {
            double decayStep = 1.0d / maxAgeTicks;
            for (int index = entries.Count - 1; index >= 0; index--)
            {
                var entry = entries[index];
                long age = currentTick - entry.LastObservedTick;
                if (age <= 0)
                    continue;

                double nextConfidence = entry.Confidence - decayStep;
                if (age >= maxAgeTicks || nextConfidence <= 1e-6d)
                {
                    entries.RemoveAt(index);
                }
                else
                {
                    entries[index] = new MemoryEntry(
                        entry.Kind,
                        entry.EntityId,
                        entry.LastSeenPosition,
                        entry.LastObservedTick,
                        nextConfidence,
                        entry.LastKnownValue);
                }
            }
        }

        public void Upsert(MemoryEntry entry)
        {
            for (int index = 0; index < entries.Count; index++)
            {
                if (entries[index].Kind == entry.Kind && entries[index].EntityId == entry.EntityId)
                {
                    entries[index] = entry;
                    return;
                }
            }

            if (entries.Count >= capacity)
            {
                int evictIndex = FindEvictionIndex();
                entries[evictIndex] = entry;
                return;
            }

            entries.Add(entry);
        }

        public void Remove(WorldEntityKind kind, int entityId)
        {
            for (int index = entries.Count - 1; index >= 0; index--)
            {
                if (entries[index].Kind == kind && entries[index].EntityId == entityId)
                {
                    entries.RemoveAt(index);
                    return;
                }
            }
        }

        public void RemoveAt(int index)
        {
            entries.RemoveAt(index);
        }

        private int FindEvictionIndex()
        {
            int worstIndex = 0;
            for (int index = 1; index < entries.Count; index++)
            {
                var candidate = entries[index];
                var worst = entries[worstIndex];
                if (candidate.Confidence < worst.Confidence - 1e-9d ||
                    (Math.Abs(candidate.Confidence - worst.Confidence) <= 1e-9d &&
                     candidate.LastObservedTick < worst.LastObservedTick))
                {
                    worstIndex = index;
                }
            }

            return worstIndex;
        }
    }

    /// <summary>
    /// Flat-array spatial hash grid rebuilt once per tick in O(N) with zero per-tick allocations.
    /// Avoids O(N^2) all-pairs peer scans at large populations.
    /// </summary>
    public sealed class LocalSpatialGrid
    {
        private int cols;
        private int rows;
        private double inverseCellSize;
        private int[] cellStarts = Array.Empty<int>();
        private int[] cellEnds = Array.Empty<int>();
        private int[] agentCells = Array.Empty<int>();
        private int[] orderedIndices = Array.Empty<int>();
        private WorldPosition[] orderedPositions = Array.Empty<WorldPosition>();
        private double[] nearestDistances = Array.Empty<double>();

        public void Rebuild(AgentState[] agents, double worldWidth, double worldHeight, double cellSize)
        {
            double safeCell = cellSize > 1.0d ? cellSize : 1.0d;
            inverseCellSize = 1.0d / safeCell;
            cols = Math.Max(1, Math.Min(64, (int)Math.Ceiling(worldWidth * inverseCellSize)));
            rows = Math.Max(1, Math.Min(64, (int)Math.Ceiling(worldHeight * inverseCellSize)));
            int totalCells = cols * rows;

            if (cellStarts.Length < totalCells)
            {
                cellStarts = new int[totalCells];
                cellEnds = new int[totalCells];
            }
            Array.Clear(cellEnds, 0, totalCells);
            int count = agents.Length;
            if (orderedIndices.Length < count)
            {
                agentCells = new int[count];
                orderedIndices = new int[count];
                orderedPositions = new WorldPosition[count];
            }

            for (int i = 0; i < count; i++)
            {
                int cell = GetCellIndex(agents[i].Position);
                agentCells[i] = cell;
                cellEnds[cell]++;
            }
            int offset = 0;
            for (int cell = 0; cell < totalCells; cell++)
            {
                int length = cellEnds[cell];
                cellStarts[cell] = offset;
                cellEnds[cell] = offset;
                offset += length;
            }
            // Match the old head-insertion lists: reverse registration order within each cell.
            for (int i = count - 1; i >= 0; i--)
            {
                int slot = cellEnds[agentCells[i]]++;
                orderedIndices[slot] = i;
                orderedPositions[slot] = agents[i].Position;
            }
        }

        // Historical cell traversal for legacy replay and its reference fixture.
        public void QueryPeers(
            int selfIndex,
            WorldPosition origin,
            double radius,
            AgentState[] agents,
            List<PeerObservation> output,
            int maxPeers) => QueryPeers(selfIndex, origin, radius, agents, output, maxPeers, false,
                useLegacyPeerOrder: true);

        public void QueryNearestPeers(int selfIndex, WorldPosition origin, double radius, AgentState[] agents,
            List<PeerObservation> output, int maxPeers) =>
            QueryPeers(selfIndex, origin, radius, agents, output, maxPeers, false);

        internal void QueryPeers(
            int selfIndex,
            WorldPosition origin,
            double radius,
            AgentState[] agents,
            List<PeerObservation> output,
            int maxPeers,
            bool useTickStartPositions,
            bool useLegacyPeerOrder = false,
            int hiddenOfferProposer = 0,
            Func<WorldEntityKind, int, bool> visible = null)
        {
            if (!useLegacyPeerOrder)
                output.Clear();
            if (cols <= 0 || rows <= 0 || agents.Length <= 1 || maxPeers <= 0)
                return;

            maxPeers = Math.Min(maxPeers, agents.Length - 1);
            if (!useLegacyPeerOrder && nearestDistances.Length < maxPeers)
                nearestDistances = new double[maxPeers];

            double radiusSq = radius * radius;
            int minCx = ClampCell((int)((origin.X - radius) * inverseCellSize), cols);
            int maxCx = ClampCell((int)((origin.X + radius) * inverseCellSize), cols);
            int minCy = ClampCell((int)((origin.Y - radius) * inverseCellSize), rows);
            int maxCy = ClampCell((int)((origin.Y + radius) * inverseCellSize), rows);

            for (int cy = minCy; cy <= maxCy; cy++)
            {
                int rowOffset = cy * cols;
                for (int cx = minCx; cx <= maxCx; cx++)
                {
                    int cell = rowOffset + cx;
                    int end = cellEnds[cell];
                    for (int slot = cellStarts[cell]; slot < end; slot++)
                    {
                        int idx = orderedIndices[slot];
                        if (idx == selfIndex)
                            continue;
                        var position = useTickStartPositions ? orderedPositions[slot] : agents[idx].Position;
                        double distanceSq = PerceptionSystem.DistanceSquared(origin, position);
                        if (!(distanceSq <= radiusSq))
                            continue;
                        if (!useLegacyPeerOrder && output.Count == maxPeers &&
                            distanceSq > nearestDistances[maxPeers - 1])
                            continue;

                        ref readonly var peer = ref agents[idx];
                        if (visible != null && !visible(WorldEntityKind.Peer, peer.Id))
                            continue;
                        var offer = peer.Id == hiddenOfferProposer ? TradeOffer.None : peer.ActiveOffer;
                        var observation = new PeerObservation(peer.Id, position, offer);
                        if (useLegacyPeerOrder)
                        {
                            output.Add(observation);
                            if (output.Count >= maxPeers)
                                return;
                        }
                        else
                        {
                            InsertNearest(output, observation, distanceSq, maxPeers);
                        }
                    }
                }
            }
        }

        // The list stays sorted and never grows past the observation cap.
        private void InsertNearest(List<PeerObservation> output, PeerObservation candidate,
            double distanceSq, int maxPeers)
        {
            int index = output.Count;
            while (index > 0)
            {
                double peerDistanceSq = nearestDistances[index - 1];
                if (peerDistanceSq < distanceSq ||
                    (peerDistanceSq == distanceSq && output[index - 1].PeerId < candidate.PeerId))
                    break;
                index--;
            }
            if (index == maxPeers)
                return;
            if (output.Count == maxPeers)
                output.RemoveAt(maxPeers - 1);
            Array.Copy(nearestDistances, index, nearestDistances, index + 1, output.Count - index);
            nearestDistances[index] = distanceSq;
            output.Insert(index, candidate);
        }

        private int GetCellIndex(WorldPosition pos)
        {
            int cx = ClampCell((int)(pos.X * inverseCellSize), cols);
            int cy = ClampCell((int)(pos.Y * inverseCellSize), rows);
            return cy * cols + cx;
        }

        private static int ClampCell(int value, int limit)
        {
            if (value < 0) return 0;
            return value >= limit ? limit - 1 : value;
        }
    }

    public sealed class AgentObservationBuffer
    {
        public const int MaxObservedPeers = 12;

        public List<FoodSourceState> VisibleFood { get; } = new List<FoodSourceState>(8);
        public List<FuelSourceState> VisibleFuel { get; } = new List<FuelSourceState>(8);
        public List<RestLocationState> VisibleRest { get; } = new List<RestLocationState>(4);
        public List<DangerSourceState> VisibleDanger { get; } = new List<DangerSourceState>(4);
        public List<PeerObservation> VisiblePeers { get; } = new List<PeerObservation>(MaxObservedPeers);

        public void Clear()
        {
            VisibleFood.Clear();
            VisibleFuel.Clear();
            VisibleRest.Clear();
            VisibleDanger.Clear();
            VisiblePeers.Clear();
        }
    }

    public readonly struct AgentPerceptionView
    {
        private static readonly IReadOnlyList<FuelSourceState> EmptyFuel = Array.Empty<FuelSourceState>();
        private static readonly IReadOnlyList<PeerObservation> EmptyPeers = Array.Empty<PeerObservation>();

        public AgentPerceptionView(
            IReadOnlyList<FoodSourceState> visibleFood,
            IReadOnlyList<RestLocationState> visibleRest,
            IReadOnlyList<DangerSourceState> visibleDanger)
            : this(visibleFood, EmptyFuel, visibleRest, visibleDanger, EmptyPeers)
        {
        }

        public AgentPerceptionView(
            IReadOnlyList<FoodSourceState> visibleFood,
            IReadOnlyList<FuelSourceState> visibleFuel,
            IReadOnlyList<RestLocationState> visibleRest,
            IReadOnlyList<DangerSourceState> visibleDanger,
            IReadOnlyList<PeerObservation> visiblePeers,
            IReadOnlyDictionary<int, SocialRelationship> relationships = null,
            int walkingTicksPerSecond = 0)
        {
            VisibleFood = visibleFood;
            VisibleFuel = visibleFuel;
            VisibleRest = visibleRest;
            VisibleDanger = visibleDanger;
            VisiblePeers = visiblePeers;
            Relationships = relationships;
            WalkingTicksPerSecond = walkingTicksPerSecond;
        }

        private IReadOnlyDictionary<int, SocialRelationship> Relationships { get; }
        internal int WalkingTicksPerSecond { get; }
        internal double PartnerPreference(int id) =>
            Relationships != null && Relationships.TryGetValue(id, out var relationship) ? relationship.Preference : 0;

        public IReadOnlyList<FoodSourceState> VisibleFood { get; }
        public IReadOnlyList<FuelSourceState> VisibleFuel { get; }
        public IReadOnlyList<RestLocationState> VisibleRest { get; }
        public IReadOnlyList<DangerSourceState> VisibleDanger { get; }
        public IReadOnlyList<PeerObservation> VisiblePeers { get; }
    }

    public static class PerceptionSystem
    {
        public const double DefaultPerceptionRadius = 22.0d;
        private const double ContradictionPositionToleranceSq = 1.0d;

        public static double DistanceSquared(WorldPosition a, WorldPosition b)
        {
            double dx = a.X - b.X;
            double dy = a.Y - b.Y;
            return dx * dx + dy * dy;
        }

        public static double Distance(WorldPosition a, WorldPosition b)
        {
            return Math.Sqrt(DistanceSquared(a, b));
        }

        public static void ObserveAndUpdateMemory(
            WorldPosition agentPosition,
            double perceptionRadius,
            long currentTick,
            FoodSourceState[] foodSources,
            RestLocationState[] restLocations,
            DangerSourceState[] dangerSources,
            AgentMemory memory,
            AgentObservationBuffer buffer)
        {
            ObserveAndUpdateMemory(
                -1,
                agentPosition,
                perceptionRadius,
                currentTick,
                foodSources,
                Array.Empty<FuelSourceState>(),
                restLocations,
                dangerSources,
                null,
                null,
                memory,
                buffer);
        }

        public static void ObserveAndUpdateMemory(
            int selfIndex,
            WorldPosition agentPosition,
            double perceptionRadius,
            long currentTick,
            FoodSourceState[] foodSources,
            FuelSourceState[] fuelSources,
            RestLocationState[] restLocations,
            DangerSourceState[] dangerSources,
            AgentState[] allAgents,
            LocalSpatialGrid spatialGrid,
            AgentMemory memory,
            AgentObservationBuffer buffer) =>
            ObserveAndUpdateMemory(selfIndex, agentPosition, perceptionRadius, currentTick, foodSources,
                fuelSources, restLocations, dangerSources, allAgents, spatialGrid, memory, buffer, false);

        internal static void ObserveAndUpdateMemory(
            int selfIndex,
            WorldPosition agentPosition,
            double perceptionRadius,
            long currentTick,
            FoodSourceState[] foodSources,
            FuelSourceState[] fuelSources,
            RestLocationState[] restLocations,
            DangerSourceState[] dangerSources,
            AgentState[] allAgents,
            LocalSpatialGrid spatialGrid,
            AgentMemory memory,
            AgentObservationBuffer buffer,
            bool useTickStartPositions,
            bool useLegacyPeerOrder = false,
            int hiddenOfferProposer = 0,
            Func<WorldEntityKind, int, bool> visible = null)
        {
            buffer.Clear();
            double radiusSq = perceptionRadius * perceptionRadius;

            for (int index = 0; index < foodSources.Length; index++)
            {
                var food = foodSources[index];
                if (DistanceSquared(agentPosition, food.Position) <= radiusSq &&
                    (visible == null || visible(WorldEntityKind.Food, food.Id)))
                    buffer.VisibleFood.Add(food);
            }

            for (int index = 0; index < fuelSources.Length; index++)
            {
                var fuel = fuelSources[index];
                if (DistanceSquared(agentPosition, fuel.Position) <= radiusSq &&
                    (visible == null || visible(WorldEntityKind.Fuel, fuel.Id)))
                    buffer.VisibleFuel.Add(fuel);
            }

            for (int index = 0; index < restLocations.Length; index++)
            {
                var rest = restLocations[index];
                if (DistanceSquared(agentPosition, rest.Position) <= radiusSq &&
                    (visible == null || visible(WorldEntityKind.Rest, rest.Id)))
                    buffer.VisibleRest.Add(rest);
            }

            for (int index = 0; index < dangerSources.Length; index++)
            {
                var danger = dangerSources[index];
                if (DistanceSquared(agentPosition, danger.Position) <= radiusSq &&
                    (visible == null || visible(WorldEntityKind.Danger, danger.Id)))
                    buffer.VisibleDanger.Add(danger);
            }

            if (allAgents != null && spatialGrid != null && selfIndex >= 0)
            {
                spatialGrid.QueryPeers(selfIndex, agentPosition, perceptionRadius, allAgents,
                    buffer.VisiblePeers, AgentObservationBuffer.MaxObservedPeers, useTickStartPositions,
                    useLegacyPeerOrder, hiddenOfferProposer, visible);
            }

            // 1. Decay old beliefs before recording fresh observations.
            memory.DecayAndExpire(currentTick);

            // 2. Contradictory evidence check: if a remembered location is currently within perception range,
            //    verify whether the remembered entity is still there. If not, invalidate the stale belief.
            //    Entities moved or removed OUTSIDE perception range remain stale until observed or expired.
            for (int index = memory.Count - 1; index >= 0; index--)
            {
                var entry = memory.Entries[index];
                if (DistanceSquared(agentPosition, entry.LastSeenPosition) > radiusSq ||
                    (visible != null && !visible(entry.Kind, entry.EntityId)))
                    continue;

                if (!IsEntityStillAtRememberedLocation(entry, buffer))
                    memory.RemoveAt(index);
            }

            // 3. Upsert currently visible entities with full confidence.
            for (int index = 0; index < buffer.VisibleFood.Count; index++)
            {
                var food = buffer.VisibleFood[index];
                memory.Upsert(new MemoryEntry(
                    WorldEntityKind.Food, food.Id, food.Position, currentTick, 1.0d, food.Quantity));
            }

            for (int index = 0; index < buffer.VisibleFuel.Count; index++)
            {
                var fuel = buffer.VisibleFuel[index];
                memory.Upsert(new MemoryEntry(
                    WorldEntityKind.Fuel, fuel.Id, fuel.Position, currentTick, 1.0d, fuel.Quantity));
            }

            for (int index = 0; index < buffer.VisibleRest.Count; index++)
            {
                var rest = buffer.VisibleRest[index];
                memory.Upsert(new MemoryEntry(
                    WorldEntityKind.Rest, rest.Id, rest.Position, currentTick, 1.0d, rest.Radius));
            }

            for (int index = 0; index < buffer.VisibleDanger.Count; index++)
            {
                var danger = buffer.VisibleDanger[index];
                memory.Upsert(new MemoryEntry(
                    WorldEntityKind.Danger, danger.Id, danger.Position, currentTick, 1.0d, danger.Intensity));
            }

            // Bounded peer memory: record up to 4 visible peers (preferring those advertising offers).
            int peersRecorded = 0;
            for (int index = 0; index < buffer.VisiblePeers.Count && peersRecorded < 4; index++)
            {
                var peer = buffer.VisiblePeers[index];
                if (!peer.HasOffer && peersRecorded >= 2)
                    continue;

                memory.Upsert(new MemoryEntry(
                    WorldEntityKind.Peer,
                    peer.PeerId,
                    peer.Position,
                    currentTick,
                    1.0d,
                    peer.HasOffer ? (double)peer.AdvertisedOffer.OfferId : 0d));
                peersRecorded++;
            }
        }

        public static double ComputePerceivedSafety(
            WorldPosition agentPosition,
            AgentWeights weights,
            AgentObservationBuffer observation,
            AgentMemory memory)
        {
            double maxThreat = 0d;

            for (int index = 0; index < observation.VisibleDanger.Count; index++)
            {
                var danger = observation.VisibleDanger[index];
                double threat = EvaluateDangerThreat(agentPosition, danger.Position, danger.Radius, danger.Intensity, 1.0d);
                if (threat > maxThreat)
                    maxThreat = threat;
            }

            for (int index = 0; index < memory.Count; index++)
            {
                var entry = memory.Entries[index];
                if (entry.Kind != WorldEntityKind.Danger)
                    continue;

                double assumedRadius = 16.0d;
                double threat = EvaluateDangerThreat(agentPosition, entry.LastSeenPosition, assumedRadius,
                    entry.LastKnownValue, entry.Confidence);
                if (threat > maxThreat)
                    maxThreat = threat;
            }

            // Higher risk tolerance slightly dampens perceived threat severity.
            double perceivedThreat = maxThreat * (1.15d - 0.35d * weights.RiskTolerance);
            return AgentNeeds.Clamp01(1.0d - perceivedThreat);
        }

        public static double EvaluateDangerThreat(
            WorldPosition position,
            WorldPosition dangerPosition,
            double dangerRadius,
            double intensity,
            double confidence)
        {
            double effectiveRadius = Math.Max(1.0d, dangerRadius * 1.45d);
            double distance = Distance(position, dangerPosition);
            if (distance >= effectiveRadius)
                return 0d;

            double proximity = 1.0d - (distance / effectiveRadius);
            return AgentNeeds.Clamp01(proximity * intensity * confidence);
        }

        private static bool IsEntityStillAtRememberedLocation(MemoryEntry entry, AgentObservationBuffer buffer)
        {
            switch (entry.Kind)
            {
                case WorldEntityKind.Food:
                    for (int i = 0; i < buffer.VisibleFood.Count; i++)
                    {
                        var food = buffer.VisibleFood[i];
                        if (food.Id == entry.EntityId &&
                            DistanceSquared(food.Position, entry.LastSeenPosition) <= ContradictionPositionToleranceSq)
                            return true;
                    }
                    return false;

                case WorldEntityKind.Fuel:
                    for (int i = 0; i < buffer.VisibleFuel.Count; i++)
                    {
                        var fuel = buffer.VisibleFuel[i];
                        if (fuel.Id == entry.EntityId &&
                            DistanceSquared(fuel.Position, entry.LastSeenPosition) <= ContradictionPositionToleranceSq)
                            return true;
                    }
                    return false;

                case WorldEntityKind.Rest:
                    for (int i = 0; i < buffer.VisibleRest.Count; i++)
                    {
                        var rest = buffer.VisibleRest[i];
                        if (rest.Id == entry.EntityId &&
                            DistanceSquared(rest.Position, entry.LastSeenPosition) <= ContradictionPositionToleranceSq)
                            return true;
                    }
                    return false;

                case WorldEntityKind.Danger:
                    for (int i = 0; i < buffer.VisibleDanger.Count; i++)
                    {
                        var danger = buffer.VisibleDanger[i];
                        if (danger.Id == entry.EntityId &&
                            DistanceSquared(danger.Position, entry.LastSeenPosition) <= ContradictionPositionToleranceSq)
                            return true;
                    }
                    return false;

                case WorldEntityKind.Peer:
                    for (int i = 0; i < buffer.VisiblePeers.Count; i++)
                    {
                        var peer = buffer.VisiblePeers[i];
                        if (peer.PeerId == entry.EntityId &&
                            DistanceSquared(peer.Position, entry.LastSeenPosition) <= ContradictionPositionToleranceSq * 4.0d)
                            return true;
                    }
                    return false;

                default:
                    return false;
            }
        }
    }
}
