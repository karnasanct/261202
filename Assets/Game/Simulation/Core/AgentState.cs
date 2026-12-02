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
                PerceptionSystem.DefaultPerceptionRadius, AgentDecisionSummary.Empty, 0)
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
        {
            Id = id;
            Position = position;
            Needs = needs;
            Weights = weights;
            CurrentAction = currentAction;
            PerceptionRadius = perceptionRadius;
            Decision = decision;
            MemoryCount = memoryCount;
        }

        public int Id { get; }
        public WorldPosition Position { get; }
        public AgentNeeds Needs { get; }
        public AgentWeights Weights { get; }
        public AgentActionType CurrentAction { get; }
        public double PerceptionRadius { get; }
        public AgentDecisionSummary Decision { get; }
        public int MemoryCount { get; }

        public bool Equals(AgentState other)
        {
            return Id == other.Id &&
                   Position.Equals(other.Position) &&
                   Needs.Equals(other.Needs) &&
                   Weights.Equals(other.Weights) &&
                   CurrentAction == other.CurrentAction &&
                   PerceptionRadius.Equals(other.PerceptionRadius) &&
                   Decision.Equals(other.Decision) &&
                   MemoryCount == other.MemoryCount;
        }

        public override bool Equals(object obj) => obj is AgentState other && Equals(other);

        public override int GetHashCode()
        {
            return HashCode.Combine(Id, Position, Needs, Weights, (int)CurrentAction, PerceptionRadius, Decision, MemoryCount);
        }
    }
}
