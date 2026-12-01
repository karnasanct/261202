using System;

namespace Game.Simulation.Core
{
    public readonly struct WorldPosition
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
    }

    public readonly struct AgentState
    {
        internal AgentState(int id, WorldPosition position)
        {
            Id = id;
            Position = position;
        }

        public int Id { get; }
        public WorldPosition Position { get; }
    }
}
