namespace Game.Simulation.Core
{
    public interface IAgentDecisionPolicy
    {
        // Return the desired position for the upcoming tick. For reproducible replay,
        // return the same result for the same inputs without mutating the world.
        WorldPosition Decide(AgentState agent, long nextTick);
    }

    internal sealed class PlaceholderDecisionPolicy : IAgentDecisionPolicy
    {
        public WorldPosition Decide(AgentState agent, long nextTick)
        {
            return new WorldPosition(agent.Position.X + 0.25, agent.Position.Y);
        }
    }
}
