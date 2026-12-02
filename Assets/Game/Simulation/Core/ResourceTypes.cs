using System;

namespace Game.Simulation.Core
{
    public enum ResourceKind
    {
        None = 0,
        Food = 1,
        Fuel = 2
    }

    public enum TradeOutcomeReason
    {
        None = 0,
        AcceptedAndCommitted = 1,
        RefusedInsufficientUtility = 2,
        RefusedInsufficientStock = 3,
        RefusedInsufficientCapacity = 4,
        RefusedOutOfRange = 5,
        RefusedExpiredOrStale = 6,
        RefusedSelfTrade = 7,
        RefusedDoubleSpendConflict = 8,
        RefusedProposerWithdrew = 9,
        RefusedDangerInterrupt = 10,
        RefusedConsentRequired = 11
    }

    public readonly struct AgentInventory : IEquatable<AgentInventory>
    {
        public const int DefaultCapacity = 10;

        public AgentInventory(int food, int fuel, int capacity = DefaultCapacity)
        {
            if (capacity < 0)
                throw new ArgumentOutOfRangeException(nameof(capacity));
            if (food < 0)
                throw new ArgumentOutOfRangeException(nameof(food));
            if (fuel < 0)
                throw new ArgumentOutOfRangeException(nameof(fuel));
            if (food + fuel > capacity)
                throw new ArgumentOutOfRangeException(nameof(capacity), "Inventory contents cannot exceed capacity.");

            Food = food;
            Fuel = fuel;
            Capacity = capacity;
        }

        public int Food { get; }
        public int Fuel { get; }
        public int Capacity { get; }
        public int Total => Food + Fuel;
        public int RemainingCapacity => Capacity - Total;

        public static AgentInventory Empty(int capacity = DefaultCapacity) => new AgentInventory(0, 0, capacity);

        public int GetQuantity(ResourceKind kind)
        {
            switch (kind)
            {
                case ResourceKind.Food: return Food;
                case ResourceKind.Fuel: return Fuel;
                default: return 0;
            }
        }

        public bool CanAdd(int amount) => amount >= 0 && Total + amount <= Capacity;

        public bool CanSwap(ResourceKind giveKind, int giveQty, ResourceKind receiveKind, int receiveQty)
        {
            if (giveQty <= 0 || receiveQty <= 0 || giveKind == ResourceKind.None || receiveKind == ResourceKind.None)
                return false;
            if (GetQuantity(giveKind) < giveQty)
                return false;
            int nextTotal = Total - giveQty + receiveQty;
            return nextTotal >= 0 && nextTotal <= Capacity;
        }

        public AgentInventory WithDelta(ResourceKind kind, int delta)
        {
            int nextFood = kind == ResourceKind.Food ? Food + delta : Food;
            int nextFuel = kind == ResourceKind.Fuel ? Fuel + delta : Fuel;
            return new AgentInventory(nextFood, nextFuel, Capacity);
        }

        public AgentInventory WithSwap(ResourceKind giveKind, int giveQty, ResourceKind receiveKind, int receiveQty)
        {
            int nextFood = Food;
            int nextFuel = Fuel;

            if (giveKind == ResourceKind.Food) nextFood -= giveQty;
            else if (giveKind == ResourceKind.Fuel) nextFuel -= giveQty;

            if (receiveKind == ResourceKind.Food) nextFood += receiveQty;
            else if (receiveKind == ResourceKind.Fuel) nextFuel += receiveQty;

            return new AgentInventory(nextFood, nextFuel, Capacity);
        }

        public bool Equals(AgentInventory other)
        {
            return Food == other.Food && Fuel == other.Fuel && Capacity == other.Capacity;
        }

        public override bool Equals(object obj) => obj is AgentInventory other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Food, Fuel, Capacity);
    }

    public readonly struct AgentSkills : IEquatable<AgentSkills>
    {
        public AgentSkills(double foodGatherEfficiency, double fuelGatherEfficiency)
        {
            FoodGatherEfficiency = ClampSkill(foodGatherEfficiency);
            FuelGatherEfficiency = ClampSkill(fuelGatherEfficiency);
        }

        public double FoodGatherEfficiency { get; }
        public double FuelGatherEfficiency { get; }

        public int FoodHarvestYield => FoodGatherEfficiency >= 1.05d ? 2 : 1;
        public int FuelHarvestYield => FuelGatherEfficiency >= 1.05d ? 2 : 1;

        public static AgentSkills Default => new AgentSkills(1.0d, 1.0d);

        private static double ClampSkill(double value)
        {
            if (!double.IsFinite(value)) return 1.0d;
            if (value < 0.5d) return 0.5d;
            if (value > 2.0d) return 2.0d;
            return value;
        }

        public bool Equals(AgentSkills other) =>
            FoodGatherEfficiency.Equals(other.FoodGatherEfficiency) &&
            FuelGatherEfficiency.Equals(other.FuelGatherEfficiency);

        public override bool Equals(object obj) => obj is AgentSkills other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(FoodGatherEfficiency, FuelGatherEfficiency);
    }

    public readonly struct FuelSourceState : IEquatable<FuelSourceState>
    {
        public FuelSourceState(int id, WorldPosition position, int quantity, int maxQuantity)
        {
            if (id <= 0)
                throw new ArgumentOutOfRangeException(nameof(id));
            if (maxQuantity <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxQuantity));
            if (quantity < 0)
                throw new ArgumentOutOfRangeException(nameof(quantity));

            Id = id;
            Position = position;
            MaxQuantity = maxQuantity;
            Quantity = quantity > maxQuantity ? maxQuantity : quantity;
        }

        public int Id { get; }
        public WorldPosition Position { get; }
        public int Quantity { get; }
        public int MaxQuantity { get; }
        public bool IsDepleted => Quantity <= 0;

        public bool Equals(FuelSourceState other)
        {
            return Id == other.Id &&
                   Position.Equals(other.Position) &&
                   Quantity == other.Quantity &&
                   MaxQuantity == other.MaxQuantity;
        }

        public override bool Equals(object obj) => obj is FuelSourceState other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Id, Position, Quantity, MaxQuantity);
    }

    public readonly struct TradeOffer : IEquatable<TradeOffer>
    {
        public TradeOffer(
            long offerId,
            int proposerId,
            ResourceKind offeredKind,
            int offeredQuantity,
            ResourceKind requestedKind,
            int requestedQuantity,
            long createdTick,
            long expiresAtTick)
        {
            OfferId = offerId;
            ProposerId = proposerId;
            OfferedKind = offeredKind;
            OfferedQuantity = offeredQuantity;
            RequestedKind = requestedKind;
            RequestedQuantity = requestedQuantity;
            CreatedTick = createdTick;
            ExpiresAtTick = expiresAtTick;
        }

        public long OfferId { get; }
        public int ProposerId { get; }
        public ResourceKind OfferedKind { get; }
        public int OfferedQuantity { get; }
        public ResourceKind RequestedKind { get; }
        public int RequestedQuantity { get; }
        public long CreatedTick { get; }
        public long ExpiresAtTick { get; }

        public bool IsValid =>
            OfferId > 0 &&
            ProposerId > 0 &&
            OfferedKind != ResourceKind.None &&
            RequestedKind != ResourceKind.None &&
            OfferedKind != RequestedKind &&
            OfferedQuantity > 0 &&
            RequestedQuantity > 0;

        public static TradeOffer None => default;

        public bool IsExpiredAt(long tick) => !IsValid || tick > ExpiresAtTick;

        public bool Equals(TradeOffer other)
        {
            return OfferId == other.OfferId &&
                   ProposerId == other.ProposerId &&
                   OfferedKind == other.OfferedKind &&
                   OfferedQuantity == other.OfferedQuantity &&
                   RequestedKind == other.RequestedKind &&
                   RequestedQuantity == other.RequestedQuantity &&
                   CreatedTick == other.CreatedTick &&
                   ExpiresAtTick == other.ExpiresAtTick;
        }

        public override bool Equals(object obj) => obj is TradeOffer other && Equals(other);

        public override int GetHashCode()
        {
            return HashCode.Combine(OfferId, ProposerId, (int)OfferedKind, OfferedQuantity,
                (int)RequestedKind, RequestedQuantity, CreatedTick, ExpiresAtTick);
        }
    }

    public readonly struct PeerObservation : IEquatable<PeerObservation>
    {
        public PeerObservation(int peerId, WorldPosition position, TradeOffer advertisedOffer)
        {
            PeerId = peerId;
            Position = position;
            AdvertisedOffer = advertisedOffer;
        }

        public int PeerId { get; }
        public WorldPosition Position { get; }
        public TradeOffer AdvertisedOffer { get; }
        public bool HasOffer => AdvertisedOffer.IsValid;

        public bool Equals(PeerObservation other)
        {
            return PeerId == other.PeerId &&
                   Position.Equals(other.Position) &&
                   AdvertisedOffer.Equals(other.AdvertisedOffer);
        }

        public override bool Equals(object obj) => obj is PeerObservation other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(PeerId, Position, AdvertisedOffer);
    }

    public readonly struct TradeRecord : IEquatable<TradeRecord>
    {
        public TradeRecord(
            long tick,
            long offerId,
            int proposerId,
            int responderId,
            ResourceKind offeredKind,
            int offeredQuantity,
            ResourceKind requestedKind,
            int requestedQuantity,
            bool accepted,
            TradeOutcomeReason reason)
        {
            Tick = tick;
            OfferId = offerId;
            ProposerId = proposerId;
            ResponderId = responderId;
            OfferedKind = offeredKind;
            OfferedQuantity = offeredQuantity;
            RequestedKind = requestedKind;
            RequestedQuantity = requestedQuantity;
            Accepted = accepted;
            Reason = reason;
        }

        public long Tick { get; }
        public long OfferId { get; }
        public int ProposerId { get; }
        public int ResponderId { get; }
        public ResourceKind OfferedKind { get; }
        public int OfferedQuantity { get; }
        public ResourceKind RequestedKind { get; }
        public int RequestedQuantity { get; }
        public bool Accepted { get; }
        public TradeOutcomeReason Reason { get; }

        public bool Equals(TradeRecord other)
        {
            return Tick == other.Tick &&
                   OfferId == other.OfferId &&
                   ProposerId == other.ProposerId &&
                   ResponderId == other.ResponderId &&
                   OfferedKind == other.OfferedKind &&
                   OfferedQuantity == other.OfferedQuantity &&
                   RequestedKind == other.RequestedKind &&
                   RequestedQuantity == other.RequestedQuantity &&
                   Accepted == other.Accepted &&
                   Reason == other.Reason;
        }

        public override bool Equals(object obj) => obj is TradeRecord other && Equals(other);

        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(Tick);
            hash.Add(OfferId);
            hash.Add(ProposerId);
            hash.Add(ResponderId);
            hash.Add((int)OfferedKind);
            hash.Add(OfferedQuantity);
            hash.Add((int)RequestedKind);
            hash.Add(RequestedQuantity);
            hash.Add(Accepted);
            hash.Add((int)Reason);
            return hash.ToHashCode();
        }
    }

    public readonly struct ResourceLedgerSnapshot : IEquatable<ResourceLedgerSnapshot>
    {
        public ResourceLedgerSnapshot(
            double initialWorldFood,
            int initialInventoryFood,
            double naturalFoodRegrowth,
            double debugFoodInjections,
            double debugFoodRemovals,
            double foodHarvested,
            double foodConsumed,
            int foodTraded,
            int initialWorldFuel,
            int initialInventoryFuel,
            int naturalFuelRegrowth,
            int debugFuelInjections,
            int debugFuelRemovals,
            int fuelHarvested,
            int fuelConsumed,
            int fuelTraded,
            int completedTrades,
            int refusedTrades)
        {
            InitialWorldFood = initialWorldFood;
            InitialInventoryFood = initialInventoryFood;
            NaturalFoodRegrowth = naturalFoodRegrowth;
            DebugFoodInjections = debugFoodInjections;
            DebugFoodRemovals = debugFoodRemovals;
            FoodHarvested = foodHarvested;
            FoodConsumed = foodConsumed;
            FoodTraded = foodTraded;

            InitialWorldFuel = initialWorldFuel;
            InitialInventoryFuel = initialInventoryFuel;
            NaturalFuelRegrowth = naturalFuelRegrowth;
            DebugFuelInjections = debugFuelInjections;
            DebugFuelRemovals = debugFuelRemovals;
            FuelHarvested = fuelHarvested;
            FuelConsumed = fuelConsumed;
            FuelTraded = fuelTraded;

            CompletedTrades = completedTrades;
            RefusedTrades = refusedTrades;
        }

        public double InitialWorldFood { get; }
        public int InitialInventoryFood { get; }
        public double NaturalFoodRegrowth { get; }
        public double DebugFoodInjections { get; }
        public double DebugFoodRemovals { get; }
        public double FoodHarvested { get; }
        public double FoodConsumed { get; }
        public int FoodTraded { get; }

        public int InitialWorldFuel { get; }
        public int InitialInventoryFuel { get; }
        public int NaturalFuelRegrowth { get; }
        public int DebugFuelInjections { get; }
        public int DebugFuelRemovals { get; }
        public int FuelHarvested { get; }
        public int FuelConsumed { get; }
        public int FuelTraded { get; }

        public int CompletedTrades { get; }
        public int RefusedTrades { get; }

        public double ExpectedTotalFood =>
            InitialWorldFood + InitialInventoryFood + NaturalFoodRegrowth + DebugFoodInjections - FoodConsumed - DebugFoodRemovals;

        public int ExpectedTotalFuel =>
            InitialWorldFuel + InitialInventoryFuel + NaturalFuelRegrowth + DebugFuelInjections - FuelConsumed - DebugFuelRemovals;

        public static ResourceLedgerSnapshot Empty => default;

        public bool Equals(ResourceLedgerSnapshot other)
        {
            return InitialWorldFood.Equals(other.InitialWorldFood) &&
                   InitialInventoryFood == other.InitialInventoryFood &&
                   NaturalFoodRegrowth.Equals(other.NaturalFoodRegrowth) &&
                   DebugFoodInjections.Equals(other.DebugFoodInjections) &&
                   DebugFoodRemovals.Equals(other.DebugFoodRemovals) &&
                   FoodHarvested.Equals(other.FoodHarvested) &&
                   FoodConsumed.Equals(other.FoodConsumed) &&
                   FoodTraded == other.FoodTraded &&
                   InitialWorldFuel == other.InitialWorldFuel &&
                   InitialInventoryFuel == other.InitialInventoryFuel &&
                   NaturalFuelRegrowth == other.NaturalFuelRegrowth &&
                   DebugFuelInjections == other.DebugFuelInjections &&
                   DebugFuelRemovals == other.DebugFuelRemovals &&
                   FuelHarvested == other.FuelHarvested &&
                   FuelConsumed == other.FuelConsumed &&
                   FuelTraded == other.FuelTraded &&
                   CompletedTrades == other.CompletedTrades &&
                   RefusedTrades == other.RefusedTrades;
        }

        public override bool Equals(object obj) => obj is ResourceLedgerSnapshot other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(
            InitialWorldFood, FoodConsumed, InitialWorldFuel, FuelConsumed, CompletedTrades, RefusedTrades);
    }
}
