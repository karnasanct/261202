using System;
using System.Collections.Generic;

namespace Game.Simulation.Core
{
    public sealed class SimulationWorld
    {
        public const double Width = 100;
        public const double Height = 100;
        public const int InitialAgentCount = 8;

        private readonly WorldClock clock;
        private readonly IAgentDecisionPolicy policy;
        private AgentState[] agents;

        public SimulationWorld(int seed = 0, IAgentDecisionPolicy policy = null,
            int ticksPerSecond = WorldClock.DefaultTicksPerSecond, int population = InitialAgentCount,
            double width = Width, double height = Height)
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
            clock = new WorldClock(ticksPerSecond);
            this.policy = policy ?? new PlaceholderDecisionPolicy();
            agents = CreateInitialAgents();
        }

        public int Seed { get; }
        public int PopulationAtReset { get; }
        public double WorldWidth { get; }
        public double WorldHeight { get; }
        public long Tick => clock.Tick;
        public int TicksPerSecond => clock.TicksPerSecond;
        public double ElapsedSeconds => clock.ElapsedSeconds;

        public WorldSnapshot GetSnapshot()
        {
            return new WorldSnapshot(Seed, Tick, WorldWidth, WorldHeight, agents);
        }

        public void RegisterAgent(int id, WorldPosition position)
        {
            if (id <= 0)
                throw new ArgumentOutOfRangeException(nameof(id));
            if (position.X < 0 || position.X > WorldWidth || position.Y < 0 || position.Y > WorldHeight)
                throw new ArgumentOutOfRangeException(nameof(position), "Position must be within the world.");

            foreach (var agent in agents)
            {
                if (agent.Id == id)
                    throw new ArgumentException("An agent with this ID is already registered.", nameof(id));
            }

            Array.Resize(ref agents, agents.Length + 1);
            agents[agents.Length - 1] = new AgentState(id, position);
        }

        public void Step()
        {
            long nextTick = checked(Tick + 1);
            var nextAgents = new AgentState[agents.Length];

            for (int index = 0; index < agents.Length; index++)
            {
                var agent = agents[index];
                var desired = policy.Decide(agent, nextTick);
                var bounded = new WorldPosition(
                    Math.Clamp(desired.X, 0, WorldWidth),
                    Math.Clamp(desired.Y, 0, WorldHeight));
                nextAgents[index] = new AgentState(agent.Id, bounded);
            }

            // Publish the next tick only after every decision succeeds.
            clock.Step();
            agents = nextAgents;
        }

        public void Reset()
        {
            agents = CreateInitialAgents();
            clock.Reset();
        }

        private AgentState[] CreateInitialAgents()
        {
            uint randomState = unchecked((uint)Seed);
            var initialAgents = new AgentState[PopulationAtReset];

            for (int index = 0; index < initialAgents.Length; index++)
            {
                double x = NextFraction(ref randomState) * WorldWidth;
                double y = NextFraction(ref randomState) * WorldHeight;
                initialAgents[index] = new AgentState(index + 1, new WorldPosition(x, y));
            }

            return initialAgents;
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
        internal WorldSnapshot(int seed, long tick, double width, double height, AgentState[] agents)
        {
            Seed = seed;
            Tick = tick;
            Width = width;
            Height = height;
            // The simulation replaces the agent array when publishing changes.
            Agents = Array.AsReadOnly(agents);
        }

        public int Seed { get; }
        public long Tick { get; }
        public double Width { get; }
        public double Height { get; }
        public IReadOnlyList<AgentState> Agents { get; }
    }
}
