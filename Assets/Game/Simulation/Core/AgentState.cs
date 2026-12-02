using System;

namespace Game.Simulation.Core
{
    public readonly struct WorldPosition : IEquatable<WorldPosition>
    {
        public WorldPosition(double x, double y)
        {
            if (!double.IsFinite(x))
                throw new ArgumentOutOfRangeException(nameof(x));
            if (!double.IsFinite(y))
                throw new ArgumentOutOfRangeException(nameof(y));

            X = x;
            Y = y;
        }

        public double X { get; }
        public double Y { get; }

        public bool Equals(WorldPosition other) => X.Equals(other.X) && Y.Equals(other.Y);

        public override bool Equals(object obj) => obj is WorldPosition other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(X, Y);
    }

    public readonly struct AgentState : IEquatable<AgentState>
    {
        internal AgentState(int id, WorldPosition position)
            : this(id, position, AgentNeeds.Default, AgentWeights.Default, AgentActionType.Idle,
                PerceptionSystem.DefaultPerceptionRadius, AgentDecisionSummary.Empty, 0,
                AgentInventory.Empty(), AgentSkills.Default, TradeOffer.None, TradeOutcomeReason.None, 0)
        {
        }

        internal AgentState(
            int id,
            WorldPosition position,
            AgentNeeds needs,
            AgentWeights weights,
            AgentActionType currentAction,
            double perceptionRadius,
            AgentDecisionSummary decision,
            int memoryCount)
            : this(id, position, needs, weights, currentAction, perceptionRadius, decision, memoryCount,
                AgentInventory.Empty(), AgentSkills.Default, TradeOffer.None, TradeOutcomeReason.None, 0)
        {
        }

        internal AgentState(
            int id,
            WorldPosition position,
            AgentNeeds needs,
            AgentWeights weights,
            AgentActionType currentAction,
            double perceptionRadius,
            AgentDecisionSummary decision,
            int memoryCount,
            AgentInventory inventory,
            AgentSkills skills,
            TradeOffer activeOffer,
            TradeOutcomeReason lastTradeReason,
            int tradeCooldownTicks)
        {
            Id = id;
            Position = position;
            Needs = needs;
            Weights = weights;
            CurrentAction = currentAction;
            PerceptionRadius = perceptionRadius;
            Decision = decision;
            MemoryCount = memoryCount;
            Inventory = inventory;
            Skills = skills;
            ActiveOffer = activeOffer;
            LastTradeReason = lastTradeReason;
            TradeCooldownTicks = tradeCooldownTicks < 0 ? 0 : tradeCooldownTicks;
        }

        public int Id { get; }
        public WorldPosition Position { get; }
        public AgentNeeds Needs { get; }
        public AgentWeights Weights { get; }
        public AgentActionType CurrentAction { get; }
        public double PerceptionRadius { get; }
        public AgentDecisionSummary Decision { get; }
        public int MemoryCount { get; }
        public AgentInventory Inventory { get; }
        public AgentSkills Skills { get; }
        public TradeOffer ActiveOffer { get; }
        public TradeOutcomeReason LastTradeReason { get; }
        public int TradeCooldownTicks { get; }

        public bool Equals(AgentState other)
        {
            return Id == other.Id &&
                   Position.Equals(other.Position) &&
                   Needs.Equals(other.Needs) &&
                   Weights.Equals(other.Weights) &&
                   CurrentAction == other.CurrentAction &&
                   PerceptionRadius.Equals(other.PerceptionRadius) &&
                   Decision.Equals(other.Decision) &&
                   MemoryCount == other.MemoryCount &&
                   Inventory.Equals(other.Inventory) &&
                   Skills.Equals(other.Skills) &&
                   ActiveOffer.Equals(other.ActiveOffer) &&
                   LastTradeReason == other.LastTradeReason &&
                   TradeCooldownTicks == other.TradeCooldownTicks;
        }

        public override bool Equals(object obj) => obj is AgentState other && Equals(other);

        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(Id);
            hash.Add(Position);
            hash.Add(Needs);
            hash.Add(Weights);
            hash.Add((int)CurrentAction);
            hash.Add(PerceptionRadius);
            hash.Add(Decision);
            hash.Add(MemoryCount);
            hash.Add(Inventory);
            hash.Add(Skills);
            hash.Add(ActiveOffer);
            hash.Add((int)LastTradeReason);
            hash.Add(TradeCooldownTicks);
            return hash.ToHashCode();
        }
    }
}
