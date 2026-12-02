using System;
using System.Collections.Generic;

namespace Game.Simulation.Core
{
    public sealed class AgentMemory
    {
        public const int DefaultCapacity = 12;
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

    public sealed class AgentObservationBuffer
    {
        public List<FoodSourceState> VisibleFood { get; } = new List<FoodSourceState>(8);
        public List<RestLocationState> VisibleRest { get; } = new List<RestLocationState>(4);
        public List<DangerSourceState> VisibleDanger { get; } = new List<DangerSourceState>(4);

        public void Clear()
        {
            VisibleFood.Clear();
            VisibleRest.Clear();
            VisibleDanger.Clear();
        }
    }

    public readonly struct AgentPerceptionView
    {
        public AgentPerceptionView(
            IReadOnlyList<FoodSourceState> visibleFood,
            IReadOnlyList<RestLocationState> visibleRest,
            IReadOnlyList<DangerSourceState> visibleDanger)
        {
            VisibleFood = visibleFood;
            VisibleRest = visibleRest;
            VisibleDanger = visibleDanger;
        }

        public IReadOnlyList<FoodSourceState> VisibleFood { get; }
        public IReadOnlyList<RestLocationState> VisibleRest { get; }
        public IReadOnlyList<DangerSourceState> VisibleDanger { get; }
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
            buffer.Clear();
            double radiusSq = perceptionRadius * perceptionRadius;

            for (int index = 0; index < foodSources.Length; index++)
            {
                var food = foodSources[index];
                if (DistanceSquared(agentPosition, food.Position) <= radiusSq)
                    buffer.VisibleFood.Add(food);
            }

            for (int index = 0; index < restLocations.Length; index++)
            {
                var rest = restLocations[index];
                if (DistanceSquared(agentPosition, rest.Position) <= radiusSq)
                    buffer.VisibleRest.Add(rest);
            }

            for (int index = 0; index < dangerSources.Length; index++)
            {
                var danger = dangerSources[index];
                if (DistanceSquared(agentPosition, danger.Position) <= radiusSq)
                    buffer.VisibleDanger.Add(danger);
            }

            // 1. Decay old beliefs before recording fresh observations.
            memory.DecayAndExpire(currentTick);

            // 2. Contradictory evidence check: if a remembered location is currently within perception range,
            //    verify whether the remembered entity is still there. If not, invalidate the stale belief.
            //    Entities moved or removed OUTSIDE perception range remain stale until observed or expired.
            for (int index = memory.Count - 1; index >= 0; index--)
            {
                var entry = memory.Entries[index];
                if (DistanceSquared(agentPosition, entry.LastSeenPosition) > radiusSq)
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

                default:
                    return false;
            }
        }
    }
}
