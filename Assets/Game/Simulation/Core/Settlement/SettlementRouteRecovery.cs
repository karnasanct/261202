using System.Collections.Generic;

namespace Game.Simulation.Core
{
    internal sealed class RouteRecovery
    {
        internal const int Timeout = 18;
        internal const int RetryDelay = 90;
        internal const int EvidenceLimit = 6;
        internal AgentActionType Action;
        internal int Target;
        internal int Stalled;
        internal int Surface = -1;
        internal int CameFrom = -1;
        internal int Portal = -1;
        internal int SearchSurface = -1;
        internal float BestDistance;
        internal bool RepickExplore;
        internal readonly List<(AgentActionType Action, int Target, long Tick)> Deferred = new();

        internal void Select(AgentActionType action, int target, long tick)
        {
            if (Action != action || Target != target || RepickExplore)
            {
                Action = action;
                Target = target;
                Stalled = 0;
                Surface = CameFrom = Portal = SearchSurface = -1;
                BestDistance = 0;
                RepickExplore = false;
            }
            if (Deferred.Count != 0)
                Deferred.RemoveAll(item => tick - item.Tick >= RetryDelay);
        }

        internal bool TryDeferred(AgentActionType action, int target, long tick, out long evidence)
        {
            foreach (var item in Deferred)
                if (item.Action == action && item.Target == target &&
                    tick - item.Tick < (action == AgentActionType.ApproachPeer ? 24 : RetryDelay))
                {
                    evidence = item.Tick;
                    return true;
                }
            evidence = 0;
            return false;
        }

        internal string Fail(long tick)
        {
            Stalled = 0;
            SearchSurface = -1;
            if (Action == AgentActionType.Explore)
            {
                RepickExplore = true;
                return "Explore waypoint abandoned after failed recovery";
            }
            if (Target <= 0 || Action == AgentActionType.Flee)
                return "Route recovery exhausted";
            Deferred.RemoveAll(item => item.Action == Action && item.Target == Target);
            if (Deferred.Count == EvidenceLimit) Deferred.RemoveAt(0);
            Deferred.Add((Action, Target, tick));
            return "Destination deferred after failed recovery";
        }
    }
}
