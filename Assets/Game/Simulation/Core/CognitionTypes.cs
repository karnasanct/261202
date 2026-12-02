using System;

namespace Game.Simulation.Core
{
    public enum AgentActionType
    {
        Idle = 0,
        Explore = 1,
        SeekFood = 2,
        Eat = 3,
        SeekRest = 4,
        Rest = 5,
        Flee = 6,
        GatherFood = 7,
        SeekFuel = 8,
        GatherFuel = 9,
        EatFromInventory = 10,
        ApproachPeer = 11,
        Trade = 12
    }

    public enum WorldEntityKind
    {
        None = 0,
        Food = 1,
        Rest = 2,
        Danger = 3,
        Fuel = 4,
        Peer = 5
    }

    public enum DecisionReason
    {
        None = 0,
        DefaultPlaceholder = 1,
        LowNeedIdle = 2,
        ExploringUnknown = 3,
        CuriosityExplore = 4,
        HungrySeekingKnownFood = 5,
        EatingAtFoodSource = 6,
        TiredSeekingKnownRest = 7,
        RestingAtLocation = 8,
        FleeingPerceivedDanger = 9,
        UrgentThreatInterrupt = 10,
        CommittedAction = 11,
        SourceMissingOrDepleted = 12,
        GatheringFoodForStock = 13,
        SeekingFuelSource = 14,
        GatheringFuelForStock = 15,
        EatingOwnedFood = 16,
        ApproachingPeerToTrade = 17,
        VoluntaryBarterAccepted = 18
    }

    public readonly struct AgentNeeds : IEquatable<AgentNeeds>
    {
        public AgentNeeds(double hunger, double fatigue, double perceivedSafety)
        {
            Hunger = Clamp01(hunger);
            Fatigue = Clamp01(fatigue);
            PerceivedSafety = Clamp01(perceivedSafety);
        }

        public double Hunger { get; }
        public double Fatigue { get; }
        public double PerceivedSafety { get; }

        public static AgentNeeds Default => new AgentNeeds(0.25, 0.2, 1.0);

        public static double Clamp01(double value)
        {
            if (!double.IsFinite(value))
                return 0d;
            if (value < 0d)
                return 0d;
            if (value > 1d)
                return 1d;
            return value;
        }

        public bool Equals(AgentNeeds other)
        {
            return Hunger.Equals(other.Hunger) &&
                   Fatigue.Equals(other.Fatigue) &&
                   PerceivedSafety.Equals(other.PerceivedSafety);
        }

        public override bool Equals(object obj) => obj is AgentNeeds other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Hunger, Fatigue, PerceivedSafety);
    }

    public readonly struct AgentWeights : IEquatable<AgentWeights>
    {
        public AgentWeights(double hungerWeight, double fatigueWeight, double safetyWeight,
            double curiosity, double riskTolerance)
        {
            HungerWeight = ClampRange(hungerWeight, 0.1, 3.0);
            FatigueWeight = ClampRange(fatigueWeight, 0.1, 3.0);
            SafetyWeight = ClampRange(safetyWeight, 0.1, 3.0);
            Curiosity = AgentNeeds.Clamp01(curiosity);
            RiskTolerance = AgentNeeds.Clamp01(riskTolerance);
        }

        public double HungerWeight { get; }
        public double FatigueWeight { get; }
        public double SafetyWeight { get; }
        public double Curiosity { get; }
        public double RiskTolerance { get; }

        public static AgentWeights Default => new AgentWeights(1.0, 1.0, 1.0, 0.4, 0.45);

        private static double ClampRange(double value, double min, double max)
        {
            if (!double.IsFinite(value))
                return min;
            if (value < min)
                return min;
            if (value > max)
                return max;
            return value;
        }

        public bool Equals(AgentWeights other)
        {
            return HungerWeight.Equals(other.HungerWeight) &&
                   FatigueWeight.Equals(other.FatigueWeight) &&
                   SafetyWeight.Equals(other.SafetyWeight) &&
                   Curiosity.Equals(other.Curiosity) &&
                   RiskTolerance.Equals(other.RiskTolerance);
        }

        public override bool Equals(object obj) => obj is AgentWeights other && Equals(other);

        public override int GetHashCode() =>
            HashCode.Combine(HungerWeight, FatigueWeight, SafetyWeight, Curiosity, RiskTolerance);
    }

    public readonly struct FoodSourceState : IEquatable<FoodSourceState>
    {
        public FoodSourceState(int id, WorldPosition position, double quantity, double maxQuantity)
        {
            if (id <= 0)
                throw new ArgumentOutOfRangeException(nameof(id));
            if (!double.IsFinite(maxQuantity) || maxQuantity <= 0d)
                throw new ArgumentOutOfRangeException(nameof(maxQuantity));
            if (!double.IsFinite(quantity) || quantity < 0d)
                throw new ArgumentOutOfRangeException(nameof(quantity));

            Id = id;
            Position = position;
            MaxQuantity = maxQuantity;
            Quantity = quantity > maxQuantity ? maxQuantity : quantity;
        }

        public int Id { get; }
        public WorldPosition Position { get; }
        public double Quantity { get; }
        public double MaxQuantity { get; }
        public bool IsDepleted => Quantity <= 1e-9d;

        public bool Equals(FoodSourceState other)
        {
            return Id == other.Id &&
                   Position.Equals(other.Position) &&
                   Quantity.Equals(other.Quantity) &&
                   MaxQuantity.Equals(other.MaxQuantity);
        }

        public override bool Equals(object obj) => obj is FoodSourceState other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Id, Position, Quantity, MaxQuantity);
    }

    public readonly struct RestLocationState : IEquatable<RestLocationState>
    {
        public RestLocationState(int id, WorldPosition position, double radius)
        {
            if (id <= 0)
                throw new ArgumentOutOfRangeException(nameof(id));
            if (!double.IsFinite(radius) || radius <= 0d)
                throw new ArgumentOutOfRangeException(nameof(radius));

            Id = id;
            Position = position;
            Radius = radius;
        }

        public int Id { get; }
        public WorldPosition Position { get; }
        public double Radius { get; }

        public bool Equals(RestLocationState other)
        {
            return Id == other.Id &&
                   Position.Equals(other.Position) &&
                   Radius.Equals(other.Radius);
        }

        public override bool Equals(object obj) => obj is RestLocationState other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Id, Position, Radius);
    }

    public readonly struct DangerSourceState : IEquatable<DangerSourceState>
    {
        public DangerSourceState(int id, WorldPosition position, double radius, double intensity)
        {
            if (id <= 0)
                throw new ArgumentOutOfRangeException(nameof(id));
            if (!double.IsFinite(radius) || radius <= 0d)
                throw new ArgumentOutOfRangeException(nameof(radius));

            Id = id;
            Position = position;
            Radius = radius;
            Intensity = AgentNeeds.Clamp01(intensity);
        }

        public int Id { get; }
        public WorldPosition Position { get; }
        public double Radius { get; }
        public double Intensity { get; }

        public bool Equals(DangerSourceState other)
        {
            return Id == other.Id &&
                   Position.Equals(other.Position) &&
                   Radius.Equals(other.Radius) &&
                   Intensity.Equals(other.Intensity);
        }

        public override bool Equals(object obj) => obj is DangerSourceState other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Id, Position, Radius, Intensity);
    }

    public readonly struct MemoryEntry : IEquatable<MemoryEntry>
    {
        public MemoryEntry(WorldEntityKind kind, int entityId, WorldPosition lastSeenPosition,
            long lastObservedTick, double confidence, double lastKnownValue)
        {
            Kind = kind;
            EntityId = entityId;
            LastSeenPosition = lastSeenPosition;
            LastObservedTick = lastObservedTick;
            Confidence = AgentNeeds.Clamp01(confidence);
            LastKnownValue = double.IsFinite(lastKnownValue) ? lastKnownValue : 0d;
        }

        public WorldEntityKind Kind { get; }
        public int EntityId { get; }
        public WorldPosition LastSeenPosition { get; }
        public long LastObservedTick { get; }
        public double Confidence { get; }
        public double LastKnownValue { get; }

        public bool Equals(MemoryEntry other)
        {
            return Kind == other.Kind &&
                   EntityId == other.EntityId &&
                   LastSeenPosition.Equals(other.LastSeenPosition) &&
                   LastObservedTick == other.LastObservedTick &&
                   Confidence.Equals(other.Confidence) &&
                   LastKnownValue.Equals(other.LastKnownValue);
        }

        public override bool Equals(object obj) => obj is MemoryEntry other && Equals(other);

        public override int GetHashCode() =>
            HashCode.Combine((int)Kind, EntityId, LastSeenPosition, LastObservedTick, Confidence, LastKnownValue);
    }

    public readonly struct ActionScore : IEquatable<ActionScore>
    {
        public ActionScore(AgentActionType action, int targetEntityId, double score, DecisionReason reason)
        {
            Action = action;
            TargetEntityId = targetEntityId;
            Score = double.IsFinite(score) ? score : 0d;
            Reason = reason;
        }

        public AgentActionType Action { get; }
        public int TargetEntityId { get; }
        public double Score { get; }
        public DecisionReason Reason { get; }

        public bool Equals(ActionScore other)
        {
            return Action == other.Action &&
                   TargetEntityId == other.TargetEntityId &&
                   Score.Equals(other.Score) &&
                   Reason == other.Reason;
        }

        public override bool Equals(object obj) => obj is ActionScore other && Equals(other);

        public override int GetHashCode() => HashCode.Combine((int)Action, TargetEntityId, Score, (int)Reason);
    }

    public readonly struct AgentDecisionSummary : IEquatable<AgentDecisionSummary>
    {
        public AgentDecisionSummary(AgentActionType action, int targetEntityId,
            bool hasTargetPosition, WorldPosition targetPosition,
            DecisionReason reason, int commitmentTicksRemaining,
            int scoreCount, ActionScore topScore1, ActionScore topScore2, ActionScore topScore3)
        {
            Action = action;
            TargetEntityId = targetEntityId;
            HasTargetPosition = hasTargetPosition;
            TargetPosition = targetPosition;
            Reason = reason;
            CommitmentTicksRemaining = commitmentTicksRemaining < 0 ? 0 : commitmentTicksRemaining;
            ScoreCount = scoreCount < 0 ? 0 : (scoreCount > 3 ? 3 : scoreCount);
            TopScore1 = topScore1;
            TopScore2 = topScore2;
            TopScore3 = topScore3;
        }

        public AgentActionType Action { get; }
        public int TargetEntityId { get; }
        public bool HasTargetPosition { get; }
        public WorldPosition TargetPosition { get; }
        public DecisionReason Reason { get; }
        public int CommitmentTicksRemaining { get; }
        public int ScoreCount { get; }
        public ActionScore TopScore1 { get; }
        public ActionScore TopScore2 { get; }
        public ActionScore TopScore3 { get; }

        public static AgentDecisionSummary Empty => new AgentDecisionSummary(
            AgentActionType.Idle, 0, false, default, DecisionReason.None, 0, 0, default, default, default);

        public ActionScore GetTopScore(int index)
        {
            switch (index)
            {
                case 0: return TopScore1;
                case 1: return TopScore2;
                case 2: return TopScore3;
                default: throw new ArgumentOutOfRangeException(nameof(index));
            }
        }

        public bool Equals(AgentDecisionSummary other)
        {
            return Action == other.Action &&
                   TargetEntityId == other.TargetEntityId &&
                   HasTargetPosition == other.HasTargetPosition &&
                   TargetPosition.Equals(other.TargetPosition) &&
                   Reason == other.Reason &&
                   CommitmentTicksRemaining == other.CommitmentTicksRemaining &&
                   ScoreCount == other.ScoreCount &&
                   TopScore1.Equals(other.TopScore1) &&
                   TopScore2.Equals(other.TopScore2) &&
                   TopScore3.Equals(other.TopScore3);
        }

        public override bool Equals(object obj) => obj is AgentDecisionSummary other && Equals(other);

        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add((int)Action);
            hash.Add(TargetEntityId);
            hash.Add(HasTargetPosition);
            hash.Add(TargetPosition);
            hash.Add((int)Reason);
            hash.Add(CommitmentTicksRemaining);
            hash.Add(ScoreCount);
            hash.Add(TopScore1);
            hash.Add(TopScore2);
            hash.Add(TopScore3);
            return hash.ToHashCode();
        }
    }

    public readonly struct WorldBounds
    {
        public WorldBounds(double width, double height)
        {
            Width = width;
            Height = height;
        }

        public double Width { get; }
        public double Height { get; }

        public WorldPosition Clamp(WorldPosition position)
        {
            double x = position.X < 0d ? 0d : (position.X > Width ? Width : position.X);
            double y = position.Y < 0d ? 0d : (position.Y > Height ? Height : position.Y);
            return new WorldPosition(x, y);
        }
    }

    public readonly struct AgentIntent
    {
        public AgentIntent(AgentActionType action, int targetEntityId, WorldPosition desiredPosition,
            bool hasExploreTarget, WorldPosition exploreTarget, AgentDecisionSummary decision,
            long acceptedOfferId = 0,
            bool wantsAdvertiseOffer = false,
            ResourceKind advertiseOfferKind = ResourceKind.None,
            int advertiseOfferQuantity = 0,
            ResourceKind advertiseRequestKind = ResourceKind.None,
            int advertiseRequestQuantity = 0,
            long refusedOfferId = 0,
            int refusedPeerId = 0)
        {
            Action = action;
            TargetEntityId = targetEntityId;
            DesiredPosition = desiredPosition;
            HasExploreTarget = hasExploreTarget;
            ExploreTarget = exploreTarget;
            Decision = decision;
            AcceptedOfferId = acceptedOfferId;
            WantsAdvertiseOffer = wantsAdvertiseOffer;
            AdvertiseOfferKind = advertiseOfferKind;
            AdvertiseOfferQuantity = advertiseOfferQuantity;
            AdvertiseRequestKind = advertiseRequestKind;
            AdvertiseRequestQuantity = advertiseRequestQuantity;
            RefusedOfferId = refusedOfferId;
            RefusedPeerId = refusedPeerId;
        }

        public AgentActionType Action { get; }
        public int TargetEntityId { get; }
        public WorldPosition DesiredPosition { get; }
        public bool HasExploreTarget { get; }
        public WorldPosition ExploreTarget { get; }
        public AgentDecisionSummary Decision { get; }
        public long AcceptedOfferId { get; }
        public bool WantsAdvertiseOffer { get; }
        public ResourceKind AdvertiseOfferKind { get; }
        public int AdvertiseOfferQuantity { get; }
        public ResourceKind AdvertiseRequestKind { get; }
        public int AdvertiseRequestQuantity { get; }
        public long RefusedOfferId { get; }
        public int RefusedPeerId { get; }
    }
}
