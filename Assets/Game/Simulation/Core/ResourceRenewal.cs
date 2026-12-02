using System;
using System.Collections.Generic;
using System.Linq;

namespace Game.Simulation.Core
{
    public sealed class RenewalSettings
    {
        public RenewalSettings(int foodCapacity = 24, int fuelCapacity = 16,
            int foodInterval = 4, int fuelInterval = 9)
        {
            if (foodCapacity <= 0) throw new ArgumentOutOfRangeException(nameof(foodCapacity));
            if (fuelCapacity <= 0) throw new ArgumentOutOfRangeException(nameof(fuelCapacity));
            if (foodInterval <= 0) throw new ArgumentOutOfRangeException(nameof(foodInterval));
            if (fuelInterval <= 0) throw new ArgumentOutOfRangeException(nameof(fuelInterval));
            FoodCapacity = foodCapacity;
            FuelCapacity = fuelCapacity;
            FoodInterval = foodInterval;
            FuelInterval = fuelInterval;
        }

        public int FoodCapacity { get; }
        public int FuelCapacity { get; }
        public int FoodInterval { get; }
        public int FuelInterval { get; }
    }

    public readonly struct SourceOperation
    {
        public SourceOperation(ResourceKind kind, int id, int interval, bool suspended, bool disabled)
        {
            Kind = kind;
            Id = id;
            Interval = interval;
            Suspended = suspended;
            Disabled = disabled;
        }

        public ResourceKind Kind { get; }
        public int Id { get; }
        public int Interval { get; }
        public bool Suspended { get; }
        public bool Disabled { get; }
    }

    public sealed partial class SimulationWorld
    {
        private sealed class RenewalClock
        {
            public int EligibleTicks;
            public bool Suspended;
            public bool Disabled;
        }

        private readonly RenewalSettings renewal;
        private readonly Dictionary<(ResourceKind, int), RenewalClock> sourceClocks =
            new Dictionary<(ResourceKind, int), RenewalClock>();
        private int disabledCount;

        public static SimulationWorld CreateRenewable(int seed = 42, int population = InitialAgentCount,
            double width = Width, double height = Height, RenewalSettings settings = null) =>
            new SimulationWorld(seed, new UtilityCognitionPolicy(enableResourceCirculation: true),
                population: population, width: width, height: height, enableResourceCirculation: true,
                renewal: settings ?? new RenewalSettings());

        public bool SetRenewalSuspended(ResourceKind kind, int id, bool suspended)
        {
            if (!sourceClocks.TryGetValue((kind, id), out var state) || !SourceExists(kind, id))
                return false;
            if (state.Suspended != suspended)
            {
                state.Suspended = suspended;
                state.EligibleTicks = 0;
            }
            return true;
        }

        public bool SetSourceDisabled(ResourceKind kind, int id, bool disabled)
        {
            if (!sourceClocks.TryGetValue((kind, id), out var state) || !SourceExists(kind, id))
                return false;
            if (state.Disabled != disabled)
            {
                state.Disabled = disabled;
                state.EligibleTicks = 0;
                disabledCount += disabled ? 1 : -1;
            }
            return true;
        }

        public bool DepleteSource(ResourceKind kind, int id)
        {
            if (kind == ResourceKind.Fuel)
                return DepleteFuelSource(id);
            if (kind != ResourceKind.Food)
                return false;

            int index = FindFoodIndex(foodSources, id);
            if (index < 0)
                return false;
            var source = foodSources[index];
            debugFoodRemovals += source.Quantity;
            foodSources[index] = new FoodSourceState(id, source.Position, 0, source.MaxQuantity);
            return true;
        }

        public bool RemoveFuelSource(int id)
        {
            int index = FindFuelIndex(fuelSources, id);
            if (index < 0)
                return false;
            debugFuelRemovals += fuelSources[index].Quantity;
            fuelSources = Array.FindAll(fuelSources, source => source.Id != id);
            ForgetRenewalClock(ResourceKind.Fuel, id);
            return true;
        }

        private void ForgetRenewalClock(ResourceKind kind, int id)
        {
            if (sourceClocks.Remove((kind, id), out var state) && state.Disabled)
                disabledCount--;
        }

        private bool SourceExists(ResourceKind kind, int id) =>
            kind == ResourceKind.Food ? FindFoodIndex(foodSources, id) >= 0 :
            kind == ResourceKind.Fuel && FindFuelIndex(fuelSources, id) >= 0;

        private bool IsDisabled(ResourceKind kind, int id) =>
            disabledCount != 0 && sourceClocks.TryGetValue((kind, id), out var state) && state.Disabled;

        private void ResetRenewal()
        {
            sourceClocks.Clear();
            disabledCount = 0;
            if (renewal == null)
                return;
            foreach (var source in foodSources)
                sourceClocks.Add((ResourceKind.Food, source.Id), new RenewalClock());
            foreach (var source in fuelSources)
                sourceClocks.Add((ResourceKind.Fuel, source.Id), new RenewalClock());
        }

        private void SyncRenewalClocks(ResourceKind kind, IEnumerable<int> ids)
        {
            if (renewal == null)
                return;
            var activeIds = new HashSet<int>(ids);
            foreach (var key in sourceClocks.Keys.Where(key => key.Item1 == kind && !activeIds.Contains(key.Item2)).ToArray())
                ForgetRenewalClock(kind, key.Item2);
            foreach (int id in activeIds)
                sourceClocks.TryAdd((kind, id), new RenewalClock());
        }

        private SourceOperation[] GetSourceOperations() => sourceClocks
            .OrderBy(entry => entry.Key.Item1).ThenBy(entry => entry.Key.Item2).Select(entry =>
            new SourceOperation(entry.Key.Item1, entry.Key.Item2,
                entry.Key.Item1 == ResourceKind.Food ? renewal.FoodInterval : renewal.FuelInterval,
                entry.Value.Suspended, entry.Value.Disabled)).ToArray();

        private bool ShouldRenew(ResourceKind kind, int id, bool hasRoom, int interval)
        {
            if (!sourceClocks.TryGetValue((kind, id), out var state))
                return false;
            if (!hasRoom || state.Suspended || state.Disabled)
            {
                state.EligibleTicks = 0;
                return false;
            }
            if (++state.EligibleTicks < interval)
                return false;
            state.EligibleTicks = 0;
            return true;
        }

        private void RenewSources()
        {
            if (renewal == null)
                return;
            for (int i = 0; i < foodSources.Length; i++)
            {
                var source = foodSources[i];
                if (!ShouldRenew(ResourceKind.Food, source.Id, source.MaxQuantity - source.Quantity >= 1,
                    renewal.FoodInterval))
                    continue;
                foodSources[i] = new FoodSourceState(source.Id, source.Position, source.Quantity + 1, source.MaxQuantity);
                naturalFoodRegrowth++;
            }
            for (int i = 0; i < fuelSources.Length; i++)
            {
                var source = fuelSources[i];
                if (!ShouldRenew(ResourceKind.Fuel, source.Id, source.Quantity < source.MaxQuantity,
                    renewal.FuelInterval))
                    continue;
                fuelSources[i] = new FuelSourceState(source.Id, source.Position, source.Quantity + 1, source.MaxQuantity);
                naturalFuelRegrowth++;
            }
        }
    }
}
